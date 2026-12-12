using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ShipForMe.BuildingBlocks.Common;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.BuildingBlocks.Redis;
using ShipForMe.Contracts.Media;
using ShipForMe.Media.Data;
using ShipForMe.Media.Domain;

namespace ShipForMe.Media.Services;

public record UploadUrlRequest(string Purpose, string FileName, string ContentType, long SizeBytes);
public record UploadUrlResponse(Guid FileId, string UploadUrl, Dictionary<string, string> Headers, DateTimeOffset ExpiresAt);
public record FileDto(Guid Id, string Purpose, string FileName, string ContentType, long Size, string Status, DateTimeOffset CreatedAt);
public record DownloadUrlResponse(string Url, DateTimeOffset ExpiresAt);
public record ShareRequest(Guid[] UserIds);

public class UploadUrlValidator : AbstractValidator<UploadUrlRequest>
{
    public UploadUrlValidator()
    {
        RuleFor(x => x.Purpose).Must(p => FilePurposes.All.Contains(p)).WithMessage("Unknown purpose.");
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.ContentType).NotEmpty();
        RuleFor(x => x.SizeBytes).GreaterThan(0);
        RuleFor(x => x).Must(x => UploadRules.AllowedTypes(x.Purpose).Contains(x.ContentType))
            .WithMessage("This file type is not allowed for the selected purpose.").When(x => FilePurposes.All.Contains(x.Purpose));
        RuleFor(x => x).Must(x => x.SizeBytes <= UploadRules.MaxBytes(x.Purpose))
            .WithMessage("The file is too large.").When(x => FilePurposes.All.Contains(x.Purpose));
    }
}

public class ShareValidator : AbstractValidator<ShareRequest>
{
    public ShareValidator() => RuleFor(x => x.UserIds).NotEmpty().Must(u => u.Length <= 5).WithMessage("At most 5 users.");
}

public sealed class MediaService(
    MediaDb db, IObjectStorage storage, IRateLimiter limiter, IAuditLog audit, TimeProvider clock)
{
    private static readonly TimeSpan UploadLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan DownloadLifetime = TimeSpan.FromMinutes(5);

    public async Task<UploadUrlResponse> CreateUploadAsync(Guid userId, UploadUrlRequest req, CancellationToken ct)
    {
        var limit = await limiter.TryAcquireAsync($"upload:{userId}", 60, TimeSpan.FromHours(1));
        if (!limit.Allowed) throw AppException.TooManyRequests("Too many uploads. Please try again later.");

        var waiting = await db.Files.CountAsync(f => f.OwnerId == userId && f.State == StoredFileState.Created, ct);
        if (waiting >= 50) throw AppException.TooManyRequests("Finish your pending uploads first.");

        var file = new StoredFile
        {
            OwnerId = userId,
            Purpose = req.Purpose,
            FileName = SafeName(req.FileName),
            ContentType = req.ContentType,
            DeclaredSize = req.SizeBytes
        };
        file.Key = $"{req.Purpose}/{userId:N}/{file.Id:N}{UploadRules.Extension(req.ContentType)}";
        db.Files.Add(file);
        await db.SaveChangesAsync(ct);

        var url = storage.PresignUpload(file.Key, file.ContentType, UploadLifetime);
        return new UploadUrlResponse(file.Id, url, new() { ["Content-Type"] = file.ContentType }, clock.GetUtcNow().Add(UploadLifetime));
    }

    public async Task<FileDto> CompleteAsync(Guid fileId, Guid userId, CancellationToken ct)
    {
        var file = await db.Files.SingleOrDefaultAsync(f => f.Id == fileId && f.OwnerId == userId, ct)
                   ?? throw AppException.NotFound("File", fileId);
        if (file.State != StoredFileState.Created) return ToDto(file);

        var info = await storage.HeadAsync(file.Key, ct)
                   ?? throw AppException.Conflict("upload_missing", "The file has not been uploaded yet.");

        if (info.Size > UploadRules.MaxBytes(file.Purpose) || info.Size != file.DeclaredSize)
        {
            await storage.DeleteAsync(file.Key, ct);
            file.State = StoredFileState.Rejected;
            file.RejectReason = "size_mismatch";
            file.Touched();
            await db.SaveChangesAsync(ct);
            throw AppException.Unprocessable("size_mismatch", "The uploaded file does not match what was declared.");
        }

        file.ActualSize = info.Size;
        file.State = StoredFileState.Uploaded;
        file.Touched();
        await db.SaveChangesAsync(ct);
        return ToDto(file);
    }

    public async Task<FileDto> GetAsync(Guid fileId, Guid userId, bool isStaff, CancellationToken ct)
    {
        var file = await LoadReadableAsync(fileId, userId, isStaff, ct);
        return ToDto(file);
    }

    public async Task<DownloadUrlResponse> DownloadUrlAsync(Guid fileId, Guid userId, bool isStaff, CancellationToken ct)
    {
        var file = await LoadReadableAsync(fileId, userId, isStaff, ct);
        if (isStaff && file.OwnerId != userId && FilePurposes.IsPrivate(file.Purpose))
            audit.Record("file.viewed", "file", fileId.ToString(), new { file.Purpose, file.OwnerId }, userId);
        await db.SaveChangesAsync(ct);

        var url = storage.PresignDownload(file.Key, file.FileName, DownloadLifetime);
        return new DownloadUrlResponse(url, clock.GetUtcNow().Add(DownloadLifetime));
    }

    public async Task ShareAsync(Guid fileId, Guid ownerId, Guid[] userIds, CancellationToken ct)
    {
        var file = await db.Files.AsNoTracking().SingleOrDefaultAsync(f => f.Id == fileId && f.OwnerId == ownerId, ct)
                   ?? throw AppException.NotFound("File", fileId);
        var existing = await db.Grants.Where(g => g.FileId == file.Id).Select(g => g.UserId).ToListAsync(ct);
        foreach (var uid in userIds.Distinct().Except(existing).Where(u => u != ownerId))
            db.Grants.Add(new FileGrant { FileId = file.Id, UserId = uid });
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(Guid fileId, Guid userId, bool isStaff, CancellationToken ct)
    {
        var file = await db.Files.SingleOrDefaultAsync(f => f.Id == fileId && (f.OwnerId == userId || isStaff), ct)
                   ?? throw AppException.NotFound("File", fileId);
        if (file.State == StoredFileState.Deleted) return;

        file.State = StoredFileState.Deleted;
        file.Touched();
        await storage.DeleteAsync(file.Key, ct);
        audit.Record("file.deleted", "file", fileId.ToString(), new { file.Purpose }, userId);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Owners can read their own files (unless infected or removed). Everyone else only sees clean files, and
    /// private purposes additionally need an explicit grant from the owner.
    /// </summary>
    private async Task<StoredFile> LoadReadableAsync(Guid fileId, Guid userId, bool isStaff, CancellationToken ct)
    {
        var file = await db.Files.AsNoTracking().SingleOrDefaultAsync(f => f.Id == fileId, ct)
                   ?? throw AppException.NotFound("File", fileId);

        var removed = file.State is StoredFileState.Infected or StoredFileState.Deleted or StoredFileState.Rejected or StoredFileState.Created;
        if (removed) throw AppException.NotFound("File", fileId);
        if (isStaff || file.OwnerId == userId) return file;

        if (file.State != StoredFileState.Clean) throw AppException.NotFound("File", fileId);
        if (!FilePurposes.IsPrivate(file.Purpose)) return file;
        if (await db.Grants.AnyAsync(g => g.FileId == fileId && g.UserId == userId, ct)) return file;
        throw AppException.NotFound("File", fileId);
    }

    private static string SafeName(string name)
    {
        var clean = new string(Path.GetFileName(name).Where(c => !char.IsControl(c)).ToArray()).Trim();
        return string.IsNullOrEmpty(clean) ? "file" : clean.Length > 200 ? clean[..200] : clean;
    }

    private static FileDto ToDto(StoredFile f) =>
        new(f.Id, f.Purpose, f.FileName, f.ContentType, f.ActualSize ?? f.DeclaredSize, f.PublicStatus, f.CreatedAt);
}
