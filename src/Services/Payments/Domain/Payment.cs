using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Persistence;

namespace ShipForMe.Payments.Domain;

public enum PaymentStatus { Pending, Held, Released, Refunded, Split, Cancelled }

/// <summary>
/// The money side of an order. Amounts are fixed when the order is created so a later fee change never
/// alters what the requester agreed to pay.
/// Total = ItemPrice + Reward + ServiceFee (charged to the requester).
/// The traveler receives ItemPrice + Reward - TravelerCommission; the platform keeps ServiceFee + TravelerCommission.
/// </summary>
public class Payment : Entity
{
    public Guid OrderId { get; private set; }
    public Guid RequesterId { get; private set; }
    public Guid TravelerId { get; private set; }
    public string Currency { get; private set; } = "USD";
    public decimal ItemPrice { get; private set; }
    public decimal Reward { get; private set; }
    public decimal ServiceFee { get; private set; }
    public decimal TravelerCommission { get; private set; }
    public DateTimeOffset Deadline { get; private set; }

    public PaymentStatus Status { get; private set; } = PaymentStatus.Pending;
    public string Provider { get; private set; } = "";
    public string? ProviderPaymentId { get; private set; }
    public string? ClientSecret { get; private set; }
    public string? LastError { get; private set; }
    public DateTimeOffset? HeldAt { get; private set; }
    public DateTimeOffset? SettledAt { get; private set; }
    public decimal RefundedAmount { get; private set; }
    public uint Version { get; private set; }

    private Payment() { }

    public decimal Total => ItemPrice + Reward + ServiceFee;
    public decimal TravelerNet => ItemPrice + Reward - TravelerCommission;
    public decimal PlatformRevenue => ServiceFee + TravelerCommission;

    public static Payment Create(
        Guid orderId, Guid requesterId, Guid travelerId, string currency,
        decimal itemPrice, decimal reward, FeeBreakdown fees, DateTimeOffset deadline) => new()
    {
        OrderId = orderId,
        RequesterId = requesterId,
        TravelerId = travelerId,
        Currency = currency,
        ItemPrice = itemPrice,
        Reward = reward,
        ServiceFee = fees.ServiceFee,
        TravelerCommission = fees.TravelerCommission,
        Deadline = deadline
    };

    public void AttachIntent(string provider, string providerPaymentId, string? clientSecret)
    {
        Provider = provider;
        ProviderPaymentId = providerPaymentId;
        ClientSecret = clientSecret;
        Touch();
    }

    public void RecordFailure(string error)
    {
        LastError = error.Length > 300 ? error[..300] : error;
        Touch();
    }

    /// <summary>
    /// Idempotent. Accepts a Cancelled payment too: the card can be charged just as the order times out,
    /// and that money must be captured so it can be refunded.
    /// </summary>
    public bool MarkHeld(DateTimeOffset now)
    {
        if (Status == PaymentStatus.Held) return false;
        if (Status is not (PaymentStatus.Pending or PaymentStatus.Cancelled))
            throw AppException.Conflict("invalid_state", $"Payment is already {Status}.");
        Status = PaymentStatus.Held;
        HeldAt = now;
        LastError = null;
        ClientSecret = null;
        Touch();
        return true;
    }

    public void Cancel()
    {
        if (Status != PaymentStatus.Pending) return;
        Status = PaymentStatus.Cancelled;
        ClientSecret = null;
        Touch();
    }

    public void Release(DateTimeOffset now)
    {
        RequireHeld();
        Status = PaymentStatus.Released;
        SettledAt = now;
        Touch();
    }

    public void Refund(DateTimeOffset now)
    {
        RequireHeld();
        Status = PaymentStatus.Refunded;
        RefundedAmount = Total;
        SettledAt = now;
        Touch();
    }

    /// <summary>A dispute decided on a partial refund of the item and reward portion.</summary>
    public SplitAmounts Split(decimal requestedRefund, DateTimeOffset now)
    {
        RequireHeld();
        var split = FeeCalculator.ComputeSplit(this, requestedRefund);
        Status = PaymentStatus.Split;
        RefundedAmount = split.Refund;
        SettledAt = now;
        Touch();
        return split;
    }

    private void RequireHeld()
    {
        if (Status != PaymentStatus.Held)
            throw AppException.Conflict("invalid_state", $"Payment is {Status}, funds are not held.");
    }
}

public record FeeBreakdown(decimal ServiceFee, decimal TravelerCommission);

public record SplitAmounts(decimal Refund, decimal TravelerNet, decimal PlatformRevenue);

public class FeeOptions
{
    public decimal ServiceFeePercent { get; set; } = 5m;
    public decimal ServiceFeeMin { get; set; } = 1m;
    public decimal ServiceFeeMax { get; set; } = 50m;
    public decimal TravelerCommissionPercent { get; set; } = 10m;
}

public static class FeeCalculator
{
    public static decimal Round(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    public static FeeBreakdown Calculate(decimal itemPrice, decimal reward, FeeOptions o)
    {
        var baseAmount = itemPrice + reward;
        var serviceFee = Math.Clamp(Round(baseAmount * o.ServiceFeePercent / 100m), o.ServiceFeeMin, o.ServiceFeeMax);
        var commission = Round(reward * o.TravelerCommissionPercent / 100m);
        return new FeeBreakdown(serviceFee, commission);
    }

    /// <summary>
    /// Split of a held payment when part of (item + reward) is refunded. The service fee is kept, the traveler's
    /// commission shrinks proportionally, and the three parts always add up to the total.
    /// </summary>
    public static SplitAmounts ComputeSplit(Payment p, decimal requestedRefund)
    {
        var baseAmount = p.ItemPrice + p.Reward;
        var refund = Round(Math.Clamp(requestedRefund, 0m, baseAmount));
        var travelerGross = baseAmount - refund;
        var commission = baseAmount == 0 ? 0m : Round(p.TravelerCommission * (travelerGross / baseAmount));
        return new SplitAmounts(refund, travelerGross - commission, p.ServiceFee + commission);
    }
}

// -------------------------------------------------------------------- double-entry ledger

public static class Accounts
{
    public const string ExternalPsp = "external:psp";
    public const string ExternalBank = "external:bank";
    public const string PlatformRevenue = "platform:revenue";
    public const string PayoutsPending = "payouts:pending";

    public static string Escrow(Guid orderId) => $"escrow:{orderId:N}";
    public static string Wallet(Guid userId) => $"wallet:{userId:N}";
}

/// <summary>Every business event is one transaction whose entries add up to zero. A reference makes posting idempotent.</summary>
public class LedgerTransaction
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public string Reference { get; private set; } = "";
    public string Type { get; private set; } = "";
    public Guid? OrderId { get; private set; }
    public string Currency { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public List<LedgerEntry> Entries { get; private set; } = [];

    private LedgerTransaction() { }

    public LedgerTransaction(string reference, string type, Guid? orderId, string currency, IEnumerable<(string Account, decimal Amount)> entries)
    {
        var list = entries.ToList();
        if (list.Sum(e => e.Amount) != 0m)
            throw new InvalidOperationException($"Ledger transaction '{reference}' is unbalanced.");
        Reference = reference;
        Type = type;
        OrderId = orderId;
        Currency = currency;
        Entries = list.Where(e => e.Amount != 0m).Select(e => new LedgerEntry(Id, e.Account, e.Amount, currency)).ToList();
    }
}

public class LedgerEntry
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public Guid TransactionId { get; private set; }
    public string Account { get; private set; } = "";
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = "";

    private LedgerEntry() { }

    public LedgerEntry(Guid transactionId, string account, decimal amount, string currency)
    {
        TransactionId = transactionId;
        Account = account;
        Amount = amount;
        Currency = currency;
    }
}

// -------------------------------------------------------------------- payouts

public enum PayoutStatus { ReviewRequired, Requested, Approved, Paid, Rejected, Cancelled }

public static class PayoutMethods
{
    public static readonly string[] Allowed = ["bank_transfer", "paypal", "wise", "instapay", "vodafone_cash"];
}

public class Payout : Entity
{
    public Guid UserId { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = "";
    public PayoutStatus Status { get; private set; }
    public string Method { get; private set; } = "";
    public string DestinationProtected { get; private set; } = "";
    public string DestinationHint { get; private set; } = "";
    public string? Note { get; private set; }
    public string? ExternalReference { get; private set; }
    public Guid? ProcessedBy { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }
    public uint Version { get; private set; }

    private Payout() { }

    public static Payout Create(Guid userId, decimal amount, string currency, string method, string protectedDestination, string hint, bool needsReview) => new()
    {
        UserId = userId,
        Amount = amount,
        Currency = currency,
        Method = method,
        DestinationProtected = protectedDestination,
        DestinationHint = hint,
        Status = needsReview ? PayoutStatus.ReviewRequired : PayoutStatus.Requested
    };

    public void Approve(Guid adminId, DateTimeOffset now)
    {
        if (Status is not (PayoutStatus.Requested or PayoutStatus.ReviewRequired))
            throw AppException.Conflict("invalid_state", $"Payout is {Status}.");
        Status = PayoutStatus.Approved;
        ProcessedBy = adminId;
        ProcessedAt = now;
        Touch();
    }

    public void MarkPaid(Guid adminId, string reference, DateTimeOffset now)
    {
        if (Status is not (PayoutStatus.Approved or PayoutStatus.Requested or PayoutStatus.ReviewRequired))
            throw AppException.Conflict("invalid_state", $"Payout is {Status}.");
        Status = PayoutStatus.Paid;
        ExternalReference = reference;
        ProcessedBy = adminId;
        ProcessedAt = now;
        Touch();
    }

    public void Reject(Guid adminId, string reason, DateTimeOffset now)
    {
        if (Status is PayoutStatus.Paid or PayoutStatus.Rejected or PayoutStatus.Cancelled)
            throw AppException.Conflict("invalid_state", $"Payout is {Status}.");
        Status = PayoutStatus.Rejected;
        Note = reason;
        ProcessedBy = adminId;
        ProcessedAt = now;
        Touch();
    }

    public void CancelByUser(DateTimeOffset now)
    {
        if (Status is not (PayoutStatus.Requested or PayoutStatus.ReviewRequired))
            throw AppException.Conflict("invalid_state", "Only payouts that are still waiting can be cancelled.");
        Status = PayoutStatus.Cancelled;
        ProcessedAt = now;
        Touch();
    }
}

// -------------------------------------------------------------------- read models and bookkeeping

/// <summary>Local copy of the facts payouts and checkout depend on (from Profiles and Identity events).</summary>
public class UserRisk
{
    public Guid UserId { get; set; }
    public bool KycVerified { get; set; }
    public bool IsBlocked { get; set; }
}

/// <summary>Processed provider webhook events: a redelivered event is acknowledged and ignored.</summary>
public class WebhookEvent
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public DateTimeOffset ReceivedAt { get; set; } = DateTimeOffset.UtcNow;
}
