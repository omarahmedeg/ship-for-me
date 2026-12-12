using ShipForMe.BuildingBlocks.Common;
using ShipForMe.Orders.Domain;
using S = ShipForMe.Contracts.Orders.OrderStatuses;

namespace ShipForMe.UnitTests.Orders;

public class OrderStateMachineTests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _traveler = Guid.NewGuid();
    private readonly Guid _requester = Guid.NewGuid();

    private Order NewOrder(decimal itemPrice = 50m) =>
        Order.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), _traveler, _requester, itemPrice, 10m, 2m, "USD", "protected", T0);

    private Order Funded(decimal itemPrice = 50m)
    {
        var o = NewOrder(itemPrice);
        o.MarkFunded(T0);
        return o;
    }

    private Order Delivered()
    {
        var o = Funded();
        o.MarkPurchased(_traveler, Guid.NewGuid(), null, T0);
        o.MarkInTransit(_traveler, null, T0);
        o.MarkDelivered(_traveler, T0);
        return o;
    }

    [Fact]
    public void New_order_awaits_payment_for_24_hours()
    {
        var o = NewOrder();
        o.Status.ShouldBe(S.AwaitingPayment);
        o.PaymentDeadline.ShouldBe(T0.AddHours(24));
    }

    [Fact]
    public void Happy_path_reaches_completed_and_records_a_timeline()
    {
        var o = Delivered();
        o.AutoConfirmAt.ShouldBe(T0.Add(Order.AutoConfirmWindow));
        o.Confirm(_requester, T0.AddHours(1));
        o.Status.ShouldBe(S.Completed);
        o.AutoConfirmAt.ShouldBeNull();
        o.Timeline.Select(e => e.Type).ShouldBe(["created", "funded", "item_purchased", "in_transit", "delivered", "completed"]);
    }

    [Fact]
    public void Funding_is_idempotent()
    {
        var o = Funded();
        o.MarkFunded(T0.AddMinutes(1)).ShouldBeFalse();
        o.FundedAt.ShouldBe(T0);
    }

    [Fact]
    public void Cannot_fund_a_cancelled_order()
    {
        var o = NewOrder();
        o.Cancel(_requester, false, "changed my mind", T0);
        Should.Throw<AppException>(() => o.MarkFunded(T0)).Code.ShouldBe("invalid_state");
    }

    [Fact]
    public void Only_the_traveler_can_progress_the_order()
    {
        var o = Funded();
        Should.Throw<AppException>(() => o.MarkPurchased(_requester, Guid.NewGuid(), null, T0)).StatusCode.ShouldBe(403);
    }

    [Fact]
    public void Receipt_is_required_when_the_traveler_buys_the_item()
    {
        var o = Funded(50m);
        Should.Throw<AppException>(() => o.MarkPurchased(_traveler, null, null, T0)).Code.ShouldBe("receipt_required");
    }

    [Fact]
    public void Receipt_is_optional_when_the_requester_already_owns_the_item()
    {
        var o = Funded(0m);
        Should.NotThrow(() => o.MarkPurchased(_traveler, null, null, T0));
    }

    [Fact]
    public void Steps_cannot_be_skipped()
    {
        var o = Funded();
        Should.Throw<AppException>(() => o.MarkInTransit(_traveler, null, T0)).Code.ShouldBe("invalid_state");
        Should.Throw<AppException>(() => o.MarkDelivered(_traveler, T0)).Code.ShouldBe("invalid_state");
    }

    [Fact]
    public void Only_the_requester_can_confirm_receipt()
    {
        var o = Delivered();
        Should.Throw<AppException>(() => o.Confirm(_traveler, T0)).StatusCode.ShouldBe(403);
    }

    [Fact]
    public void Auto_complete_only_applies_to_delivered_orders()
    {
        var funded = Funded();
        funded.AutoComplete(T0.AddDays(10));
        funded.Status.ShouldBe(S.Funded);

        var delivered = Delivered();
        delivered.AutoComplete(T0.AddDays(4));
        delivered.Status.ShouldBe(S.Completed);
    }

    [Fact]
    public void Cancelling_before_payment_needs_no_refund()
    {
        var o = NewOrder();
        o.Cancel(null, false, "payment_timeout", T0.AddDays(2)).ShouldBeFalse();
        o.Status.ShouldBe(S.Cancelled);
    }

    [Fact]
    public void Cancelling_after_payment_requires_a_refund()
    {
        var o = Funded();
        o.Cancel(_traveler, false, "cannot travel", T0).ShouldBeTrue();
    }

    [Fact]
    public void Requester_cannot_cancel_after_the_traveler_has_bought_the_item()
    {
        var o = Funded();
        o.MarkPurchased(_traveler, Guid.NewGuid(), null, T0);
        Should.Throw<AppException>(() => o.Cancel(_requester, false, "no", T0)).Code.ShouldBe("cancel_not_allowed");
        o.Cancel(_requester, isStaff: true, "support override", T0).ShouldBeTrue();
    }

    [Fact]
    public void Orders_in_transit_cannot_be_cancelled()
    {
        var o = Funded();
        o.MarkPurchased(_traveler, Guid.NewGuid(), null, T0);
        o.MarkInTransit(_traveler, null, T0);
        Should.Throw<AppException>(() => o.Cancel(_traveler, false, "x", T0)).Code.ShouldBe("cancel_not_allowed");
    }

    [Fact]
    public void Strangers_cannot_cancel()
    {
        var o = Funded();
        Should.Throw<AppException>(() => o.Cancel(Guid.NewGuid(), false, "x", T0)).StatusCode.ShouldBe(403);
    }

    [Fact]
    public void Dispute_freezes_the_auto_confirm_timer_and_resolves_either_way()
    {
        var o = Delivered();
        o.EnterDispute(T0);
        o.Status.ShouldBe(S.Disputed);
        o.AutoConfirmAt.ShouldBeNull();
        o.AutoComplete(T0.AddDays(30));
        o.Status.ShouldBe(S.Disputed);

        o.ResolveDispute(refunded: true, T0.AddDays(2));
        o.Status.ShouldBe(S.Refunded);
    }

    [Fact]
    public void Dispute_resolved_in_favour_of_traveler_completes_the_order()
    {
        var o = Delivered();
        o.EnterDispute(T0);
        o.ResolveDispute(refunded: false, T0);
        o.Status.ShouldBe(S.Completed);
    }

    [Fact]
    public void Dispute_is_not_possible_on_unfunded_or_closed_orders()
    {
        Should.Throw<AppException>(() => NewOrder().EnterDispute(T0));
        var done = Delivered();
        done.Confirm(_requester, T0);
        Should.Throw<AppException>(() => done.EnterDispute(T0));
    }

    [Fact]
    public void Hold_remembers_and_restores_the_previous_status()
    {
        var o = Funded();
        o.MarkPurchased(_traveler, Guid.NewGuid(), null, T0);
        o.Hold("fraud review", T0);
        o.Status.ShouldBe(S.OnHold);
        o.ReleaseHold(Guid.NewGuid(), T0);
        o.Status.ShouldBe(S.ItemPurchased);
    }

    [Fact]
    public void Hold_ignores_unpaid_orders()
    {
        var o = NewOrder();
        o.Hold("fraud review", T0);
        o.Status.ShouldBe(S.AwaitingPayment);
    }

    [Fact]
    public void Releasing_a_hold_on_a_delivered_order_restarts_the_confirm_timer()
    {
        var o = Delivered();
        o.Hold("review", T0);
        var later = T0.AddDays(5);
        o.ReleaseHold(Guid.NewGuid(), later);
        o.Status.ShouldBe(S.Delivered);
        o.AutoConfirmAt.ShouldBe(later.Add(Order.AutoConfirmWindow));
    }

    [Fact]
    public void Dispute_from_hold_returns_to_the_original_status_context()
    {
        var o = Funded();
        o.Hold("review", T0);
        o.EnterDispute(T0);
        o.Status.ShouldBe(S.Disputed);
        o.StatusBeforeInterruption.ShouldBe(S.Funded);
    }
}
