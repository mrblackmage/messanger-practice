using Messenger.Core.Models;

namespace Messenger.Core.Services;

public interface ILogParserService
{
    /// Парсит все файлы логов по маске из настроек
    Task<int> ParseAllLogsAsync();

    /// Парсит один конкретный файл
    Task<int> ParseFileAsync(string filePath);

    /// Получает логи с фильтрацией
    Task<List<LogEntry>> GetLogsAsync(
        DateTime? from = null,
        DateTime? to = null,
        string? ipAddress = null);

    /// Группировка по IP
    Task<List<LogGroupByIpDto>> GroupByIpAsync(
        DateTime? from = null,
        DateTime? to = null);

    /// Группировка по дате
    Task<List<LogGroupByDateDto>> GroupByDateAsync(
        DateTime? from = null,
        DateTime? to = null);
}

public class LogGroupByIpDto
{
    public string IpAddress { get; set; } = "";
    public int RequestCount { get; set; }
    public long TotalBytes { get; set; }
    public double AvgStatusCode { get; set; }
}

public class LogGroupByDateDto
{
    public DateTime Date { get; set; }
    public int RequestCount { get; set; }
    public long TotalBytes { get; set; }
}