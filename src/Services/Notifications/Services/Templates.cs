using System.Text.RegularExpressions;

namespace ShipForMe.Notifications.Services;

public enum Category
{
    /// <summary>Account security. Delivered regardless of preferences.</summary>
    Security,
    /// <summary>Money and order milestones. Email honours the user's preference.</summary>
    Transactional,
    /// <summary>Lower-signal activity: in-app and push only unless the user opted in to email.</summary>
    Activity
}

public sealed record Template(Category Category, bool InApp, bool Email, bool Push, string TitleEn, string BodyEn, string TitleAr, string BodyAr);

public sealed record RenderedMessage(string Title, string Body);

/// <summary>
/// Localised message catalogue. All user-controlled values are substituted as plain text; HTML encoding happens
/// where the message is rendered into an email, never here.
/// </summary>
public static partial class TemplateCatalog
{
    private static Template Sec(string te, string be, string ta, string ba) => new(Category.Security, false, true, false, te, be, ta, ba);
    private static Template Tx(string te, string be, string ta, string ba, bool push = true) => new(Category.Transactional, true, true, push, te, be, ta, ba);
    private static Template Act(string te, string be, string ta, string ba) => new(Category.Activity, true, false, true, te, be, ta, ba);

    private static readonly Dictionary<string, Template> Templates = new(StringComparer.OrdinalIgnoreCase)
    {
        // ---- account & security
        ["auth.verify_email"] = Sec("Confirm your email", "Hi {name}, confirm your email address to finish setting up your account: {link}",
            "أكّد بريدك الإلكتروني", "مرحباً {name}، أكّد عنوان بريدك الإلكتروني لإكمال إعداد حسابك: {link}"),
        ["auth.reset_password"] = Sec("Reset your password", "Hi {name}, use this link to choose a new password. It expires soon: {link}",
            "إعادة تعيين كلمة المرور", "مرحباً {name}، استخدم هذا الرابط لاختيار كلمة مرور جديدة. تنتهي صلاحيته قريباً: {link}"),
        ["auth.password_changed"] = Sec("Your password was changed", "Hi {name}, your password was just changed. If this wasn't you, reset it now and contact support.",
            "تم تغيير كلمة المرور", "مرحباً {name}، تم تغيير كلمة مرورك للتو. إذا لم تكن أنت، أعد تعيينها فوراً وتواصل مع الدعم."),
        ["auth.phone_otp"] = Sec("Your verification code", "Ship For Me code: {code}. Never share it with anyone.",
            "رمز التحقق", "رمز شحن لي: {code}. لا تشاركه مع أي شخص."),
        ["account.welcome"] = new(Category.Transactional, true, true, false, "Welcome to Ship For Me", "Hi {name}, welcome! Verify your identity to start travelling with spare luggage space or requesting items from abroad.",
            "أهلاً بك في شحن لي", "مرحباً {name}، أهلاً بك! وثّق هويتك لتبدأ بالسفر بمساحة حقيبتك الفارغة أو لطلب منتجات من الخارج."),
        ["account.blocked"] = Sec("Your account has been restricted", "Hi {name}, your account was restricted: {reason}. Contact support if you think this is a mistake.",
            "تم تقييد حسابك", "مرحباً {name}، تم تقييد حسابك: {reason}. تواصل مع الدعم إذا كنت تعتقد أن ذلك خطأ."),

        // ---- identity verification
        ["kyc.submitted"] = Tx("Verification received", "We received your documents and will review them shortly.", "تم استلام وثائقك", "استلمنا وثائقك وسنراجعها قريباً.", push: false),
        ["kyc.approved"] = Tx("You're verified", "Your identity is verified. You can now create trips, send offers and withdraw earnings.", "تم توثيق حسابك", "تم توثيق هويتك. يمكنك الآن إنشاء رحلات وإرسال عروض وسحب أرباحك."),
        ["kyc.rejected"] = Tx("Verification needs attention", "We couldn't verify your documents: {reason}. Please submit them again.", "التوثيق يحتاج إلى مراجعة", "تعذّر توثيق وثائقك: {reason}. يرجى إعادة إرسالها."),
        ["kyc.required"] = Tx("Please verify your identity again", "For your security we need you to re-verify your identity before your next transaction. {reason}", "يرجى إعادة توثيق هويتك", "حفاظاً على أمانك نحتاج إلى إعادة توثيق هويتك قبل معاملتك القادمة. {reason}"),

        // ---- offers
        ["offer.received"] = Act("New offer", "You received an offer of {reward} {currency}.", "عرض جديد", "وصلك عرض بقيمة {reward} {currency}."),
        ["offer.countered"] = Act("Counter-offer", "The other side proposed {reward} {currency}.", "عرض مضاد", "الطرف الآخر اقترح {reward} {currency}."),
        ["offer.accepted"] = Act("Offer accepted", "Your offer was accepted. An order is being created.", "تم قبول العرض", "تم قبول عرضك. جارٍ إنشاء الطلب."),
        ["offer.rejected"] = Act("Offer declined", "Your offer was declined.", "تم رفض العرض", "تم رفض عرضك."),
        ["offer.withdrawn"] = Act("Offer withdrawn", "The other side withdrew their offer.", "تم سحب العرض", "قام الطرف الآخر بسحب عرضه."),
        ["offer.expired"] = Act("Offer expired", "An offer expired without a response.", "انتهت صلاحية العرض", "انتهت صلاحية عرض دون رد."),
        ["offer.trip_closed"] = Act("Trip no longer available", "The trip for your pending offer is no longer available.", "الرحلة لم تعد متاحة", "الرحلة الخاصة بعرضك المعلق لم تعد متاحة."),
        ["offer.request_closed"] = Act("Request no longer available", "The request for your pending offer is no longer available.", "الطلب لم يعد متاحاً", "الطلب الخاص بعرضك المعلق لم يعد متاحاً."),

        // ---- orders
        ["order.created"] = Tx("New order", "An order for {amount} {currency} was created. The requester has 24 hours to pay.", "طلب جديد", "تم إنشاء طلب بقيمة {amount} {currency}. أمام الطالب 24 ساعة للدفع."),
        ["order.funded"] = Tx("Payment secured", "The payment is held safely in escrow. You can go ahead with the order.", "تم تأمين الدفعة", "الدفعة محفوظة بأمان في الضمان. يمكنك المتابعة في تنفيذ الطلب."),
        ["order.item_purchased"] = Tx("Item secured", "The traveler has the item. It will travel with them soon.", "تم تجهيز المنتج", "المسافر حصل على المنتج وسيسافر به قريباً."),
        ["order.in_transit"] = Tx("On its way", "Your item is on its way. Keep your handover code ready.", "المنتج في الطريق", "منتجك في الطريق. جهّز رمز التسليم."),
        ["order.delivered"] = Tx("Item delivered", "The traveler marked the order delivered. Confirm receipt within 72 hours or it will be confirmed automatically.", "تم تسليم المنتج", "أكّد المسافر تسليم الطلب. أكّد الاستلام خلال 72 ساعة وإلا سيتم التأكيد تلقائياً."),
        ["order.completed"] = Tx("Order completed", "The order is complete. Please leave a review.", "اكتمل الطلب", "اكتمل الطلب. يرجى ترك تقييم."),
        ["order.cancelled"] = Tx("Order cancelled", "The order was cancelled ({reason}). Any payment will be refunded.", "تم إلغاء الطلب", "تم إلغاء الطلب ({reason}). سيتم رد أي مبلغ مدفوع."),
        ["order.disputed"] = Tx("Dispute opened", "A dispute was opened on this order. Funds stay in escrow while we review.", "تم فتح نزاع", "تم فتح نزاع على هذا الطلب. تبقى الأموال في الضمان أثناء المراجعة."),
        ["order.refunded"] = Tx("Order refunded", "The order was refunded following the dispute decision.", "تم رد المبلغ", "تم رد مبلغ الطلب بعد قرار النزاع."),
        ["order.on_hold"] = Tx("Order under review", "This order is temporarily on hold while our team reviews it for your safety.", "الطلب قيد المراجعة", "الطلب معلّق مؤقتاً بينما يراجعه فريقنا لأجل سلامتك."),
        ["order.hold_released"] = Tx("Review finished", "The review is finished and your order continues.", "انتهت المراجعة", "انتهت المراجعة ويتابع طلبك مساره."),
        ["order.payment_failed"] = Tx("Payment failed", "Your payment didn't go through ({reason}). Please try again before the deadline.", "فشلت عملية الدفع", "لم تتم عملية الدفع ({reason}). يرجى المحاولة مجدداً قبل انتهاء المهلة."),

        // ---- payments & payouts
        ["payment.received"] = Tx("Payment received", "We received your payment of {amount} {currency}. It is held in escrow until you confirm delivery.", "تم استلام الدفعة", "استلمنا دفعتك البالغة {amount} {currency}. تُحفظ في الضمان حتى تؤكد الاستلام."),
        ["payment.released"] = Tx("Earnings added", "{amount} {currency} was added to your wallet.", "تمت إضافة أرباحك", "تمت إضافة {amount} {currency} إلى محفظتك."),
        ["payment.refunded"] = Tx("Refund issued", "We refunded {amount} {currency} to your original payment method.", "تم رد المبلغ", "تم رد {amount} {currency} إلى وسيلة الدفع الأصلية."),
        ["payout.reviewrequired"] = Tx("Payout under review", "Your payout of {amount} {currency} needs a quick manual review.", "السحب قيد المراجعة", "طلب سحب {amount} {currency} يحتاج إلى مراجعة يدوية سريعة.", push: false),
        ["payout.requested"] = Tx("Payout requested", "Your payout of {amount} {currency} was requested.", "تم طلب السحب", "تم تقديم طلب سحب {amount} {currency}.", push: false),
        ["payout.approved"] = Tx("Payout approved", "Your payout of {amount} {currency} was approved and is being sent.", "تمت الموافقة على السحب", "تمت الموافقة على سحب {amount} {currency} وجارٍ إرساله."),
        ["payout.paid"] = Tx("Payout sent", "Your payout of {amount} {currency} was sent.", "تم إرسال المبلغ", "تم إرسال مبلغ السحب {amount} {currency}."),
        ["payout.rejected"] = Tx("Payout rejected", "Your payout of {amount} {currency} was rejected: {note}. The amount is back in your wallet.", "تم رفض طلب السحب", "تم رفض سحب {amount} {currency}: {note}. عاد المبلغ إلى محفظتك."),
        ["payout.cancelled"] = Tx("Payout cancelled", "Your payout request was cancelled and the amount is back in your wallet.", "تم إلغاء السحب", "تم إلغاء طلب السحب وعاد المبلغ إلى محفظتك.", push: false),

        // ---- disputes, reviews, chat
        ["dispute.opened"] = Tx("Dispute opened", "A dispute was opened on your order. Please respond with your side and any evidence.", "تم فتح نزاع", "تم فتح نزاع على طلبك. يرجى الرد بتوضيح موقفك وأي أدلة."),
        ["dispute.message"] = Act("New dispute message", "There is a new message in your dispute.", "رسالة جديدة في النزاع", "هناك رسالة جديدة في نزاعك."),
        ["dispute.resolved"] = Tx("Dispute resolved", "Our team decided your dispute: {resolution}.", "تم حل النزاع", "قرر فريقنا في نزاعك: {resolution}."),
        ["review.received"] = Act("New review", "You received a new review.", "تقييم جديد", "وصلك تقييم جديد."),
        ["chat.message"] = Act("New message", "{sender}: {preview}", "رسالة جديدة", "{sender}: {preview}"),
        ["chat.flagged"] = Act("Message removed", "Your message was blocked because it shares contact details. Please keep all communication and payments on Ship For Me.", "تم حجب الرسالة", "تم حجب رسالتك لأنها تتضمن بيانات اتصال. يرجى إبقاء كل التواصل والمدفوعات داخل شحن لي.")
    };

    public static bool TryGet(string type, out Template template) => Templates.TryGetValue(type, out template!);

    public static IReadOnlyCollection<string> Types => Templates.Keys;

    public static RenderedMessage Render(Template t, string locale, IReadOnlyDictionary<string, string>? data)
    {
        var ar = locale.StartsWith("ar", StringComparison.OrdinalIgnoreCase);
        return new RenderedMessage(Fill(ar ? t.TitleAr : t.TitleEn, data), Fill(ar ? t.BodyAr : t.BodyEn, data));
    }

    private static string Fill(string template, IReadOnlyDictionary<string, string>? data) =>
        Placeholder().Replace(template, m =>
            data is not null && data.TryGetValue(m.Groups[1].Value, out var v) ? Clean(v) : "").Trim();

    // Values are plain text; strip control characters so nothing odd reaches logs, SMS or headers.
    private static string Clean(string v) => ControlChars().Replace(v, " ");

    [GeneratedRegex(@"\{(\w+)\}")] private static partial Regex Placeholder();
    [GeneratedRegex(@"[\p{Cc}]")] private static partial Regex ControlChars();

    /// <summary>Deep link inside the web app for a notification.</summary>
    public static string? UrlFor(string type, IReadOnlyDictionary<string, string>? data)
    {
        string? Get(string k) => data is not null && data.TryGetValue(k, out var v) ? v : null;

        if (type.StartsWith("order.") && Get("orderId") is { } o) return $"/orders/{o}";
        if (type.StartsWith("payment.") && Get("orderId") is { } po) return $"/orders/{po}";
        if (type.StartsWith("offer.") && Get("offerId") is { } of) return $"/offers/{of}";
        if (type.StartsWith("payout.")) return "/wallet";
        if (type.StartsWith("kyc.")) return "/settings/verification";
        if (type.StartsWith("dispute.") && Get("disputeId") is { } d) return $"/disputes/{d}";
        if (type.StartsWith("chat.") && Get("conversationId") is { } c) return $"/messages/{c}";
        if (type == "review.received" && Get("orderId") is { } r) return $"/orders/{r}";
        return null;
    }
}
