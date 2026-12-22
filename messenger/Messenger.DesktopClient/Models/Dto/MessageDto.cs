namespace Messenger.DesktopClient.Models.Dto;

public class MessageDto
{
    public string Id { get; set; } = "";
    public string SenderId { get; set; } = "";
    public string ReceiverId { get; set; } = "";
    public string SenderName { get; set; } = "";
    public string Content { get; set; } = "";
    public DateTime Timestamp { get; set; }
}