using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Baari.Api.Common;
using Baari.Domain;
using Baari.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Baari.Api.Auth;

// Each message is a short code. The web app turns it into a sentence in the chosen language.
public sealed record RegisterRequest(
    [Required(ErrorMessage = "required"), StringLength(80, ErrorMessage = "too_long")] string Name,
    [Required(ErrorMessage = "required"), StringLength(24, ErrorMessage = "too_long")] string Phone,
    [EmailAddress(ErrorMessage = "email"), StringLength(254, ErrorMessage = "too_long")] string? Email,
    [Required(ErrorMessage = "required"), StringLength(128, MinimumLength = 8, ErrorMessage = "password_length")] string Password,
    string? Language);

public sealed record SignInRequest(
    [Required(ErrorMessage = "required"), StringLength(254, ErrorMessage = "too_long")] string Account,
    [Required(ErrorMessage = "required"), StringLength(128, ErrorMessage = "too_long")] string Password);

public sealed record ForgotPasswordRequest([Required(ErrorMessage = "required"), StringLength(254, ErrorMessage = "too_long")] string Email);

public sealed record ResetPasswordRequest(
    [Required(ErrorMessage = "required"), StringLength(100, ErrorMessage = "too_long")] string Token,
    [Required(ErrorMessage = "required"), StringLength(128, MinimumLength = 8, ErrorMessage = "password_length")] string Password);

public sealed record ProfileRequest(
    [Required(ErrorMessage = "required"), StringLength(80, ErrorMessage = "too_long")] string Name,
    [EmailAddress(ErrorMessage = "email"), StringLength(254, ErrorMessage = "too_long")] string? Email,
    string? Language);

public sealed record ChangePasswordRequest(
    [Required(ErrorMessage = "required"), StringLength(128, ErrorMessage = "too_long")] string Current,
    [Required(ErrorMessage = "required"), StringLength(128, MinimumLength = 8, ErrorMessage = "password_length")] string Next);

public sealed record UserView(Guid Id, string Name, string Phone, string? Email, string Language)
{
    public static UserView From(User user) => new(user.Id, user.Name, user.Phone, user.Email, user.Language);
}

public sealed record SessionView(string AccessToken, DateTimeOffset ExpiresAt, UserView User);

public static class AuthEndpoints
{
    private const string Cookie = "baari_session";

    public static void MapAuth(this IEndpointRouteBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("Accounts");

        auth.MapPost("/register", async (RegisterRequest request, AuthService service, HttpContext http, CancellationToken ct) =>
            Give(http, await service.RegisterAsync(request.Name, request.Phone, request.Email, request.Password, request.Language ?? "en", ct)))
            .RequireRateLimiting(Limits.Guessable);

        auth.MapPost("/sign-in", async (SignInRequest request, AuthService service, HttpContext http, CancellationToken ct) =>
            await service.SignInAsync(request.Account, request.Password, ct) is { } session ? Give(http, session) : Refuse("account.wrong_sign_in"))
            .RequireRateLimiting(Limits.Guessable);

        auth.MapPost("/refresh", async (AuthService service, HttpContext http, CancellationToken ct) =>
        {
            if (http.Request.Cookies[Cookie] is not { Length: > 0 } token) return Refuse("account.signed_out");
            if (await service.RefreshAsync(token, ct) is { } session) return Give(http, session);
            http.Response.Cookies.Delete(Cookie, CookieFor(http, null));
            return Refuse("account.signed_out");
        });

        auth.MapPost("/sign-out", async (AuthService service, HttpContext http, CancellationToken ct) =>
        {
            if (http.Request.Cookies[Cookie] is { Length: > 0 } token) await service.SignOutAsync(token, ct);
            http.Response.Cookies.Delete(Cookie, CookieFor(http, null));
            return Results.NoContent();
        });

        auth.MapPost("/forgot-password", async (ForgotPasswordRequest request, AuthService service, CancellationToken ct) =>
        {
            await service.RequestResetAsync(request.Email, ct);
            return Results.Accepted();
        }).RequireRateLimiting(Limits.Guessable);

        auth.MapPost("/reset-password", async (ResetPasswordRequest request, AuthService service, HttpContext http, CancellationToken ct) =>
            Give(http, await service.ResetPasswordAsync(request.Token, request.Password, ct)))
            .RequireRateLimiting(Limits.Guessable);

        var me = api.MapGroup("/me").RequireAuthorization().WithTags("Accounts");

        me.MapPut("/", async (ProfileRequest request, ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
        {
            var account = await db.Users.SingleAsync(u => u.Id == user.Id(), ct);
            account.UpdateProfile(request.Name, request.Email, request.Language ?? account.Language);
            if (account.Email is not null && await db.Users.AnyAsync(u => u.Email == account.Email && u.Id != account.Id, ct)) throw Errors.EmailTaken();
            await db.SaveChangesAsync(ct);
            return UserView.From(account);
        });

        me.MapPost("/password", async (ChangePasswordRequest request, ClaimsPrincipal user, AuthService service, HttpContext http, CancellationToken ct) =>
            Give(http, await service.ChangePasswordAsync(user.Id(), request.Current, request.Next, ct)))
            .RequireRateLimiting(Limits.Guessable);
    }

    /// <summary>
    /// The short-lived access token goes to the page. The long-lived one goes in a cookie that
    /// scripts can't read and other sites can't send.
    /// </summary>
    private static IResult Give(HttpContext http, IssuedSession session)
    {
        http.Response.Cookies.Append(Cookie, session.RefreshToken, CookieFor(http, session.RefreshExpiresAt));
        return Results.Ok(new SessionView(session.AccessToken, session.AccessExpiresAt, UserView.From(session.User)));
    }

    private static CookieOptions CookieFor(HttpContext http, DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Strict,
        Secure = http.Request.IsHttps,
        Path = "/api/auth",
        Expires = expires,
    };

    private static IResult Refuse(string code) => Results.Problem(
        statusCode: StatusCodes.Status401Unauthorized,
        title: "Sign in again.",
        extensions: new Dictionary<string, object?> { ["code"] = code });
}
