using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Baari.Api.Auth;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace Baari.Api.Tests;

public class AccountTests(TestApp app) : IClassFixture<TestApp>
{
    private static readonly WebApplicationFactoryClientOptions NoCookies = new() { HandleCookies = false };

    private static string SessionCookie(HttpResponseMessage response) =>
        response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("baari_session=")).Split(';')[0];

    private async Task<HttpResponseMessage> RefreshAsync(string cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        request.Headers.Add("Cookie", cookie);
        return await app.CreateClient(NoCookies).SendAsync(request, TestContext.Current.CancellationToken);
    }

    private Task<HttpResponseMessage> SignInAsync(string account, string password) =>
        app.CreateClient(NoCookies).PostAsJsonAsync("/api/auth/sign-in", new { account, password });

    [Fact]
    public async Task Signs_in_with_the_number_written_any_way_or_with_the_email()
    {
        var person = await app.NewPersonAsync("Ayesha", "Ayesha@Example.com");
        foreach (var account in new[] { person.User.Phone, "0" + person.User.Phone[3..], person.User.Phone[3..6] + " " + person.User.Phone[6..], "ayesha@example.com" })
            Assert.Equal(HttpStatusCode.OK, (await SignInAsync(account, "a good password")).StatusCode);
    }

    [Fact]
    public async Task A_wrong_password_and_an_unknown_account_get_the_same_answer()
    {
        var person = await app.NewPersonAsync("Bilal");
        var wrong = await Person.CodeAsync(HttpStatusCode.Unauthorized, await SignInAsync(person.User.Phone, "not this one"));
        var unknown = await Person.CodeAsync(HttpStatusCode.Unauthorized, await SignInAsync("0345 9999999", "not this one"));
        Assert.Equal(wrong, unknown);
    }

    [Fact]
    public async Task Ten_wrong_passwords_block_further_guesses_even_with_the_right_one()
    {
        var person = await app.NewPersonAsync("Target");
        for (var i = 0; i < 10; i++) await SignInAsync(person.User.Phone, $"guess {i}");
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(person.User.Phone, "a good password")).StatusCode);
    }

    [Fact]
    public async Task One_number_or_email_makes_one_account()
    {
        var person = await app.NewPersonAsync("Hira", "hira@example.com");
        var client = app.CreateClient(NoCookies);
        async Task<string> Register(string phone, string? email) => await Person.CodeAsync(HttpStatusCode.Conflict,
            await client.PostAsJsonAsync("/api/auth/register", new { name = "Copy", phone, email, password = "a good password" }));
        Assert.Equal("account.phone_taken", await Register(person.User.Phone, null));
        Assert.Equal("account.email_taken", await Register(TestApp.NextPhone(), "HIRA@example.com"));
    }

    [Fact]
    public async Task Missing_and_short_values_are_named_field_by_field()
    {
        var response = await app.CreateClient(NoCookies).PostAsJsonAsync("/api/auth/register", new { name = "", phone = "0300", email = "nope", password = "short" }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.GetProperty("errors");
        var found = errors.EnumerateObject().ToDictionary(e => e.Name.ToLowerInvariant(), e => e.Value[0].GetString());
        Assert.Equal("required", found["name"]);
        Assert.Equal("email", found["email"]);
        Assert.Equal("password_length", found["password"]);
    }

    [Fact]
    public async Task The_session_cookie_is_hidden_from_scripts_and_other_sites()
    {
        var response = await app.CreateClient(NoCookies).PostAsJsonAsync("/api/auth/register",
            new { name = "Cookie", phone = TestApp.NextPhone(), password = "a good password" }, TestContext.Current.CancellationToken);
        var cookie = response.Headers.GetValues("Set-Cookie").Single().ToLowerInvariant();
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=strict", cookie);
        Assert.Contains("path=/api/auth", cookie);
    }

    [Fact]
    public async Task A_copied_session_token_ends_the_session_for_the_thief_and_the_owner()
    {
        var person = await app.NewPersonAsync("Usman");
        var first = SessionCookie(await SignInAsync(person.User.Phone, "a good password"));
        var second = SessionCookie(await RefreshAsync(first));

        // Two tabs refreshing at the same moment is normal.
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(first)).StatusCode);

        // The same old token a minute later is not.
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(first)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(second)).StatusCode);
    }

    [Fact]
    public async Task Signing_out_ends_the_session()
    {
        var person = await app.NewPersonAsync("Sana");
        var cookie = SessionCookie(await SignInAsync(person.User.Phone, "a good password"));
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-out");
        request.Headers.Add("Cookie", cookie);
        await app.CreateClient(NoCookies).SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(cookie)).StatusCode);
    }

    [Fact]
    public async Task An_expired_access_token_is_refused()
    {
        var person = await app.NewPersonAsync("Early");
        await person.GetAsync<JsonElement>("/api/dashboard");
        app.Clock.Advance(TimeSpan.FromMinutes(16));
        Assert.Equal(HttpStatusCode.Unauthorized, (await person.Http.GetAsync("/api/dashboard", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task A_reset_link_works_once_and_signs_out_every_device()
    {
        var person = await app.NewPersonAsync("Nadia", "nadia@example.com");
        var oldSession = SessionCookie(await SignInAsync(person.User.Phone, "a good password"));
        var client = app.CreateClient(NoCookies);
        await client.PostAsJsonAsync("/api/auth/forgot-password", new { email = "NADIA@example.com" }, TestContext.Current.CancellationToken);
        var email = await app.DbAsync(db => db.OutboxEmails.SingleAsync(e => e.To == "nadia@example.com"));
        var token = Regex.Match(email.Text, @"reset-password#([\w-]+)").Groups[1].Value;

        var body = new { token, password = "a newer password" };
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/reset-password", body, TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal("account.reset_link_invalid", await Person.CodeAsync(HttpStatusCode.UnprocessableEntity, await client.PostAsJsonAsync("/api/auth/reset-password", body, TestContext.Current.CancellationToken)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(oldSession)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(person.User.Phone, "a good password")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(person.User.Phone, "a newer password")).StatusCode);
    }

    [Fact]
    public async Task Asking_for_a_reset_never_says_whether_the_account_exists()
    {
        var response = await app.CreateClient(NoCookies).PostAsJsonAsync("/api/auth/forgot-password", new { email = "nobody@example.com" }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }
}
