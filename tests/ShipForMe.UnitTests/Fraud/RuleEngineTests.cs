using Microsoft.Extensions.Options;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Contracts.Streams;
using ShipForMe.Fraud.Services;

namespace ShipForMe.UnitTests.Fraud;

public class RuleEngineTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>In-memory counters with the same "count within window" behaviour as the Redis limiter.</summary>
    private sealed class FakeCounters : IRateLimiter
    {
        private readonly Dictionary<string, long> _counts = [];

        public Task<RateLimitResult> TryAcquireAsync(string key, int limit, TimeSpan window)
        {
            _counts[key] = _counts.GetValueOrDefault(key) + 1;
            return Task.FromResult(new RateLimitResult(true, _counts[key], TimeSpan.Zero));
        }

        public Task<long> CountAsync(string key, TimeSpan window) => Task.FromResult(_counts.GetValueOrDefault(key));
        public Task ResetAsync(string key) { _counts.Remove(key); return Task.CompletedTask; }
    }

    private sealed class FixedAge(TimeSpan age) : IAccountAge
    {
        public Task<TimeSpan> AgeAsync(Guid userId) => Task.FromResult(age);
    }

    private static RuleEngine Engine(FakeCounters? counters = null, TimeSpan? age = null) =>
        new(counters ?? new FakeCounters(), new FixedAge(age ?? TimeSpan.FromDays(60)), Options.Create(new FraudOptions()));

    private static FraudSignal Signal(string type, Guid? user = null, string? ip = null, string? device = null, decimal? value = null, Dictionary<string, string>? data = null) =>
        new(user, type, ip, device, value, null, data, Now);

    private static async Task<int> FireAsync(RuleEngine engine, int times, Func<FraudSignal> signal, string rule)
    {
        var fired = 0;
        for (var i = 0; i < times; i++)
            fired += (await engine.EvaluateAsync(signal())).Count(h => h.Rule == rule);
        return fired;
    }

    [Fact]
    public async Task Credential_stuffing_fires_exactly_once_per_burst()
    {
        var engine = Engine();
        var fired = await FireAsync(engine, 40, () => Signal(FraudSignalTypes.LoginFailed, ip: "1.2.3.4"), "credential_stuffing_ip");
        fired.ShouldBe(1);
    }

    [Fact]
    public async Task Credential_stuffing_is_not_applied_to_a_user_score()
    {
        var engine = Engine();
        RuleHit? hit = null;
        for (var i = 0; i < 10; i++)
            hit = (await engine.EvaluateAsync(Signal(FraudSignalTypes.LoginFailed, ip: "1.2.3.4"))).FirstOrDefault() ?? hit;
        hit.ShouldNotBeNull();
        hit.ApplyToUser.ShouldBeFalse();
    }

    [Fact]
    public async Task Eight_failed_logins_on_one_account_raise_an_alert()
    {
        var user = Guid.NewGuid();
        var fired = await FireAsync(Engine(), 8, () => Signal(FraudSignalTypes.LoginFailed, user), "account_takeover_attempts");
        fired.ShouldBe(1);
    }

    [Fact]
    public async Task Successful_login_after_failures_is_suspicious()
    {
        var user = Guid.NewGuid();
        var engine = Engine();
        for (var i = 0; i < 5; i++) await engine.EvaluateAsync(Signal(FraudSignalTypes.LoginFailed, user));
        var hits = await engine.EvaluateAsync(Signal(FraudSignalTypes.LoginSucceeded, user));
        hits.ShouldContain(h => h.Rule == "login_after_failures");
    }

    [Fact]
    public async Task Clean_login_raises_nothing()
    {
        (await Engine().EvaluateAsync(Signal(FraudSignalTypes.LoginSucceeded, Guid.NewGuid()))).ShouldBeEmpty();
    }

    [Fact]
    public async Task Third_account_on_a_device_is_flagged()
    {
        var engine = Engine();
        var fired = await FireAsync(engine, 3, () => Signal(FraudSignalTypes.Registered, Guid.NewGuid(), "9.9.9.9", "device-1"), "multi_account_device");
        fired.ShouldBe(1);
    }

    [Fact]
    public async Task Chargeback_is_critical_and_linked_to_the_order()
    {
        var order = Guid.NewGuid();
        var hits = await Engine().EvaluateAsync(Signal(FraudSignalTypes.PaymentFailed, Guid.NewGuid(),
            data: new() { ["reason"] = "chargeback", ["orderId"] = order.ToString() }));
        var hit = hits.ShouldHaveSingleItem();
        hit.Rule.ShouldBe("chargeback");
        hit.OrderId.ShouldBe(order);
        hit.ScoreDelta.ShouldBeGreaterThanOrEqualTo(50);
    }

    [Fact]
    public async Task Risk_blocked_payments_do_not_feed_back_into_the_score()
    {
        var hits = await Engine().EvaluateAsync(Signal(FraudSignalTypes.PaymentFailed, Guid.NewGuid(), data: new() { ["reason"] = "risk_blocked" }));
        hits.ShouldBeEmpty();
    }

    [Fact]
    public async Task Three_failed_cards_in_an_hour_look_like_card_testing()
    {
        var user = Guid.NewGuid();
        var fired = await FireAsync(Engine(), 3, () => Signal(FraudSignalTypes.PaymentFailed, user, data: new() { ["reason"] = "card_declined" }), "card_testing");
        fired.ShouldBe(1);
    }

    [Fact]
    public async Task High_value_order_from_a_new_account_holds_the_order()
    {
        var engine = Engine(age: TimeSpan.FromHours(5));
        var hits = await engine.EvaluateAsync(Signal(FraudSignalTypes.OrderCreated, Guid.NewGuid(), value: 800m));
        hits.ShouldContain(h => h.Rule == "new_account_high_value" && h.HoldOrder);
    }

    [Fact]
    public async Task High_value_order_from_an_established_account_is_fine()
    {
        var hits = await Engine(age: TimeSpan.FromDays(90)).EvaluateAsync(Signal(FraudSignalTypes.OrderCreated, Guid.NewGuid(), value: 5000m));
        hits.ShouldBeEmpty();
    }

    [Fact]
    public async Task Bruteforcing_the_handover_code_holds_the_order()
    {
        var traveler = Guid.NewGuid();
        var engine = Engine();
        var all = new List<RuleHit>();
        for (var i = 0; i < 5; i++) all.AddRange(await engine.EvaluateAsync(Signal(FraudSignalTypes.HandoverCodeFailed, traveler)));
        all.Select(h => h.Rule).ShouldBe(["handover_code_guessing", "handover_code_bruteforce"]);
        all.Last().HoldOrder.ShouldBeTrue();
    }

    [Fact]
    public async Task Repeated_chat_leaks_escalate()
    {
        var user = Guid.NewGuid();
        var engine = Engine();
        var rules = new List<string>();
        for (var i = 0; i < 6; i++) rules.AddRange((await engine.EvaluateAsync(Signal(FraudSignalTypes.ChatFlagged, user))).Select(h => h.Rule));
        rules.ShouldBe(["offplatform_solicitation", "persistent_offplatform_solicitation"]);
    }

    [Fact]
    public async Task Large_payout_from_a_new_account_trips_two_rules()
    {
        var hits = await Engine(age: TimeSpan.FromHours(10)).EvaluateAsync(Signal(FraudSignalTypes.PayoutRequested, Guid.NewGuid(), value: 3000m));
        hits.Select(h => h.Rule).ShouldBe(["large_payout", "early_payout"], ignoreOrder: true);
    }

    [Fact]
    public async Task Signals_without_a_user_are_ignored_by_user_rules()
    {
        (await Engine().EvaluateAsync(Signal(FraudSignalTypes.ChatFlagged))).ShouldBeEmpty();
    }
}
