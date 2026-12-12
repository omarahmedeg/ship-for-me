using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Payments.Data;
using ShipForMe.Payments.Domain;
using Stripe;

namespace ShipForMe.Payments.Services;

/// <summary>
/// Verifies and applies Stripe webhooks. Each event id is recorded in the same transaction as its effects,
/// so a redelivered event is acknowledged without being applied twice.
/// </summary>
public sealed class StripeWebhookHandler(
    PaymentsDb db, PaymentService payments, IOptions<PaymentsOptions> options, ILogger<StripeWebhookHandler> logger)
{
    public async Task HandleAsync(string json, string? signature, CancellationToken ct)
    {
        var secret = options.Value.Stripe.WebhookSecret;
        if (string.IsNullOrWhiteSpace(secret)) throw AppException.Unavailable("Webhook is not configured.");

        Event stripeEvent;
        try
        {
            stripeEvent = EventUtility.ConstructEvent(json, signature, secret, throwOnApiVersionMismatch: false);
        }
        catch (StripeException)
        {
            throw AppException.BadRequest("invalid_signature", "Invalid webhook signature.");
        }

        if (await db.WebhookEvents.AnyAsync(e => e.Id == stripeEvent.Id, ct)) return;
        db.WebhookEvents.Add(new WebhookEvent { Id = stripeEvent.Id, Type = stripeEvent.Type });

        switch (stripeEvent.Data.Object)
        {
            case PaymentIntent { } pi when stripeEvent.Type == EventTypes.PaymentIntentSucceeded:
                await payments.OnIntentSucceededAsync(pi.Id, pi.AmountReceived, pi.Currency, ct);
                break;

            case PaymentIntent { } pi when stripeEvent.Type == EventTypes.PaymentIntentPaymentFailed:
                await payments.OnIntentFailedAsync(pi.Id, pi.LastPaymentError?.Code ?? pi.LastPaymentError?.Message, ct);
                break;

            case Dispute { } dispute when stripeEvent.Type == EventTypes.ChargeDisputeCreated:
                await payments.OnChargebackAsync(dispute.PaymentIntentId, dispute.Reason, ct);
                break;

            default:
                logger.LogDebug("Ignoring Stripe event {Type}", stripeEvent.Type);
                break;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        {
            logger.LogInformation("Stripe event {Id} was processed concurrently", stripeEvent.Id);
        }
    }
}
