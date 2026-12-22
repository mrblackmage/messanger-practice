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

    public ChatHub(MessengerDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public override async Task OnConnectedAsync()
    {
        var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        var userName = Context.User?.FindFirstValue(ClaimTypes.Name);
        
        Console.WriteLine($"[SignalR] Подключился: {userName} (UserId: {userId})");

        Console.WriteLine(
            $"[SignalR DEBUG] UserIdentifier: {Context.UserIdentifier}");

        Console.WriteLine(
            $"[SignalR DEBUG] NameIdentifier: " +
            $"{Context.User?.FindFirstValue(ClaimTypes.NameIdentifier)}");

        Console.WriteLine(
            $"[SignalR DEBUG] Sub: " +
            $"{Context.User?.FindFirstValue("sub")}");

        if (userId != null && userName != null)
        {
            await Clients.Others.SendAsync("UserConnected", new { userId, userName });
        }
        
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        var userName = Context.User?.FindFirstValue(ClaimTypes.Name);
        
        Console.WriteLine($"[SignalR] Отключился: {userName}");
        
        if (userId != null)
        {
            await Clients.Others.SendAsync("UserDisconnected", userId);
        }
        
        await base.OnDisconnectedAsync(exception);
    }

    public async Task SendMessage(string receiverId, string content)
    {
        var senderId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        var senderName = Context.User?.FindFirstValue(ClaimTypes.Name);

        Console.WriteLine($"[SignalR] SendMessage: from={senderId}, to={receiverId}, content={content}");

        if (string.IsNullOrEmpty(senderId))
            throw new HubException("Пользователь не авторизован");

        var senderExists = await _dbContext.Users.AnyAsync(u => u.Id.ToString() == senderId);
        if (!senderExists)
            throw new HubException($"Отправитель не найден в БД: {senderId}");

        var receiverExists = await _dbContext.Users.AnyAsync(u => u.Id.ToString() == receiverId);
        if (!receiverExists)
            throw new HubException($"Получатель не найден в БД: {receiverId}");

        var message = new Message
        {
            Id = Guid.NewGuid(),
            SenderId = Guid.Parse(senderId),
            ReceiverId = Guid.Parse(receiverId),
            Content = content,
            Timestamp = DateTime.UtcNow
        };

        _dbContext.Messages.Add(message);
        await _dbContext.SaveChangesAsync();

        Console.WriteLine(
            $"[SignalR DEBUG] Sending to: {receiverId}");

        Console.WriteLine(
            $"[SignalR DEBUG] Sender: {senderId}");

        await Clients.User(receiverId).SendAsync("ReceiveMessage", new
        {
            id = message.Id.ToString(),
            senderId,
            receiverId,
            senderName,
            content,
            timestamp = message.Timestamp
        });

        await Clients.Caller.SendAsync("MessageSent", new
        {
            messageId = message.Id,
            content,
            timestamp = message.Timestamp
        });
    }
}