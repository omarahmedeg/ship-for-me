namespace ShipForMe.Contracts.Media;

public static class FilePurposes
{
    public const string KycDocument = "kyc-document";
    public const string KycSelfie = "kyc-selfie";
    public const string Avatar = "avatar";
    public const string ItemImage = "item-image";
    public const string DisputeEvidence = "dispute-evidence";
    public const string ChatAttachment = "chat-attachment";

    public static readonly string[] All = [KycDocument, KycSelfie, Avatar, ItemImage, DisputeEvidence, ChatAttachment];

    /// <summary>Private purposes are only downloadable by the owner and staff.</summary>
    public static bool IsPrivate(string purpose) => purpose is KycDocument or KycSelfie or DisputeEvidence or ChatAttachment;
}

public static class FileStatuses
{
    public const string Pending = "Pending";
    public const string Clean = "Clean";
    public const string Infected = "Infected";
    public const string Rejected = "Rejected";
}
