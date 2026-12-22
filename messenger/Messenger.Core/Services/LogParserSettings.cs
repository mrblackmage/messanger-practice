namespace Messenger.Core.Services;

public class LogParserSettings
{
    /// Путь к папке с логами
    public string LogsDirectory { get; set; } = "";

    /// Маска файлов (например, "*.log" или "access*.log")
    public string FileMask { get; set; } = "*.log";

    /// Cron-выражение для автоматического запуска
    public string CronSchedule { get; set; } = "0 * * * *"; // каждый час
}