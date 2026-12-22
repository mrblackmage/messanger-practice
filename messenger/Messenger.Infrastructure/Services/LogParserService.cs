using System.Globalization;
using System.Text.RegularExpressions;
using Messenger.Core.Models;
using Messenger.Core.Services;
using Messenger.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Services;

public class LogParserService : ILogParserService
{
    private readonly MessengerDbContext _dbContext;
    private readonly LogParserSettings _settings;

    private static readonly Regex LogRegex = new(
        @"^(\S+) (\S+) (\S+) \[([^\]]+)\] ""([^""]*)"" (\d{3}) (\S+) ""([^""]*)"" ""([^""]*)""$",
        RegexOptions.Compiled);

    public LogParserService(MessengerDbContext dbContext, LogParserSettings settings)
    {
        _dbContext = dbContext;
        _settings = settings;
    }

    public async Task<int> ParseAllLogsAsync()
    {
        if (!Directory.Exists(_settings.LogsDirectory))
        {
            throw new DirectoryNotFoundException(
                $"Папка с логами не найдена: {_settings.LogsDirectory}");
        }

        var files = Directory.GetFiles(
            _settings.LogsDirectory,
            _settings.FileMask,
            SearchOption.TopDirectoryOnly);

        Console.WriteLine($"[LogParser] Найдено файлов: {files.Length}");

        int totalParsed = 0;
        foreach (var file in files)
        {
            totalParsed += await ParseFileAsync(file);
        }

        Console.WriteLine($"[LogParser] Всего обработано строк: {totalParsed}");
        return totalParsed;
    }

    public async Task<int> ParseFileAsync(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Файл не найден: {filePath}");

        Console.WriteLine($"[LogParser] Парсинг файла: {filePath}");

        var lines = await File.ReadAllLinesAsync(filePath);
        int parsed = 0;
        int errors = 0;

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            try
            {
                var entry = ParseLine(line);
                if (entry != null)
                {
                    _dbContext.LogEntries.Add(entry);
                    parsed++;
                }
            }
            catch (Exception ex)
            {
                errors++;
                Console.WriteLine($"[LogParser] Ошибка парсинга строки: {ex.Message}");
            }
        }

        await _dbContext.SaveChangesAsync();

        Console.WriteLine($"[LogParser] Файл {Path.GetFileName(filePath)}: " +
                          $"успешно={parsed}, ошибок={errors}");

        return parsed;
    }

    private LogEntry? ParseLine(string line)
    {
        var match = LogRegex.Match(line);
        if (!match.Success)
            return null;

        var dateStr = match.Groups[4].Value;
        if (!DateTimeOffset.TryParseExact(
                dateStr,
                "dd/MMM/yyyy:HH:mm:ss zzz",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var timestamp))
        {
            Console.WriteLine($"[LogParser] Не удалось распарсить дату: {dateStr}");
            return null;
        }

        var requestParts = match.Groups[5].Value.Split(' ', 3);
        var method = requestParts.Length >= 1 ? requestParts[0] : "";
        var url = requestParts.Length >= 2 ? requestParts[1] : "";

        var sizeStr = match.Groups[7].Value;
        long size = long.TryParse(sizeStr, out var s) ? s : 0;

        return new LogEntry
        {
            Id = Guid.NewGuid(),
            IpAddress = match.Groups[1].Value,
            Timestamp = timestamp.UtcDateTime,
            Method = method,
            Url = url,
            StatusCode = int.Parse(match.Groups[6].Value),
            Size = size,
            Referer = match.Groups[8].Value,
            UserAgent = match.Groups[9].Value
        };
    }

    public async Task<List<LogEntry>> GetLogsAsync(
        DateTime? from = null,
        DateTime? to = null,
        string? ipAddress = null)
    {
        var query = _dbContext.LogEntries.AsQueryable();

        if (from.HasValue)
            query = query.Where(e => e.Timestamp >= from.Value);

        if (to.HasValue)
            query = query.Where(e => e.Timestamp <= to.Value);

        if (!string.IsNullOrEmpty(ipAddress))
            query = query.Where(e => e.IpAddress.Contains(ipAddress));

        return await query
            .OrderByDescending(e => e.Timestamp)
            .Take(1000)
            .ToListAsync();
    }

    public async Task<List<LogGroupByIpDto>> GroupByIpAsync(
        DateTime? from = null,
        DateTime? to = null)
    {
        var query = _dbContext.LogEntries.AsQueryable();

        if (from.HasValue)
            query = query.Where(e => e.Timestamp >= from.Value);

        if (to.HasValue)
            query = query.Where(e => e.Timestamp <= to.Value);

        return await query
            .GroupBy(e => e.IpAddress)
            .Select(g => new LogGroupByIpDto
            {
                IpAddress = g.Key,
                RequestCount = g.Count(),
                TotalBytes = g.Sum(e => e.Size),
                AvgStatusCode = g.Average(e => e.StatusCode)
            })
            .OrderByDescending(x => x.RequestCount)
            .ToListAsync();
    }

    public async Task<List<LogGroupByDateDto>> GroupByDateAsync(
        DateTime? from = null,
        DateTime? to = null)
    {
        var query = _dbContext.LogEntries.AsQueryable();

        if (from.HasValue)
            query = query.Where(e => e.Timestamp >= from.Value);

        if (to.HasValue)
            query = query.Where(e => e.Timestamp <= to.Value);

        return await query
            .GroupBy(e => e.Timestamp.Date)
            .Select(g => new LogGroupByDateDto
            {
                Date = g.Key,
                RequestCount = g.Count(),
                TotalBytes = g.Sum(e => e.Size)
            })
            .OrderBy(x => x.Date)
            .ToListAsync();
    }
}