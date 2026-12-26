using System.Globalization;
using System.Text.RegularExpressions;

namespace Baari.Domain;

public static partial class PhoneNumber
{
    [GeneratedRegex(@"^\+[1-9]\d{7,14}$")]
    private static partial Regex International();

    /// <summary>
    /// Turns the ways people write a number ("0300-1234567", "92 300 1234567", "0092...") into one
    /// form, "+923001234567", so the same person can't end up with two accounts.
    /// Numbers from other countries are accepted when they start with + or 00.
    /// </summary>
    public static bool TryNormalize(string? input, out string normalized)
    {
        normalized = "";
        if (string.IsNullOrWhiteSpace(input)) return false;

        // A number copied from WhatsApp has marks around it that nobody can see.
        var text = string.Concat(input.Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format)).Trim();
        // An Urdu keyboard writes ۰۳۰۰, which is the same number.
        var digits = string.Concat(text.Where(char.IsDigit).Select(digit => CharUnicodeInfo.GetDecimalDigitValue(digit)));
        var candidate = text.StartsWith('+') ? "+" + digits
            : digits.StartsWith("00") ? "+" + digits[2..]
            : digits.StartsWith("03") && digits.Length == 11 ? "+92" + digits[1..]
            : digits.StartsWith("3") && digits.Length == 10 ? "+92" + digits
            : digits.StartsWith("923") && digits.Length == 12 ? "+" + digits
            : "";

        // Pakistani mobile numbers have a known shape, so typos in them can be caught.
        if (candidate.StartsWith("+92") && (candidate.Length != 13 || candidate[3] != '3')) return false;
        if (!International().IsMatch(candidate)) return false;

        normalized = candidate;
        return true;
    }

    public static string Normalize(string? input) =>
        TryNormalize(input, out var normalized) ? normalized : throw Errors.PhoneInvalid();
}
