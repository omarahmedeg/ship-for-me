using StackExchange.Redis;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Contracts.Streams;
using ShipForMe.Fraud.Domain;

namespace ShipForMe.Fraud.Services;

public class FraudOptions
{
    /// <summary>Score at which the user must re-verify their identity.</summary>
    public int StepUpScore { get; set; } = 50;
    /// <summary>Score at which the account is flagged for urgent manual review (or blocked when AutoBlock is on).</summary>
    public int ReviewScore { get; set; } = 85;
    /// <summary>Automatically lock accounts at ReviewScore. Off by default: false positives hurt real users, so a human decides.</summary>
    public bool AutoBlock { get; set; }
    public int DecayPerDay { get; set; } = 3;
    public int NewAccountDays { get; set; } = 3;
    public decimal HighValueNewAccount { get; set; } = 500m;
    public decimal LargePayout { get; set; } = 2000m;
}

/// <summary>One rule firing for one signal.</summary>
public record RuleHit(string Rule, Severity Severity, int ScoreDelta, string Details, Guid? OrderId = null, bool HoldOrder = false, bool ApplyToUser = true);

public interface IAccountAge
{
    /// <summary>How long ago we first saw this user (recorded on the first call).</summary>
    Task<TimeSpan> AgeAsync(Guid userId);
}

public sealed class RedisAccountAge(IConnectionMultiplexer redis, TimeProvider clock) : IAccountAge
{
    public async Task<TimeSpan> AgeAsync(Guid userId)
    {
        var db = redis.GetDatabase();
        var key = $"fraud:firstseen:{userId:N}";
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        await db.StringSetAsync(key, now, TimeSpan.FromDays(120), When.NotExists);
        var first = (long)await db.StringGetAsync(key);
        return TimeSpan.FromSeconds(Math.Max(0, now - first));
    }
}

/// <summary>
/// Velocity and pattern rules over the signal stream. Counters live in Redis sliding windows; a rule fires exactly when a
/// counter reaches its threshold ("==", not ">="), so a sustained burst raises one alert rather than hundreds.
/// </summary>
public sealed class RuleEngine(IRateLimiter counters, IAccountAge accountAge, Microsoft.Extensions.Options.IOptions<FraudOptions> options)
{
    private readonly FraudOptions _o = options.Value;

    private async Task<long> HitAsync(string scope, string id, TimeSpan window) =>
        (await counters.TryAcquireAsync($"fraud:{scope}:{id}", int.MaxValue, window)).Count;

    public async Task<List<RuleHit>> EvaluateAsync(FraudSignal s)
    {
        var hits = new List<RuleHit>();
        var user = s.UserId;
        var orderId = s.Data is not null && s.Data.TryGetValue("orderId", out var o) && Guid.TryParse(o, out var oid) ? oid : (Guid?)null;
        var reason = s.Data is not null && s.Data.TryGetValue("reason", out var r) ? r : null;

        switch (s.Type)
        {
            case FraudSignalTypes.LoginFailed:
                if (s.IpAddress is not null && await HitAsync("login.failed.ip", s.IpAddress, TimeSpan.FromMinutes(10)) == 10)
                    hits.Add(new RuleHit("credential_stuffing_ip", Severity.Medium, 0, $"10 failed logins from {s.IpAddress} in 10 minutes", ApplyToUser: false));
                if (user is { } lu && await HitAsync("login.failed.user", lu.ToString("N"), TimeSpan.FromMinutes(15)) == 8)
                    hits.Add(new RuleHit("account_takeover_attempts", Severity.Medium, 10, "8 failed logins on one account in 15 minutes"));
                break;

            case FraudSignalTypes.LoginSucceeded:
                if (user is { } su && await counters.CountAsync($"fraud:login.failed.user:{su:N}", TimeSpan.FromMinutes(15)) >= 5)
                    hits.Add(new RuleHit("login_after_failures", Severity.Medium, 15, "Successful login right after repeated failures"));
                break;

            case FraudSignalTypes.Registered:
                if (s.IpAddress is not null && await HitAsync("register.ip", s.IpAddress, TimeSpan.FromHours(24)) == 5)
                    hits.Add(new RuleHit("mass_registration_ip", Severity.High, 25, $"5 accounts created from {s.IpAddress} in 24 hours"));
                if (s.DeviceId is not null && await HitAsync("register.device", s.DeviceId, TimeSpan.FromHours(24)) == 3)
                    hits.Add(new RuleHit("multi_account_device", Severity.High, 30, "3 accounts created from one device in 24 hours"));
                break;

            case FraudSignalTypes.PasswordResetRequested:
                if (s.IpAddress is not null && await HitAsync("reset.ip", s.IpAddress, TimeSpan.FromHours(1)) == 10)
                    hits.Add(new RuleHit("password_reset_abuse", Severity.Low, 0, $"10 reset requests from {s.IpAddress} in an hour", ApplyToUser: false));
                break;

            case FraudSignalTypes.OrderCreated when user is { } buyer:
                if (await HitAsync("order.user", buyer.ToString("N"), TimeSpan.FromHours(1)) == 5)
                    hits.Add(new RuleHit("order_velocity", Severity.Medium, 20, "5 orders in one hour", orderId));

                var age = await accountAge.AgeAsync(buyer);
                if (age < TimeSpan.FromDays(_o.NewAccountDays) && s.Value >= _o.HighValueNewAccount)
                    hits.Add(new RuleHit("new_account_high_value", Severity.High, 20,
                        $"{s.Value:0.##} order from an account {age.TotalHours:0}h old", orderId, HoldOrder: true));
                break;

            case FraudSignalTypes.PaymentFailed when user is { } payer:
                switch (reason)
                {
                    case "chargeback":
                        hits.Add(new RuleHit("chargeback", Severity.Critical, 50, "The card issuer opened a chargeback", orderId));
                        break;
                    case "amount_mismatch":
                        hits.Add(new RuleHit("payment_amount_mismatch", Severity.High, 20, "Charged amount differs from the order total", orderId));
                        break;
                    case "risk_blocked":
                        break; // already refused by Payments; avoid feedback loops
                    default:
                        if (await HitAsync("payment.failed", payer.ToString("N"), TimeSpan.FromHours(1)) == 3)
                            hits.Add(new RuleHit("card_testing", Severity.High, 25, "3 failed payments in one hour", orderId));
                        break;
                }
                break;

            case FraudSignalTypes.ChatFlagged when user is { } talker:
                var flagged = await HitAsync("chat.flagged", talker.ToString("N"), TimeSpan.FromHours(24));
                if (flagged == 3) hits.Add(new RuleHit("offplatform_solicitation", Severity.Medium, 15, "3 blocked chat messages in 24 hours"));
                if (flagged == 6) hits.Add(new RuleHit("persistent_offplatform_solicitation", Severity.High, 30, "6 blocked chat messages in 24 hours"));
                break;

            case FraudSignalTypes.HandoverCodeFailed when user is { } traveler:
                var wrong = await HitAsync("handover.failed", traveler.ToString("N"), TimeSpan.FromHours(1));
                if (wrong == 3) hits.Add(new RuleHit("handover_code_guessing", Severity.Medium, 20, "3 wrong handover codes in one hour", orderId));
                if (wrong == 5) hits.Add(new RuleHit("handover_code_bruteforce", Severity.High, 40, "5 wrong handover codes in one hour", orderId, HoldOrder: true));
                break;

            case FraudSignalTypes.DisputeOpened when user is { } disputer:
                if (await HitAsync("dispute.opened", disputer.ToString("N"), TimeSpan.FromDays(30)) == 3)
                    hits.Add(new RuleHit("dispute_abuse", Severity.Medium, 25, "3 disputes opened in 30 days", orderId));
                break;

            case FraudSignalTypes.PayoutRequested when user is { } earner:
                if (await HitAsync("payout.user", earner.ToString("N"), TimeSpan.FromHours(24)) == 3)
                    hits.Add(new RuleHit("payout_velocity", Severity.Medium, 15, "3 payout requests in 24 hours"));
                if (s.Value >= _o.LargePayout)
                    hits.Add(new RuleHit("large_payout", Severity.Medium, 15, $"Payout of {s.Value:0.##}"));
                if (await accountAge.AgeAsync(earner) < TimeSpan.FromDays(_o.NewAccountDays))
                    hits.Add(new RuleHit("early_payout", Severity.High, 25, "Payout requested within days of the first activity"));
                break;

            case "request.prohibited_item" when user is { } asker:
                if (await HitAsync("prohibited", asker.ToString("N"), TimeSpan.FromDays(7)) == 2)
                    hits.Add(new RuleHit("prohibited_items", Severity.High, 30, $"Repeated prohibited item requests ({reason ?? s.Data?.GetValueOrDefault("keyword")})"));
                break;

            case FraudSignalTypes.OfferCreated when user is { } bidder:
                if (await HitAsync("offer.user", bidder.ToString("N"), TimeSpan.FromHours(1)) == 30)
                    hits.Add(new RuleHit("offer_spam", Severity.Low, 15, "30 offers in one hour"));
                break;
        }

        return hits;
    }
}
