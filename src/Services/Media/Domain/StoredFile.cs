using ShipForMe.BuildingBlocks.Persistence;
using ShipForMe.Contracts.Media;

namespace ShipForMe.Media.Domain;

public enum StoredFileState { Created, Uploaded, Scanning, Clean, Infected, Rejected, Deleted }

public class StoredFile : Entity
{
    public Guid OwnerId { get; set; }
    public string Purpose { get; set; } = "";
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long DeclaredSize { get; set; }
    public long? ActualSize { get; set; }
    public string Key { get; set; } = "";
    public StoredFileState State { get; set; } = StoredFileState.Created;
    public string? RejectReason { get; set; }
    public DateTimeOffset? ScannedAt { get; set; }

    public void Touched() => Touch();

    /// <summary>Public-facing status (what other services and the UI understand).</summary>
    public string PublicStatus => State switch
    {
        StoredFileState.Clean => FileStatuses.Clean,
        StoredFileState.Infected => FileStatuses.Infected,
        StoredFileState.Rejected or StoredFileState.Deleted => FileStatuses.Rejected,
        _ => FileStatuses.Pending
    };
}

public class FileGrant
{
    public Guid FileId { get; set; }
    public Guid UserId { get; set; }
}

/// <summary>Allowed content types and size limits per upload purpose.</summary>
public static class UploadRules
{
    private static readonly string[] Images = ["image/jpeg", "image/png", "image/webp"];
    private static readonly string[] ImagesAndPdf = ["image/jpeg", "image/png", "image/webp", "application/pdf"];

    public static string[] AllowedTypes(string purpose) => purpose switch
    {
        FilePurposes.Avatar or FilePurposes.ItemImage or FilePurposes.KycSelfie => Images,
        _ => ImagesAndPdf
    };

    public static long MaxBytes(string purpose) => purpose == FilePurposes.Avatar ? 5 * 1024 * 1024 : 10 * 1024 * 1024;

    public static string Extension(string contentType) => contentType switch
    {
        "image/jpeg" => ".jpg",
        "image/png" => ".png",
        "image/webp" => ".webp",
        "application/pdf" => ".pdf",
        _ => ".bin"
    };

    /// <summary>Checks the real content (magic bytes) against the declared type, so a renamed executable is rejected.</summary>
    public static bool SignatureMatches(string contentType, ReadOnlySpan<byte> head)
    {
        return contentType switch
        {
            "image/jpeg" => head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF,
            "image/png" => head.Length >= 8 && head[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            "image/webp" => head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8) && head[8..12].SequenceEqual("WEBP"u8),
            "application/pdf" => head.Length >= 5 && head[..5].SequenceEqual("%PDF-"u8),
            _ => false
        };
    }
}
