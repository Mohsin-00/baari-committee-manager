using System.Globalization;
using System.Net;
using Baari.Domain;
using Baari.Infrastructure.Data;

namespace Baari.Infrastructure.Email;

/// <summary>
/// Writes the emails, in the receiver's language. Only things worth an email are here;
/// everything else stays an in-app notification.
/// </summary>
public sealed class EmailComposer(string appUrl)
{
    private sealed record Copy(string Subject, string Body, string Action);

    public OutboxEmail? ForNotification(User user, Notification notification)
    {
        if (user.Email is null) return null;
        var d = new Values(notification.Data);
        var copy = user.Language == "ur" ? Urdu(notification.Kind, d) : English(notification.Kind, d);
        if (copy is null) return null;
        var committee = $"{appUrl}/committees/{notification.CommitteeId}";
        var link = notification.Kind switch
        {
            "draw.open" => $"{committee}/draw/{d["drawId"]}",
            "payout.given" => $"{committee}?round={d["round"]}",
            _ => $"{committee}?round={d["round"]}&open=mine", // their own payment
        };
        return Build(user, copy, link, notification.CreatedAt, footer: user.Language == "ur"
            ? "آپ کا ای میل پتہ ”باری“ ایپ کی سیٹنگز میں درج ہے، اس لیے یہ ای میل آئی ہے۔ اسے وہاں سے ہٹا دیں تو ای میلز بند ہو جائیں گی۔"
            : "You get this because your email address is in your Baari settings. Remove it there to stop these emails.");
    }

    public OutboxEmail ForPasswordReset(User user, string token, DateTimeOffset now)
    {
        var copy = user.Language == "ur"
            ? new Copy("نیا پاس ورڈ بنائیں", "نیچے دیے گئے لنک سے نیا پاس ورڈ بنائیں۔ یہ ایک گھنٹے تک کام کرے گا۔ اگر آپ نے یہ نہیں مانگا تو اس ای میل کو نظر انداز کر دیں۔", "نیا پاس ورڈ بنائیں")
            : new Copy("Choose a new password", "Use the link below to choose a new password. It works for one hour. If you didn't ask for this, you can ignore this email.", "Choose a new password");
        return Build(user, copy, $"{appUrl}/reset-password#{token}", now);
    }

    private static Copy? English(string kind, Values d) => kind switch
    {
        "payment.soon" => new($"{d["committee"]}: Rs {d.Money("amount")} due on {d.Date("dueDate")}",
            $"Your payment of Rs {d.Money("amount")} for round {d["round"]} of {d["committee"]} is due on {d.Date("dueDate")}.", "Add your payment"),
        "payment.today" => new($"{d["committee"]}: Rs {d.Money("amount")} due today",
            $"Your payment of Rs {d.Money("amount")} for round {d["round"]} of {d["committee"]} is due today.", "Add your payment"),
        "payment.late" => new($"{d["committee"]}: your payment is late",
            $"Your payment of Rs {d.Money("amount")} for round {d["round"]} of {d["committee"]} was due on {d.Date("dueDate")}. If you've already paid, add the proof so the organizer can mark it.", "Add your payment"),
        "payment.sent_back" => new($"{d["committee"]}: your proof was sent back",
            $"The organizer couldn't accept your proof for round {d["round"]} of {d["committee"]}. They wrote: “{d["reason"]}”", "Send a new proof"),
        "draw.open" => new($"{d["committee"]}: the draw is open",
            $"The draw for {d["committee"]} is open. Come and shake the bowl, then watch the names come out live.", "Join the draw"),
        "payout.given" => new($"{d["committee"]}: did you get Rs {d.Money("amount")}?",
            $"The organizer recorded that you received Rs {d.Money("amount")} for round {d["round"]} of {d["committee"]}. Please confirm that it arrived.", "Confirm"),
        _ => null,
    };

    private static Copy? Urdu(string kind, Values d) => kind switch
    {
        "payment.soon" => new($"{d["committee"]}: {d.Money("amount")} روپے {d.UrduDate("dueDate")} تک دینے ہیں",
            $"{d["committee"]} کی باری {d["round"]} کے لیے آپ کی قسط {d.Money("amount")} روپے ہے۔ آخری تاریخ {d.UrduDate("dueDate")} ہے۔", "ادائیگی درج کریں"),
        "payment.today" => new($"{d["committee"]}: آج {d.Money("amount")} روپے دینے ہیں",
            $"{d["committee"]} کی باری {d["round"]} کے لیے آپ کی قسط {d.Money("amount")} روپے ہے اور آج آخری تاریخ ہے۔", "ادائیگی درج کریں"),
        "payment.late" => new($"{d["committee"]}: آپ کی قسط لیٹ ہو گئی ہے",
            $"{d["committee"]} کی باری {d["round"]} کے لیے آپ کی قسط {d.Money("amount")} روپے تھی اور آخری تاریخ {d.UrduDate("dueDate")} تھی۔ اگر آپ دے چکے ہیں تو رسید لگا دیں تاکہ منتظم اسے درج کر سکے۔", "ادائیگی درج کریں"),
        "payment.sent_back" => new($"{d["committee"]}: آپ کی رسید واپس آ گئی ہے",
            $"منتظم نے {d["committee"]} کی باری {d["round"]} کے لیے آپ کی رسید قبول نہیں کی۔ وجہ: “{d["reason"]}”", "نئی رسید بھیجیں"),
        "draw.open" => new($"{d["committee"]}: قرعہ اندازی کھل گئی ہے",
            $"{d["committee"]} کی قرعہ اندازی کھل گئی ہے۔ آئیں، پیالہ ہلائیں اور نام لائیو نکلتے دیکھیں۔", "قرعہ اندازی میں شامل ہوں"),
        "payout.given" => new($"{d["committee"]}: کیا آپ کو {d.Money("amount")} روپے مل گئے؟",
            $"منتظم نے درج کیا ہے کہ آپ کو {d["committee"]} کی باری {d["round"]} کے {d.Money("amount")} روپے مل گئے ہیں۔ براہِ کرم تصدیق کریں۔", "تصدیق کریں"),
        _ => null,
    };

    private static OutboxEmail Build(User user, Copy copy, string link, DateTimeOffset now, string? footer = null)
    {
        var (dir, lang) = user.Language == "ur" ? ("rtl", "ur") : ("ltr", "en");
        var greeting = user.Language == "ur" ? $"السلام علیکم {user.Name}،" : $"Assalam-o-alaikum {user.Name},";
        // Names and reasons are typed by people, so everything is encoded before it goes into the HTML.
        string E(string text) => WebUtility.HtmlEncode(text);
        return new OutboxEmail
        {
            To = user.Email!,
            Subject = copy.Subject.ReplaceLineEndings(" "),
            Text = $"{greeting}\n\n{copy.Body}\n\n{copy.Action}: {link}\n\n{footer ?? (user.Language == "ur" ? "باری" : "Baari")}",
            Html = $"""
                <!doctype html>
                <html lang="{lang}" dir="{dir}"><body style="margin:0;padding:24px;background:#eef2f9;font-family:Segoe UI,Helvetica,Arial,sans-serif;color:#16213d;overflow-wrap:break-word">
                <div style="max-width:480px;margin:0 auto;background:#ffffff;border:1px solid #ccd7ea;border-radius:12px;padding:28px;line-height:1.7">
                <p style="margin:0 0 12px">{E(greeting)}</p>
                <p style="margin:0 0 24px">{E(copy.Body)}</p>
                <p style="margin:0"><a href="{E(link)}" style="display:inline-block;background:#1f3fae;color:#ffffff;text-decoration:none;font-weight:600;padding:12px 20px;border-radius:8px">{E(copy.Action)}</a></p>
                </div>
                <p style="max-width:480px;margin:16px auto 0;padding:0 28px;font-size:13px;line-height:1.6;color:#56627e">{E(footer ?? "")}</p>
                </body></html>
                """,
            CreatedAt = now,
            NextAttemptAt = now,
        };
    }

    private sealed class Values(Dictionary<string, string> data)
    {
        public string this[string key] => data.GetValueOrDefault(key, "");

        public string Money(string key) =>
            long.TryParse(this[key], out var amount) ? amount.ToString("N0", CultureInfo.InvariantCulture) : this[key];

        public string Date(string key) => Day(key) is { } day ? day.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : this[key];

        public string UrduDate(string key) => Day(key) is { } day ? $"{day.Day} {UrduMonths[day.Month - 1]} {day.Year}" : this[key];

        private DateOnly? Day(string key) => DateOnly.TryParse(this[key], CultureInfo.InvariantCulture, out var day) ? day : null;

        private static readonly string[] UrduMonths =
            ["جنوری", "فروری", "مارچ", "اپریل", "مئی", "جون", "جولائی", "اگست", "ستمبر", "اکتوبر", "نومبر", "دسمبر"];
    }
}
