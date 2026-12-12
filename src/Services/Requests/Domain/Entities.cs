using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.Contracts.Marketplace;

namespace ShipForMe.Requests.Domain;

public class DeliveryRequest : Entity
{
    public Guid RequesterId { get; private set; }
    public string Title { get; private set; } = "";
    public string? Description { get; private set; }
    public string Category { get; private set; } = "other";
    public string OriginCountry { get; private set; } = "";
    public string OriginCity { get; private set; } = "";
    public string DestinationCountry { get; private set; } = "";
    public string DestinationCity { get; private set; } = "";
    public string? ItemUrl { get; private set; }
    /// <summary>What the traveler must pay for the item abroad (0 when the requester already has it).</summary>
    public decimal ItemPrice { get; private set; }
    public decimal WeightKg { get; private set; }
    /// <summary>What the requester is willing to pay the traveler for carrying it.</summary>
    public decimal OfferedReward { get; private set; }
    public string Currency { get; private set; } = "USD";
    public DateTimeOffset? NeededBy { get; private set; }
    public Guid[] ImageFileIds { get; private set; } = [];
    public string Status { get; private set; } = RequestStatuses.Open;
    public uint Version { get; private set; }

    private DeliveryRequest() { }

    public static DeliveryRequest Create(
        Guid requesterId, string title, string? description, string category,
        string originCountry, string originCity, string destinationCountry, string destinationCity,
        string? itemUrl, decimal itemPrice, decimal weightKg, decimal offeredReward, string currency,
        DateTimeOffset? neededBy, Guid[] imageFileIds)
    {
        var r = new DeliveryRequest { RequesterId = requesterId };
        r.Apply(title, description, category, originCountry, originCity, destinationCountry, destinationCity,
            itemUrl, itemPrice, weightKg, offeredReward, currency, neededBy, imageFileIds);
        return r;
    }

    public void Update(
        string title, string? description, string category,
        string originCountry, string originCity, string destinationCountry, string destinationCity,
        string? itemUrl, decimal itemPrice, decimal weightKg, decimal offeredReward, string currency,
        DateTimeOffset? neededBy, Guid[] imageFileIds)
    {
        if (Status != RequestStatuses.Open)
            throw AppException.Conflict("request_not_editable", "Only open requests can be edited.");
        Apply(title, description, category, originCountry, originCity, destinationCountry, destinationCity,
            itemUrl, itemPrice, weightKg, offeredReward, currency, neededBy, imageFileIds);
        Touch();
    }

    public void Cancel()
    {
        if (Status != RequestStatuses.Open)
            throw AppException.Conflict("request_not_cancellable",
                Status == RequestStatuses.Matched ? "This request already has an order in progress." : "This request is already closed.");
        Status = RequestStatuses.Cancelled;
        Touch();
    }

    public void MarkMatched() { if (Status == RequestStatuses.Open) { Status = RequestStatuses.Matched; Touch(); } }

    public void Reopen(DateTimeOffset now)
    {
        if (Status != RequestStatuses.Matched) return;
        Status = NeededBy is { } due && due < now ? RequestStatuses.Expired : RequestStatuses.Open;
        Touch();
    }

    public void Complete() { if (Status == RequestStatuses.Matched) { Status = RequestStatuses.Completed; Touch(); } }

    public void Expire() { if (Status == RequestStatuses.Open) { Status = RequestStatuses.Expired; Touch(); } }

    private void Apply(
        string title, string? description, string category,
        string originCountry, string originCity, string destinationCountry, string destinationCity,
        string? itemUrl, decimal itemPrice, decimal weightKg, decimal offeredReward, string currency,
        DateTimeOffset? neededBy, Guid[] imageFileIds)
    {
        Title = title.Trim();
        Description = description?.Trim();
        Category = category.ToLowerInvariant();
        OriginCountry = originCountry.ToUpperInvariant();
        OriginCity = originCity.Trim();
        DestinationCountry = destinationCountry.ToUpperInvariant();
        DestinationCity = destinationCity.Trim();
        ItemUrl = itemUrl?.Trim();
        ItemPrice = itemPrice;
        WeightKg = weightKg;
        OfferedReward = offeredReward;
        Currency = currency.ToUpperInvariant();
        NeededBy = neededBy;
        ImageFileIds = imageFileIds;
    }

    public RequestUpserted ToEvent() => new(
        Id, RequesterId, Title, OriginCountry, OriginCity, DestinationCountry, DestinationCity,
        WeightKg, ItemPrice, OfferedReward, Currency, NeededBy, Status, UpdatedAt);
}

public class RequesterInfo
{
    public Guid UserId { get; set; }
    public string DisplayName { get; set; } = "";
    public bool KycVerified { get; set; }
    public int TrustScore { get; set; }
    public decimal AverageRating { get; set; }
    public int RatingCount { get; set; }
    public int CompletedOrders { get; set; }
    public bool IsBlocked { get; set; }

    public static string ToDisplayName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length switch
        {
            0 => "Member",
            1 => parts[0],
            _ => $"{parts[0]} {char.ToUpperInvariant(parts[^1][0])}."
        };
    }
}

public class KnownFile
{
    public Guid FileId { get; set; }
    public Guid OwnerId { get; set; }
    public string Purpose { get; set; } = "";
    public string Status { get; set; } = "";
}

public static class ProhibitedItems
{
    /// <summary>Returns the matched prohibited keyword (if any) in the supplied free text.</summary>
    public static string? Find(params string?[] texts)
    {
        var haystack = string.Join(' ', texts.Where(t => !string.IsNullOrWhiteSpace(t))).ToLowerInvariant();
        return ItemCategories.ProhibitedKeywords.FirstOrDefault(k => ContainsWord(haystack, k));
    }

    private static bool ContainsWord(string haystack, string needle)
    {
        var index = 0;
        while ((index = haystack.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
        {
            var before = index == 0 || !char.IsLetter(haystack[index - 1]);
            var end = index + needle.Length;
            var after = end >= haystack.Length || !char.IsLetter(haystack[end]);
            if (before && after) return true;
            index = end;
        }
        return false;
    }
}
