using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Messenger.Infrastructure.Data;
using System.Security.Claims;

namespace Messenger.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class MessagesController : ControllerBase
{
    private readonly MessengerDbContext _dbContext;

    public MessagesController(MessengerDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpGet("{userId}")]
    public async Task<IActionResult> GetMessages(string userId)
    {
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!Guid.TryParse(currentUserId, out var currentUserGuid))
            return Unauthorized();

        if (!Guid.TryParse(userId, out var otherUserGuid))
            return BadRequest("Некорректный ID пользователя");

        var messages = await _dbContext.Messages
            .AsNoTracking()
            .Where(m =>
                (m.SenderId == currentUserGuid && m.ReceiverId == otherUserGuid) ||
                (m.SenderId == otherUserGuid && m.ReceiverId == currentUserGuid))
            .OrderBy(m => m.Timestamp)
            .Select(m => new
            {
                id = m.Id.ToString(),
                senderId = m.SenderId.ToString(),
                receiverId = m.ReceiverId.ToString(),
                senderName = m.Sender.Name,
                content = m.Content,
                timestamp = m.Timestamp
            })
            .ToListAsync();

        return Ok(messages);
    }
}