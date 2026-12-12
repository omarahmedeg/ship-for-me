using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Lib.Net.Http.WebPush;
using Microsoft.Extensions.Options;
using MimeKit;

namespace ShipForMe.Notifications.Services;

public class EmailOptions
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public bool UseTls { get; set; } = true;
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string FromAddress { get; set; } = "no-reply@shipforme.example";
    public string FromName { get; set; } = "Ship For Me";
}

public class AppOptions
{
    /// <summary>Public URL of the web app, used for deep links in emails.</summary>
    public string BaseUrl { get; set; } = "http://localhost:3000";
}

public class SmsOptions
{
    /// <summary>"twilio" or empty (log only).</summary>
    public string Provider { get; set; } = "";
    public string AccountSid { get; set; } = "";
    public string AuthToken { get; set; } = "";
    public string From { get; set; } = "";
}

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string textBody, string? actionUrl, string locale, CancellationToken ct);
}

public interface ISmsSender
{
    Task SendAsync(string toPhone, string body, CancellationToken ct);
}

public interface IPushSender
{
    /// <summary>Sends to every token and returns the ones the push service says are gone (to be forgotten).</summary>
    Task<IReadOnlyCollection<string>> SendAsync(IReadOnlyCollection<string> deviceTokens, string title, string body, string? url, CancellationToken ct);
}

public class WebPushOptions
{
    /// <summary>VAPID keys, generate with <c>npx web-push generate-vapid-keys</c>. Empty = push disabled (log only).</summary>
    public string PublicKey { get; set; } = "";
    public string PrivateKey { get; set; } = "";
    public string Subject { get; set; } = "mailto:support@shipforme.example";
}

public sealed class SmtpEmailSender(IOptions<EmailOptions> options, IOptions<AppOptions> app, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string textBody, string? actionUrl, string locale, CancellationToken ct)
    {
        var o = options.Value;
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(o.FromName, o.FromAddress));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = new BodyBuilder
        {
            TextBody = actionUrl is null ? textBody : $"{textBody}\n\n{actionUrl}",
            HtmlBody = EmailLayout.Render(subject, textBody, actionUrl, locale, app.Value.BaseUrl)
        }.ToMessageBody();

        using var client = new SmtpClient();
        await client.ConnectAsync(o.Host, o.Port, o.UseTls ? SecureSocketOptions.StartTls : SecureSocketOptions.None, ct);
        if (!string.IsNullOrEmpty(o.Username)) await client.AuthenticateAsync(o.Username, o.Password, ct);
        await client.SendAsync(message, ct);
        await client.DisconnectAsync(true, ct);
        logger.LogInformation("Email '{Subject}' sent", subject);
    }
}

/// <summary>Used when SMTP is not configured (development): the email is written to the log.</summary>
public sealed class LogEmailSender(ILogger<LogEmailSender> logger) : IEmailSender
{
    public Task SendAsync(string to, string subject, string textBody, string? actionUrl, string locale, CancellationToken ct)
    {
        logger.LogInformation("[email -> {To}] {Subject}: {Body} {Url}", to, subject, textBody, actionUrl);
        return Task.CompletedTask;
    }
}

public sealed class TwilioSmsSender(HttpClient http, IOptions<SmsOptions> options, ILogger<TwilioSmsSender> logger) : ISmsSender
{
    public async Task SendAsync(string toPhone, string body, CancellationToken ct)
    {
        var o = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://api.twilio.com/2010-04-01/Accounts/{o.AccountSid}/Messages.json")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["To"] = toPhone, ["From"] = o.From, ["Body"] = body })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.ASCII.GetBytes($"{o.AccountSid}:{o.AuthToken}")));

        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogError("SMS provider returned {Status}", (int)response.StatusCode);
            response.EnsureSuccessStatusCode();
        }
    }
}

public sealed class LogSmsSender(ILogger<LogSmsSender> logger) : ISmsSender
{
    public Task SendAsync(string toPhone, string body, CancellationToken ct)
    {
        // Never log full phone numbers outside development.
        logger.LogInformation("[sms -> {Phone}] {Body}", Mask(toPhone), body);
        return Task.CompletedTask;
    }

    private static string Mask(string p) => p.Length <= 4 ? "****" : $"****{p[^4..]}";
}

/// <summary>Used when no VAPID keys are configured (development): the push is written to the log.</summary>
public sealed class LogPushSender(ILogger<LogPushSender> logger) : IPushSender
{
    public Task<IReadOnlyCollection<string>> SendAsync(IReadOnlyCollection<string> deviceTokens, string title, string body, string? url, CancellationToken ct)
    {
        logger.LogInformation("[push x{Count}] {Title}", deviceTokens.Count, title);
        return Task.FromResult<IReadOnlyCollection<string>>([]);
    }
}

/// <summary>
/// Standards-based Web Push (RFC 8030 + VAPID) to browsers: Chrome, Edge, Firefox and Safari 16+. The device token is the
/// JSON subscription produced by <c>PushManager.subscribe()</c>. Mobile platforms would add FCM/APNs senders here.
/// </summary>
public sealed class WebPushSender(PushServiceClient client, ILogger<WebPushSender> logger) : IPushSender
{
    private sealed record Subscription(string Endpoint, Keys Keys);
    private sealed record Keys(string P256dh, string Auth);

    public async Task<IReadOnlyCollection<string>> SendAsync(IReadOnlyCollection<string> deviceTokens, string title, string body, string? url, CancellationToken ct)
    {
        var payload = System.Text.Json.JsonSerializer.Serialize(new { title, body, url });
        var gone = new List<string>();

        foreach (var token in deviceTokens)
        {
            Subscription? sub;
            try { sub = System.Text.Json.JsonSerializer.Deserialize<Subscription>(token, System.Text.Json.JsonSerializerOptions.Web); }
            catch (System.Text.Json.JsonException) { gone.Add(token); continue; } // not a web subscription: drop it
            if (sub is null || string.IsNullOrEmpty(sub.Endpoint) || sub.Keys is null) { gone.Add(token); continue; }

            var subscription = new PushSubscription { Endpoint = sub.Endpoint };
            subscription.SetKey(PushEncryptionKeyName.P256DH, sub.Keys.P256dh);
            subscription.SetKey(PushEncryptionKeyName.Auth, sub.Keys.Auth);

            try
            {
                await client.RequestPushMessageDeliveryAsync(subscription, new PushMessage(payload) { Urgency = PushMessageUrgency.Normal, TimeToLive = 24 * 3600 }, ct);
            }
            catch (PushServiceClientException e) when (e.StatusCode is System.Net.HttpStatusCode.Gone or System.Net.HttpStatusCode.NotFound)
            {
                gone.Add(token); // the user revoked permission or uninstalled the browser
            }
            catch (PushServiceClientException e)
            {
                // One bad endpoint must not stop the others or fail the whole notification (and so retry email/SMS).
                logger.LogWarning("Web push rejected with {Status}", (int)e.StatusCode);
            }
            catch (HttpRequestException e)
            {
                logger.LogWarning(e, "Web push endpoint unreachable");
            }
        }
        return gone;
    }
}

/// <summary>Minimal, accessible, RTL-aware email layout. Every dynamic value is HTML-encoded.</summary>
public static class EmailLayout
{
    public static string Render(string title, string body, string? actionUrl, string locale, string baseUrl)
    {
        var enc = HtmlEncoder.Default;
        var rtl = locale.StartsWith("ar", StringComparison.OrdinalIgnoreCase);
        var dir = rtl ? "rtl" : "ltr";
        var action = rtl ? "فتح" : "Open";
        var button = actionUrl is null ? "" :
            $"<p style=\"margin:28px 0\"><a href=\"{enc.Encode(actionUrl)}\" style=\"background:#0f766e;color:#fff;padding:12px 22px;border-radius:8px;text-decoration:none;font-weight:600\">{action}</a></p>";

        return $"""
        <!doctype html>
        <html lang="{(rtl ? "ar" : "en")}" dir="{dir}">
        <body style="margin:0;background:#f4f6f8;font-family:Segoe UI,Tahoma,Arial,sans-serif;color:#0f172a">
          <table role="presentation" width="100%" cellpadding="0" cellspacing="0"><tr><td align="center" style="padding:32px 12px">
            <table role="presentation" width="560" style="max-width:560px;background:#fff;border-radius:14px;padding:32px">
              <tr><td>
                <p style="margin:0 0 20px;font-size:14px;font-weight:700;color:#0f766e">Ship For Me</p>
                <h1 style="margin:0 0 14px;font-size:20px">{enc.Encode(title)}</h1>
                <p style="margin:0;font-size:15px;line-height:1.6">{enc.Encode(body).Replace("\n", "<br>")}</p>
                {button}
                <p style="margin:28px 0 0;font-size:12px;color:#64748b">{enc.Encode(baseUrl)}</p>
              </td></tr>
            </table>
          </td></tr></table>
        </body>
        </html>
        """;
    }
}
