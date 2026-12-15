using System.Globalization;
using System.Text.RegularExpressions;

namespace aspire.ApiService.Infrastructure;

/// <summary>
/// Reads a Swedish personnummer written with a two- or four-digit year, with or without "-" or "+", and returns it as
/// the twelve digits YYYYMMDDNNNN.
/// </summary>
public static partial class PersonnummerParser
{
    public static Result<string?> Normalize(string? input) => Normalize(input, DateOnly.FromDateTime(DateTime.Today));

    /// <param name="today">Decides the century of a two-digit year.</param>
    public static Result<string?> Normalize(string? input, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return new Success<string?>(null);
        }

        var match = Pattern().Match(input.Trim());
        if (!match.Success)
        {
            return Invalid();
        }

        var year = FullYear(match.Groups["year"].Value, match.Groups["separator"].Value == "+", today.Year);
        var digits = $"{year:D4}{match.Groups["monthDay"].Value}{match.Groups["serial"].Value}";
        return IsDate(digits[..8]) && HasValidCheckDigit(digits[2..])
            ? new Success<string?>(digits)
            : Invalid();
    }

    private static Result<string?> Invalid() => new Invalid("Personnummer is invalid.");

    /// <summary>A two-digit year is the latest one not after this year; "+" marks someone who is 100 or older.</summary>
    private static int FullYear(string year, bool hundredOrOlder, int thisYear)
    {
        var value = int.Parse(year, CultureInfo.InvariantCulture);
        if (year.Length == 4)
        {
            return value;
        }

        var full = (thisYear / 100 * 100) + value;
        if (full > thisYear)
        {
            full -= 100;
        }

        return hundredOrOlder ? full - 100 : full;
    }

    private static bool IsDate(string yyyyMMdd) =>
        DateOnly.TryParseExact(yyyyMMdd, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    /// <summary>The Luhn check over the ten digits YYMMDDNNNN: every other digit from the first is doubled.</summary>
    private static bool HasValidCheckDigit(string tenDigits)
    {
        var sum = 0;
        for (var i = 0; i < tenDigits.Length; i++)
        {
            var product = (tenDigits[i] - '0') * (i % 2 == 0 ? 2 : 1);
            sum += (product / 10) + (product % 10);
        }

        return sum % 10 == 0;
    }

    // [0-9], not \d, which also matches other scripts' digits that int.Parse rejects.
    [GeneratedRegex("^(?<year>[0-9]{2}|[0-9]{4})(?<monthDay>[0-9]{4})(?<separator>[-+]?)(?<serial>[0-9]{4})$")]
    private static partial Regex Pattern();
}
