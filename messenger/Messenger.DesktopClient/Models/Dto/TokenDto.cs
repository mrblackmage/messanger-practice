namespace Messenger.DesktopClient.Models.Dto;

public class TokenDto
{
    public string Token { get; set; } = "";
    public DateTime Expiration { get; set; }
    public string UserId { get; set; } = "";
    public string UserName { get; set; } = "";
}