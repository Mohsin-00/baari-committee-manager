using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Baari.Api.Auth;
using Baari.Api.Committees;
using Baari.Api.Common;
using Baari.Domain;
using Baari.Infrastructure.Storage;
using Microsoft.AspNetCore.Mvc;
using static Baari.Api.Committees.CommitteeEndpoints;

namespace Baari.Api.Payments;

public sealed record RecordPaymentRequest(
    PaymentMethod Method,
    [StringLength(60, ErrorMessage = "too_long")] string? Reference,
    DateOnly PaidOn,
    [StringLength(300, ErrorMessage = "too_long")] string? Note);

public sealed record ReasonRequest([Required(ErrorMessage = "required"), StringLength(300, ErrorMessage = "too_long")] string Reason);

public sealed record GivePotRequest(
    PaymentMethod Method,
    [StringLength(60, ErrorMessage = "too_long")] string? Reference,
    DateOnly GivenOn,
    bool AcceptShort);

public static class PaymentEndpoints
{
    public static void MapPayments(this IEndpointRouteBuilder api)
    {
        var committee = api.MapGroup("/committees/{id:guid}").RequireAuthorization().WithTags("Payments");

        committee.MapPost("/installments/{installmentId:guid}/proof", async (
            Guid id, Guid installmentId,
            [FromForm] string method, [FromForm] DateOnly paidOn, [FromForm] string? reference, [FromForm] string? note, IFormFile? file,
            ClaimsPrincipal user, PaymentActions actions, CancellationToken ct) =>
        {
            if (reference?.Length > 60 || note?.Length > 300) return Results.ValidationProblem(new Dictionary<string, string[]> { ["note"] = ["too_long"] });
            if (!Enum.TryParse<PaymentMethod>(method, ignoreCase: true, out var paidBy)) throw Errors.MethodInvalid();
            await using var content = file?.OpenReadStream();
            await actions.SubmitAsync(id, installmentId, user.Id(), new PaymentDetails(paidBy, reference, paidOn, note), content, ct);
            return Results.NoContent();
        })
            // Cross-site forgery needs a cookie to ride on. These calls carry a bearer token instead.
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(ProofStorage.MaxBytes + 64 * 1024))
            .RequireRateLimiting(Limits.Uploads);

        committee.MapGet("/installments/{installmentId:guid}/history", (Guid id, Guid installmentId, ClaimsPrincipal user, CommitteeReader reader, CancellationToken ct) =>
            reader.HistoryAsync(id, installmentId, user.Id(), ct));

        committee.MapPost("/installments/{installmentId:guid}/record", (Guid id, Guid installmentId, RecordPaymentRequest request, ClaimsPrincipal user, PaymentActions actions, CancellationToken ct) =>
            Done(actions.RecordAsync(id, installmentId, user.Id(), new PaymentDetails(request.Method, request.Reference, request.PaidOn, request.Note), ct)));

        committee.MapPost("/installments/{installmentId:guid}/reopen", (Guid id, Guid installmentId, ReasonRequest request, ClaimsPrincipal user, PaymentActions actions, CancellationToken ct) =>
            Done(actions.ReopenAsync(id, installmentId, user.Id(), request.Reason, ct)));

        committee.MapPost("/installments/{installmentId:guid}/remind", (Guid id, Guid installmentId, ClaimsPrincipal user, PaymentActions actions, CancellationToken ct) =>
            Done(actions.RemindAsync(id, installmentId, user.Id(), ct)));

        committee.MapPost("/proofs/{submissionId:guid}/approve", (Guid id, Guid submissionId, ClaimsPrincipal user, PaymentActions actions, CancellationToken ct) =>
            Done(actions.ApproveAsync(id, submissionId, user.Id(), ct)));

        committee.MapPost("/proofs/{submissionId:guid}/send-back", (Guid id, Guid submissionId, ReasonRequest request, ClaimsPrincipal user, PaymentActions actions, CancellationToken ct) =>
            Done(actions.SendBackAsync(id, submissionId, user.Id(), request.Reason, ct)));

        committee.MapGet("/proofs/{submissionId:guid}/file", async (Guid id, Guid submissionId, ClaimsPrincipal user, PaymentActions actions, HttpContext http, CancellationToken ct) =>
        {
            var (content, contentType) = await actions.ProofAsync(id, submissionId, user.Id(), ct);
            http.Response.Headers.CacheControl = "private, no-store";
            http.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
            return Results.Stream(content, contentType);
        });

        committee.MapPost("/rounds/{round:int}/payout", (Guid id, int round, GivePotRequest request, ClaimsPrincipal user, PayoutActions actions, CancellationToken ct) =>
            Done(actions.GiveAsync(id, round, user.Id(), new Handover(request.Method, request.Reference, request.GivenOn), request.AcceptShort, ct)));

        committee.MapDelete("/rounds/{round:int}/payout", (Guid id, int round, ClaimsPrincipal user, PayoutActions actions, CancellationToken ct) =>
            Done(actions.UndoAsync(id, round, user.Id(), ct)));

        committee.MapPost("/rounds/{round:int}/payout/confirm", (Guid id, int round, ClaimsPrincipal user, PayoutActions actions, CancellationToken ct) =>
            Done(actions.ConfirmAsync(id, round, user.Id(), ct)));

        committee.MapPost("/rounds/{round:int}/payout/problem", (Guid id, int round, ReasonRequest request, ClaimsPrincipal user, PayoutActions actions, CancellationToken ct) =>
            Done(actions.ReportProblemAsync(id, round, user.Id(), request.Reason, ct)));
    }
}
