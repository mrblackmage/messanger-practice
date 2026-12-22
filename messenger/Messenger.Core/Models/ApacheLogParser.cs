
using System.Globalization;
using System.Text.RegularExpressions;

namespace Messenger.Core.Models;

public static class ApacheLogParser
{
    private static readonly Regex Pattern = new(
        @"^(\S+) (\S+) (\S+) \[([^\]]+)\] ""([^""]*)"" (\d{3}) (\S+) ""([^""]*)"" ""([^""]*)""$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static bool TryParse(string? line, out LogEntry? entry)
    {
        entry = null;

        if (string.IsNullOrWhiteSpace(line))
            return false;

        var match = Pattern.Match(line);

        if (!match.Success)
            return false;

        var dateValue = match.Groups[4].Value;

        // Convert +0300 to +03:00 for .NET parsing.
        var offsetStart = dateValue.Length - 5;

        if (offsetStart >= 0 &&
            (dateValue[offsetStart] == '+' || dateValue[offsetStart] == '-') &&
            dateValue.AsSpan(offsetStart + 1, 4).ToString().All(char.IsDigit))
        {
            dateValue = dateValue.Insert(dateValue.Length - 2, ":");
        }

        if (!DateTimeOffset.TryParseExact(
                dateValue,
                "dd/MMM/yyyy:HH:mm:ss zzz",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var timestamp))
        {
            return false;
        }

        var request = match.Groups[5].Value.Split(
            ' ',
            3,
            StringSplitOptions.RemoveEmptyEntries);

        if (request.Length < 2 ||
            !int.TryParse(match.Groups[6].Value, out var statusCode))
        {
            return false;
        }

        var size = long.TryParse(
            match.Groups[7].Value,
            out var parsedSize)
            ? parsedSize
            : 0;

        entry = new LogEntry
        {
            Id = Guid.NewGuid(),
            IpAddress = match.Groups[1].Value,
            Timestamp = timestamp.UtcDateTime,
            Method = request[0],
            Url = request[1],
            StatusCode = statusCode,
            Size = size,
            Referer = match.Groups[8].Value == "-"
                ? null
                : match.Groups[8].Value,
            UserAgent = match.Groups[9].Value == "-"
                ? null
                : match.Groups[9].Value
        };

        return true;
    }
}
