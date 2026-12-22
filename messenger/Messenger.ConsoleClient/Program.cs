using System.Globalization;
using Messenger.Core.Models;

if (args.Length == 0 || args[0] is "--help" or "-h")
{
    PrintUsage();
    return;
}

var filePath = args[0];
if (!File.Exists(filePath))
{
    Console.Error.WriteLine($"Файл не найден: {filePath}");
    Environment.ExitCode = 2;
    return;
}

DateTime? from = null;
DateTime? to = null;
string? ip = null;
string? group = null;

for (var i = 1; i < args.Length; i++)
{
    if (i + 1 >= args.Length)
    {
        Console.Error.WriteLine($"Для параметра {args[i]} требуется значение.");
        Environment.ExitCode = 2;
        return;
    }

    var value = args[++i];
    switch (args[i - 1])
    {
        case "--from":
            if (!DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsedFrom))
            { Console.Error.WriteLine("Неверная дата --from."); Environment.ExitCode = 2; return; }
            from = parsedFrom.ToUniversalTime();
            break;
        case "--to":
            if (!DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsedTo))
            { Console.Error.WriteLine("Неверная дата --to."); Environment.ExitCode = 2; return; }
            to = parsedTo.ToUniversalTime();
            break;
        case "--ip": ip = value; break;
        case "--group": group = value.ToLowerInvariant(); break;
        default:
            Console.Error.WriteLine($"Неизвестный параметр: {args[i - 1]}");
            Environment.ExitCode = 2;
            return;
    }
}

if (from.HasValue && to.HasValue && from > to)
{
    Console.Error.WriteLine("--from не может быть позже --to.");
    Environment.ExitCode = 2;
    return;
}

var entries = new List<LogEntry>();
var malformed = 0;
foreach (var line in await File.ReadAllLinesAsync(filePath))
{
    if (string.IsNullOrWhiteSpace(line)) continue;
    if (!ApacheLogParser.TryParse(line, out var entry) || entry == null) { malformed++; continue; }
    if (from.HasValue && entry.Timestamp < from.Value) continue;
    if (to.HasValue && entry.Timestamp > to.Value) continue;
    if (!string.IsNullOrWhiteSpace(ip) && !entry.IpAddress.Contains(ip, StringComparison.OrdinalIgnoreCase)) continue;
    entries.Add(entry);
}

Console.WriteLine($"Файл: {Path.GetFullPath(filePath)}");
Console.WriteLine($"Найдено записей: {entries.Count}; некорректных строк: {malformed}");

switch (group)
{
    case "ip":
        foreach (var item in entries.GroupBy(e => e.IpAddress).OrderByDescending(g => g.Count()))
            Console.WriteLine($"{item.Key,-20} {item.Count(),8} запросов {item.Sum(e => e.Size),12} байт");
        break;
    case "date":
        foreach (var item in entries.GroupBy(e => e.Timestamp.Date).OrderBy(g => g.Key))
            Console.WriteLine($"{item.Key:yyyy-MM-dd} {item.Count(),8} запросов {item.Sum(e => e.Size),12} байт");
        break;
    case null:
    case "":
        foreach (var entry in entries.OrderBy(e => e.Timestamp))
            Console.WriteLine($"{entry.Timestamp:O} {entry.IpAddress,-16} {entry.Method,-7} {entry.Url,-36} {entry.StatusCode} {entry.Size}");
        break;
    default:
        Console.Error.WriteLine("--group принимает только ip или date.");
        Environment.ExitCode = 2;
        break;
}

static void PrintUsage()
{
    Console.WriteLine("Messenger.ConsoleClient <log-file> [--from ISO_DATE] [--to ISO_DATE] [--ip IP] [--group ip|date]");
    Console.WriteLine("Пример: Messenger.ConsoleClient access.log --from 2026-01-01 --ip 192.168.1 --group ip");
}
