using Microsoft.Extensions.Options;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Payments.Domain;
using Stripe;

namespace ShipForMe.Payments.Services;

public class PaymentsOptions
{
    /// <summary>"stripe" or "fake" (development and automated tests only).</summary>
    public string Provider { get; set; } = "fake";
    public FeeOptions Fees { get; set; } = new();
    public decimal MinPayout { get; set; } = 10m;
    public int MaxOpenPayouts { get; set; } = 3;
    /// <summary>Risk score (0-100) at which a payout needs manual review.</summary>
    public int PayoutReviewRiskScore { get; set; } = 60;
    /// <summary>Risk score at which checkout and payouts are refused.</summary>
    public int BlockRiskScore { get; set; } = 90;
    public StripeOptions Stripe { get; set; } = new();
}

public class StripeOptions
{
    public string SecretKey { get; set; } = "";
    public string PublishableKey { get; set; } = "";
    public string WebhookSecret { get; set; } = "";
}

public record ProviderIntent(string Id, string? ClientSecret);

/// <summary>The payment processor behind a stable seam. Stripe in production, an in-memory fake for dev and tests.</summary>
public interface IPaymentProvider
{
    string Name { get; }
    string? PublishableKey { get; }
    Task<ProviderIntent> CreateIntentAsync(Payment payment, CancellationToken ct);
    Task CancelIntentAsync(string intentId, CancellationToken ct);

    /// <summary>Refunds to the original card. The key makes retries safe.</summary>
    Task RefundAsync(string intentId, decimal amount, string currency, string idempotencyKey, CancellationToken ct);
}

public sealed class StripePaymentProvider(IOptions<PaymentsOptions> options, ILogger<StripePaymentProvider> logger) : IPaymentProvider
{
    private readonly StripeOptions _o = options.Value.Stripe;
    private StripeClient? _client;

    private StripeClient Client => _client ??= string.IsNullOrWhiteSpace(_o.SecretKey)
        ? throw AppException.Unavailable("Payments are not configured.")
        : new StripeClient(_o.SecretKey);

    public string Name => "stripe";
    public string? PublishableKey => _o.PublishableKey;

    public async Task<ProviderIntent> CreateIntentAsync(Payment p, CancellationToken ct)
    {
        var intent = await Client.V1.PaymentIntents.CreateAsync(new PaymentIntentCreateOptions
        {
            Amount = ToMinorUnits(p.Total),
            Currency = p.Currency.ToLowerInvariant(),
            AutomaticPaymentMethods = new PaymentIntentAutomaticPaymentMethodsOptions { Enabled = true },
            Description = $"Ship For Me order {p.OrderId:N}",
            Metadata = new Dictionary<string, string>
            {
                ["orderId"] = p.OrderId.ToString(),
                ["requesterId"] = p.RequesterId.ToString()
            }
        }, new RequestOptions { IdempotencyKey = $"pi-create-{p.OrderId:N}" }, ct);

        return new ProviderIntent(intent.Id, intent.ClientSecret);
    }

    public async Task CancelIntentAsync(string intentId, CancellationToken ct)
    {
        try
        {
            await Client.V1.PaymentIntents.CancelAsync(intentId, cancellationToken: ct);
        }
        catch (StripeException ex) when (ex.StripeError?.Code is "payment_intent_unexpected_state")
        {
            logger.LogInformation("Intent {Intent} could not be cancelled (already in a final state)", intentId);
        }
    }

    public async Task RefundAsync(string intentId, decimal amount, string currency, string idempotencyKey, CancellationToken ct)
    {
        await Client.V1.Refunds.CreateAsync(new RefundCreateOptions
        {
            PaymentIntent = intentId,
            Amount = ToMinorUnits(amount)
        }, new RequestOptions { IdempotencyKey = idempotencyKey }, ct);
    }

    internal static long ToMinorUnits(decimal amount) => (long)Math.Round(amount * 100m, 0, MidpointRounding.AwayFromZero);
}

/// <summary>Deterministic stand-in so the whole flow runs locally and in tests without a processor account.</summary>
public sealed class FakePaymentProvider : IPaymentProvider
{
    public string Name => "fake";
    public string? PublishableKey => "pk_fake";

    public Task<ProviderIntent> CreateIntentAsync(Payment p, CancellationToken ct) =>
        Task.FromResult(new ProviderIntent($"pi_fake_{p.OrderId:N}", $"pi_fake_{p.OrderId:N}_secret"));

    public Task CancelIntentAsync(string intentId, CancellationToken ct) => Task.CompletedTask;

    public Task RefundAsync(string intentId, decimal amount, string currency, string idempotencyKey, CancellationToken ct) => Task.CompletedTask;
}
