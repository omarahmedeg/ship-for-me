using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Payments.Domain;

namespace ShipForMe.UnitTests.Payments;

public class FeeAndLedgerTests
{
    private static readonly FeeOptions Fees = new();
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static Payment NewPayment(decimal item, decimal reward)
    {
        var fees = FeeCalculator.Calculate(item, reward, Fees);
        return Payment.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "USD", item, reward, fees, Now.AddDays(1));
    }

    [Theory]
    [InlineData(100, 20, 6.00, 2.00)]   // 5% of 120
    [InlineData(5, 1, 1.00, 0.10)]      // minimum service fee applies
    [InlineData(2000, 500, 50.00, 50.00)] // service fee capped
    public void Fees_follow_the_documented_formula(double item, double reward, double serviceFee, double commission)
    {
        var f = FeeCalculator.Calculate((decimal)item, (decimal)reward, Fees);
        f.ServiceFee.ShouldBe((decimal)serviceFee);
        f.TravelerCommission.ShouldBe((decimal)commission);
    }

    [Fact]
    public void Totals_add_up_and_platform_keeps_fee_plus_commission()
    {
        var p = NewPayment(100m, 20m);
        p.Total.ShouldBe(126m);
        p.TravelerNet.ShouldBe(118m);
        p.PlatformRevenue.ShouldBe(8m);
        (p.TravelerNet + p.PlatformRevenue).ShouldBe(p.Total);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(33.33)]
    [InlineData(60)]
    [InlineData(120)]
    [InlineData(500)]  // more than the base amount is clamped
    public void Split_always_conserves_money(double requested)
    {
        var p = NewPayment(100m, 20m);
        var s = FeeCalculator.ComputeSplit(p, (decimal)requested);
        (s.Refund + s.TravelerNet + s.PlatformRevenue).ShouldBe(p.Total);
        s.Refund.ShouldBeLessThanOrEqualTo(120m);
        s.PlatformRevenue.ShouldBeGreaterThanOrEqualTo(p.ServiceFee);
    }

    [Fact]
    public void Full_refund_split_returns_everything_except_the_service_fee()
    {
        var p = NewPayment(100m, 20m);
        var s = FeeCalculator.ComputeSplit(p, 120m);
        s.Refund.ShouldBe(120m);
        s.TravelerNet.ShouldBe(0m);
        s.PlatformRevenue.ShouldBe(p.ServiceFee);
    }

    [Fact]
    public void Ledger_rejects_unbalanced_transactions()
    {
        Should.Throw<InvalidOperationException>(() => new LedgerTransaction("x", "t", null, "USD",
            [(Accounts.ExternalPsp, -10m), (Accounts.Escrow(Guid.NewGuid()), 9m)]));
    }

    [Fact]
    public void Ledger_accepts_balanced_transactions_and_drops_zero_lines()
    {
        var order = Guid.NewGuid();
        var tx = new LedgerTransaction("capture:1", "capture", order, "USD",
            [(Accounts.ExternalPsp, -126m), (Accounts.Escrow(order), 126m), (Accounts.PlatformRevenue, 0m)]);
        tx.Entries.Count.ShouldBe(2);
        tx.Entries.Sum(e => e.Amount).ShouldBe(0m);
    }

    [Fact]
    public void Held_payment_can_be_released_once_only()
    {
        var p = NewPayment(100m, 20m);
        p.MarkHeld(Now).ShouldBeTrue();
        p.MarkHeld(Now).ShouldBeFalse(); // idempotent redelivery
        p.Release(Now);
        Should.Throw<AppException>(() => p.Release(Now)).Code.ShouldBe("invalid_state");
        Should.Throw<AppException>(() => p.Refund(Now));
    }

    [Fact]
    public void Late_charge_on_a_cancelled_payment_is_still_captured()
    {
        var p = NewPayment(100m, 20m);
        p.Cancel();
        p.Status.ShouldBe(PaymentStatus.Cancelled);
        p.MarkHeld(Now).ShouldBeTrue();
        p.Status.ShouldBe(PaymentStatus.Held);
    }

    [Fact]
    public void Refund_marks_the_full_total_as_refunded()
    {
        var p = NewPayment(100m, 20m);
        p.MarkHeld(Now);
        p.Refund(Now);
        p.RefundedAmount.ShouldBe(126m);
        p.Status.ShouldBe(PaymentStatus.Refunded);
    }
}
