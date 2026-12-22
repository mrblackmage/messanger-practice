using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Messenger.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace Messenger.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class UsersController : ControllerBase
{
    private readonly MessengerDbContext _dbContext;

    public UsersController(MessengerDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpGet]
    public async Task<IActionResult> GetUsers()
    {
        // Теперь работает, потому что NameClaimType = "sub" в Program.cs
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        var users = await _dbContext.Users
            .Where(u => u.Id.ToString() != currentUserId)
            .Select(u => new { u.Id, u.Name, u.Email })
            .ToListAsync();

        return Ok(users);
    }
}