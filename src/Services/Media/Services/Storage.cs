using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;

namespace ShipForMe.Media.Services;

public class StorageOptions
{
    /// <summary>Endpoint the service itself talks to (e.g. http://minio:9000). Empty means AWS S3.</summary>
    public string ServiceUrl { get; set; } = "";
    /// <summary>Endpoint browsers use for presigned URLs (e.g. http://localhost:9000). Defaults to ServiceUrl.</summary>
    public string PublicUrl { get; set; } = "";
    public string Region { get; set; } = "us-east-1";
    public string Bucket { get; set; } = "shipforme-files";
    public string AccessKey { get; set; } = "";
    public string SecretKey { get; set; } = "";
    public bool ForcePathStyle { get; set; } = true;
}

public record ObjectInfo(long Size, string ContentType);

public interface IObjectStorage
{
    Task EnsureBucketAsync(CancellationToken ct);
    string PresignUpload(string key, string contentType, TimeSpan lifetime);
    string PresignDownload(string key, string fileName, TimeSpan lifetime);
    Task<ObjectInfo?> HeadAsync(string key, CancellationToken ct);
    Task<Stream> OpenReadAsync(string key, CancellationToken ct);
    Task DeleteAsync(string key, CancellationToken ct);
}

/// <summary>S3-compatible storage (AWS S3, MinIO, R2). Uploads and downloads go straight to storage via presigned URLs.</summary>
public sealed class S3ObjectStorage : IObjectStorage
{
    private readonly StorageOptions _o;
    private readonly AmazonS3Client _client;
    private readonly AmazonS3Client _signer;

    public S3ObjectStorage(IOptions<StorageOptions> options)
    {
        _o = options.Value;
        var credentials = new BasicAWSCredentials(_o.AccessKey, _o.SecretKey);
        _client = new AmazonS3Client(credentials, Config(_o.ServiceUrl));
        // Presigned URLs are signed for a specific host, so sign with the browser-facing endpoint.
        _signer = new AmazonS3Client(credentials, Config(string.IsNullOrWhiteSpace(_o.PublicUrl) ? _o.ServiceUrl : _o.PublicUrl));
    }

    private AmazonS3Config Config(string serviceUrl)
    {
        var config = new AmazonS3Config { ForcePathStyle = _o.ForcePathStyle };
        if (!string.IsNullOrWhiteSpace(serviceUrl))
        {
            config.ServiceURL = serviceUrl;
            config.AuthenticationRegion = _o.Region;
        }
        else
        {
            config.RegionEndpoint = RegionEndpoint.GetBySystemName(_o.Region);
        }
        return config;
    }

    public async Task EnsureBucketAsync(CancellationToken ct)
    {
        try
        {
            await _client.PutBucketAsync(new PutBucketRequest { BucketName = _o.Bucket }, ct);
        }
        catch (AmazonS3Exception ex) when (ex.ErrorCode is "BucketAlreadyOwnedByYou" or "BucketAlreadyExists") { }
    }

    // The SDK signs https by default; honour the configured public endpoint's scheme (plain http for local MinIO).
    private Protocol SigningProtocol =>
        (string.IsNullOrWhiteSpace(_o.PublicUrl) ? _o.ServiceUrl : _o.PublicUrl).StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? Protocol.HTTP : Protocol.HTTPS;

    public string PresignUpload(string key, string contentType, TimeSpan lifetime) =>
        _signer.GetPreSignedURL(new GetPreSignedUrlRequest
        {
            BucketName = _o.Bucket,
            Key = key,
            Verb = HttpVerb.PUT,
            ContentType = contentType,
            Expires = DateTime.UtcNow.Add(lifetime),
            Protocol = SigningProtocol
        });

    public string PresignDownload(string key, string fileName, TimeSpan lifetime) =>
        _signer.GetPreSignedURL(new GetPreSignedUrlRequest
        {
            BucketName = _o.Bucket,
            Key = key,
            Verb = HttpVerb.GET,
            Expires = DateTime.UtcNow.Add(lifetime),
            Protocol = SigningProtocol,
            ResponseHeaderOverrides = new ResponseHeaderOverrides
            {
                ContentDisposition = $"inline; filename=\"{Sanitize(fileName)}\"",
                ContentType = null
            }
        });

    public async Task<ObjectInfo?> HeadAsync(string key, CancellationToken ct)
    {
        try
        {
            var r = await _client.GetObjectMetadataAsync(_o.Bucket, key, ct);
            return new ObjectInfo(r.ContentLength, r.Headers.ContentType);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound) { return null; }
    }

    public async Task<Stream> OpenReadAsync(string key, CancellationToken ct) =>
        (await _client.GetObjectAsync(_o.Bucket, key, ct)).ResponseStream;

    public async Task DeleteAsync(string key, CancellationToken ct) =>
        await _client.DeleteObjectAsync(_o.Bucket, key, ct);

    private static string Sanitize(string name) =>
        new(name.Where(c => !char.IsControl(c) && c is not ('"' or '\\' or '/')).ToArray());
}
