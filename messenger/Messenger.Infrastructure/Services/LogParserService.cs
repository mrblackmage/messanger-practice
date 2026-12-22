using System.Security.Cryptography;
using System.Text;
using Messenger.Core.Models;
using Messenger.Core.Services;
using Messenger.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Services;

public class LogParserService : ILogParserService
{
    private readonly MessengerDbContext _dbContext;
    private readonly LogParserSettings _settings;

    public LogParserService(MessengerDbContext dbContext, LogParserSettings settings)
    {
        _dbContext = dbContext;
        _settings = settings;
    }

    public async Task<int> ParseAllLogsAsync()
    {
        if (!Directory.Exists(_settings.LogsDirectory))
            throw new DirectoryNotFoundException($"Папка с логами не найдена: {_settings.LogsDirectory}");

        var files = Directory.GetFiles(_settings.LogsDirectory, _settings.FileMask, SearchOption.TopDirectoryOnly);
        var total = 0;
        foreach (var file in files)
            total += await ParseFileAsync(file);

        return total;
    }

    public async Task<int> ParseFileAsync(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Файл не найден: {filePath}");

        var lines = await File.ReadAllLinesAsync(filePath);
        var candidates = new List<LogEntry>();

        for (var index = 0; index < lines.Length; index++)
        {
            if (!ApacheLogParser.TryParse(lines[index], out var entry) || entry == null)
                continue;

            entry.Id = CreateStableId(filePath, index, lines[index]);
            candidates.Add(entry);
        }

        if (candidates.Count == 0) return 0;

        var candidateIds = candidates.Select(e => e.Id).ToArray();
        var existingIds = await _dbContext.LogEntries.AsNoTracking()
            .Where(e => candidateIds.Contains(e.Id))
            .Select(e => e.Id)
            .ToHashSetAsync();

        var newEntries = candidates.Where(e => !existingIds.Contains(e.Id)).ToList();
        if (newEntries.Count == 0) return 0;

        _dbContext.LogEntries.AddRange(newEntries);
        await _dbContext.SaveChangesAsync();
        return newEntries.Count;
    }

    private static Guid CreateStableId(string filePath, int lineNumber, string line)
    {
        var identity = Path.GetFullPath(filePath).ToUpperInvariant() + "\n" +
                       lineNumber.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n" + line;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(identity));
        return new Guid(hash.AsSpan(0, 16));
    }

    public async Task<List<LogEntry>> GetLogsAsync(DateTime? from = null, DateTime? to = null, string? ipAddress = null)
    {
        var query = _dbContext.LogEntries.AsNoTracking().AsQueryable();
        if (from.HasValue) query = query.Where(e => e.Timestamp >= from.Value);
        if (to.HasValue) query = query.Where(e => e.Timestamp <= to.Value);
        if (!string.IsNullOrWhiteSpace(ipAddress)) query = query.Where(e => e.IpAddress.Contains(ipAddress));
        return await query.OrderByDescending(e => e.Timestamp).Take(1000).ToListAsync();
    }

    public async Task<List<LogGroupByIpDto>> GroupByIpAsync(DateTime? from = null, DateTime? to = null)
    {
        var query = _dbContext.LogEntries.AsNoTracking().AsQueryable();
        if (from.HasValue) query = query.Where(e => e.Timestamp >= from.Value);
        if (to.HasValue) query = query.Where(e => e.Timestamp <= to.Value);
        return await query.GroupBy(e => e.IpAddress)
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

    public async Task<List<LogGroupByDateDto>> GroupByDateAsync(DateTime? from = null, DateTime? to = null)
    {
        var query = _dbContext.LogEntries.AsNoTracking().AsQueryable();
        if (from.HasValue) query = query.Where(e => e.Timestamp >= from.Value);
        if (to.HasValue) query = query.Where(e => e.Timestamp <= to.Value);
        return await query.GroupBy(e => e.Timestamp.Date)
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
