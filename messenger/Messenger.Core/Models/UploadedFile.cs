namespace Messenger.Core.Models;

public class UploadedFile
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public long Size { get; set; }
    public DateTime UploadDate { get; set; } = DateTime.UtcNow;
}