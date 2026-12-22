namespace Messenger.Core.Models;

public class LogEntry
{
    public Guid Id { get; set; }
    public string IpAddress { get; set; } = "";
    public DateTime Timestamp { get; set; }
    public string Method { get; set; } = "";
    public string Url { get; set; } = "";
    public int StatusCode { get; set; }
    public long Size { get; set; }
    public string? UserAgent { get; set; }
    public string? Referer { get; set; }
}