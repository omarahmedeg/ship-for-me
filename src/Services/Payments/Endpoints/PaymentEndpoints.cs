using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Contracts.Marketplace;
using ShipForMe.Payments.Contracts;
using ShipForMe.Payments.Data;
using ShipForMe.Payments.Domain;
using ShipForMe.Payments.Services;

namespace ShipForMe.Payments.Endpoints;

public static class PaymentEndpoints
{
    public static void MapPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        var pay = app.MapGroup("/payments").WithTags("Payments").RequireAuthorization();

        pay.MapGet("/quote", (decimal itemPrice, decimal reward, string? currency, PaymentService s) =>
        {
            var c = (currency ?? "USD").ToUpperInvariant();
            if (itemPrice < 0 || reward <= 0 || !Currencies.Supported.Contains(c))
                throw AppException.BadRequest("invalid_quote", "Provide a valid item price, reward and currency.");
            return TypedResults.Ok(s.Quote(itemPrice, reward, c));
        });

        pay.MapGet("/orders/{orderId:guid}", async (Guid orderId, ICurrentUser user, PaymentService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetAsync(orderId, user.RequiredUserId, user.IsStaff, ct)));

        pay.MapPost("/orders/{orderId:guid}/checkout", async (Guid orderId, ICurrentUser user, PaymentService s, CancellationToken ct) =>
            TypedResults.Ok(await s.CheckoutAsync(orderId, user.RequiredUserId, ct)));

        // Development / tests only: stands in for the card form + provider webhook when the Fake provider is active.
        pay.MapPost("/orders/{orderId:guid}/fake-confirm", async (
            Guid orderId, ICurrentUser user, PaymentsDb db, PaymentService s, IPaymentProvider provider, IHostEnvironment env, CancellationToken ct) =>
        {
            if (provider.Name != "fake" || env.IsProduction()) return Results.NotFound();
            var p = await db.Payments.AsNoTracking().SingleOrDefaultAsync(x => x.OrderId == orderId && x.RequesterId == user.RequiredUserId, ct)
                    ?? throw AppException.NotFound("Payment", orderId);
            if (p.ProviderPaymentId is null) throw AppException.Conflict("no_checkout", "Start checkout first.");
            await s.OnIntentSucceededAsync(p.ProviderPaymentId, (long)(p.Total * 100m), p.Currency, ct);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        var wallet = app.MapGroup("/wallet").WithTags("Wallet").RequireAuthorization();

        wallet.MapGet("/", async (ICurrentUser user, WalletService s, CancellationToken ct) =>
            TypedResults.Ok(await s.GetAsync(user.RequiredUserId, ct)));

        wallet.MapGet("/transactions", async (int? page, int? pageSize, ICurrentUser user, WalletService s, CancellationToken ct) =>
            TypedResults.Ok(await s.TransactionsAsync(user.RequiredUserId, page, pageSize, ct)));

        var payouts = app.MapGroup("/payouts").WithTags("Payouts").RequireAuthorization();

        payouts.MapPost("/", async (RequestPayoutRequest req, ICurrentUser user, WalletService s, CancellationToken ct) =>
            TypedResults.Ok(await s.RequestPayoutAsync(user.RequiredUserId, req, ct))).WithValidation<RequestPayoutRequest>();

        payouts.MapGet("/mine", async (int? page, int? pageSize, ICurrentUser user, WalletService s, CancellationToken ct) =>
            TypedResults.Ok(await s.MineAsync(user.RequiredUserId, page, pageSize, ct)));

        payouts.MapPost("/{id:guid}/cancel", async (Guid id, ICurrentUser user, WalletService s, CancellationToken ct) =>
            TypedResults.Ok(await s.CancelAsync(id, user.RequiredUserId, ct)));

        // ------------------------------------------------------------ back office
        var admin = app.MapGroup("/admin").WithTags("Admin").RequireAuthorization(Policies.Staff);

        admin.MapGet("/payments", async (string? status, int? page, int? pageSize, FinanceService f, CancellationToken ct) =>
            TypedResults.Ok(await f.ListAsync(status, page, pageSize, ct)));

        admin.MapGet("/payments/{orderId:guid}/ledger", async (Guid orderId, FinanceService f, CancellationToken ct) =>
            TypedResults.Ok(await f.OrderLedgerAsync(orderId, ct)));

        admin.MapGet("/finance/summary", async (FinanceService f, CancellationToken ct) =>
            TypedResults.Ok(await f.SummaryAsync(ct))).RequireAuthorization(Policies.Admin);

        admin.MapPost("/payments/{orderId:guid}/refund", async (Guid orderId, ReasonRequest req, ICurrentUser user, PaymentsDb db, PaymentService s, CancellationToken ct) =>
        {
            await s.RefundOrCancelAsync(orderId, req.Reason, ct);
            await db.SaveChangesAsync(ct);
            return TypedResults.NoContent();
        }).RequireAuthorization(Policies.Admin).WithValidation<ReasonRequest>();

        admin.MapGet("/payouts", async (string? status, int? page, int? pageSize, WalletService s, CancellationToken ct) =>
            TypedResults.Ok(await s.AdminListAsync(status, page, pageSize, ct)));

        admin.MapGet("/payouts/{id:guid}/destination", async (Guid id, ICurrentUser user, WalletService s, CancellationToken ct) =>
            TypedResults.Ok(await s.AdminRevealDestinationAsync(id, user.RequiredUserId, ct))).RequireAuthorization(Policies.Admin);

        admin.MapPost("/payouts/{id:guid}/approve", async (Guid id, ICurrentUser user, WalletService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ApproveAsync(id, user.RequiredUserId, ct))).RequireAuthorization(Policies.Admin);

        admin.MapPost("/payouts/{id:guid}/paid", async (Guid id, MarkPaidRequest req, ICurrentUser user, WalletService s, CancellationToken ct) =>
            TypedResults.Ok(await s.MarkPaidAsync(id, user.RequiredUserId, req.Reference, ct))).RequireAuthorization(Policies.Admin).WithValidation<MarkPaidRequest>();

        admin.MapPost("/payouts/{id:guid}/reject", async (Guid id, ReasonRequest req, ICurrentUser user, WalletService s, CancellationToken ct) =>
            TypedResults.Ok(await s.RejectAsync(id, user.RequiredUserId, req.Reason, ct))).RequireAuthorization(Policies.Admin).WithValidation<ReasonRequest>();

        // ------------------------------------------------------------ provider webhook (no JWT; authenticated by signature)
        app.MapPost("/webhooks/stripe", async (HttpRequest request, StripeWebhookHandler handler, CancellationToken ct) =>
        {
            using var reader = new StreamReader(request.Body);
            var json = await reader.ReadToEndAsync(ct);
            await handler.HandleAsync(json, request.Headers["Stripe-Signature"].FirstOrDefault(), ct);
            return Results.Ok();
        }).AllowAnonymous().WithTags("Webhooks");
    }
}
