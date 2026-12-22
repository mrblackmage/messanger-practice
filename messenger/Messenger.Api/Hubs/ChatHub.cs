using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Messenger.Core.Models;
using Messenger.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace Messenger.Api.Hubs;

[Authorize]
public class ChatHub : Hub
{
    private readonly MessengerDbContext _dbContext;

    public ChatHub(MessengerDbContext dbContext) => _dbContext = dbContext;

    public override async Task OnConnectedAsync()
    {
        var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        var userName = Context.User?.FindFirstValue(ClaimTypes.Name);
        if (userId != null && userName != null)
            await Clients.Others.SendAsync("UserConnected", new { userId, userName });

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId != null)
            await Clients.Others.SendAsync("UserDisconnected", userId);

        await base.OnDisconnectedAsync(exception);
    }

    public async Task SendMessage(string receiverId, string content)
    {
        var senderId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        var senderName = Context.User?.FindFirstValue(ClaimTypes.Name);

        if (!Guid.TryParse(senderId, out var senderGuid))
            throw new HubException("Пользователь не авторизован.");
        if (!Guid.TryParse(receiverId, out var receiverGuid))
            throw new HubException("Некорректный получатель.");
        if (senderGuid == receiverGuid)
            throw new HubException("Нельзя отправить сообщение самому себе.");
        if (string.IsNullOrWhiteSpace(content))
            throw new HubException("Сообщение не может быть пустым.");
        if (content.Length > 4000)
            throw new HubException("Сообщение превышает лимит в 4000 символов.");

        var senderExists = await _dbContext.Users.AnyAsync(u => u.Id == senderGuid);
        var receiverExists = await _dbContext.Users.AnyAsync(u => u.Id == receiverGuid);
        if (!senderExists || !receiverExists)
            throw new HubException("Отправитель или получатель не найден.");

        var message = new Message
        {
            Id = Guid.NewGuid(),
            SenderId = senderGuid,
            ReceiverId = receiverGuid,
            Content = content.Trim(),
            Timestamp = DateTime.UtcNow
        };

        _dbContext.Messages.Add(message);
        await _dbContext.SaveChangesAsync();

        await Clients.User(receiverGuid.ToString()).SendAsync("ReceiveMessage", new
        {
            id = message.Id.ToString(),
            senderId = senderGuid.ToString(),
            receiverId = receiverGuid.ToString(),
            senderName,
            content = message.Content,
            timestamp = message.Timestamp
        });

        await Clients.Caller.SendAsync("MessageSent", new
        {
            messageId = message.Id,
            content = message.Content,
            timestamp = message.Timestamp
        });
    }
}
