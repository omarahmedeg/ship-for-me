using System.Text;
using System.Text.RegularExpressions;

namespace ShipForMe.BuildingBlocks.Common;

public enum LeakKind { None, Email, Phone, Link, OffPlatform, PaymentDetails }

public record LeakResult(LeakKind Kind, string? Match)
{
    public bool IsLeak => Kind != LeakKind.None;
    public static readonly LeakResult Clean = new(LeakKind.None, null);
}

/// <summary>
/// Finds attempts to move a deal off the platform (contact details, messaging apps, outside payments).
/// Keeping communication and money on the platform is what lets us protect both sides and charge our fee,
/// so chat messages and review comments are screened with the same rules.
/// </summary>
public static partial class ContactInfoDetector
{
    private static readonly string[] OffPlatformWords =
    [
        "whatsapp", "whats app", "watsapp", "telegram", "signal app", "viber", "wechat", "snapchat", "instagram", "facebook", "messenger",
        "واتساب", "واتس اب", "واتس", "تليجرام", "تلغرام", "فايبر", "سناب", "انستا", "انستقرام", "ماسنجر", "فيسبوك"
    ];

    private static readonly string[] PaymentWords =
    [
        "western union", "moneygram", "paypal", "venmo", "cash app", "cashapp", "zelle", "wise.com", "revolut", "bank transfer", "iban",
        "ويسترن", "باي بال", "تحويل بنكي", "حساب بنكي", "فودافون كاش", "انستاباي", "إنستاباي"
    ];

    public static LeakResult Inspect(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return LeakResult.Clean;

        var normalized = NormalizeDigits(text);

        var email = EmailPattern().Match(normalized);
        if (email.Success) return new LeakResult(LeakKind.Email, email.Value);

        var link = LinkPattern().Match(normalized);
        if (link.Success) return new LeakResult(LeakKind.Link, link.Value);

        // Phone numbers: 8+ digits once spaces, dashes and dots are ignored (also catches "0 1 0 1 2 3 ...").
        var digits = DigitRuns().Matches(normalized).Select(m => Regex.Replace(m.Value, @"\D", "")).FirstOrDefault(d => d.Length >= 8);
        if (digits is not null) return new LeakResult(LeakKind.Phone, digits);

        var lowered = normalized.ToLowerInvariant();
        foreach (var w in OffPlatformWords)
            if (lowered.Contains(w)) return new LeakResult(LeakKind.OffPlatform, w);
        foreach (var w in PaymentWords)
            if (lowered.Contains(w)) return new LeakResult(LeakKind.PaymentDetails, w);

        return LeakResult.Clean;
    }

    /// <summary>Converts Arabic-Indic and Persian digits to ASCII so "٠١٠١٢٣٤٥٦٧٨" cannot slip past.</summary>
    internal static string NormalizeDigits(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            sb.Append(c switch
            {
                >= '\u0660' and <= '\u0669' => (char)('0' + (c - '\u0660')),
                >= '\u06F0' and <= '\u06F9' => (char)('0' + (c - '\u06F0')),
                _ => c
            });
        }
        return sb.ToString();
    }

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+\s*(?:@|\(at\)|\[at\])\s*[A-Za-z0-9\-]+(?:\s*(?:\.|\(dot\)|\[dot\])\s*[A-Za-z]{2,})+", RegexOptions.IgnoreCase)]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"(?:https?://|www\.)\S+|\b[a-z0-9\-]+\.(?:com|net|org|io|me|app|co|info|link)\b/?\S*", RegexOptions.IgnoreCase)]
    private static partial Regex LinkPattern();

    [GeneratedRegex(@"\+?\d(?:[\s\-.()]*\d){7,}")]
    private static partial Regex DigitRuns();
}
