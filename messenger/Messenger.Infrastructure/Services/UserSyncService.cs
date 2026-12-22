using Messenger.Core.Models;
using Messenger.Core.Services;
using Messenger.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Infrastructure.Services;

public class UserSyncService : IUserSyncService
{
    private readonly MessengerDbContext _dbContext;

    public UserSyncService(MessengerDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Guid> SyncUserAsync(
        string identityUserId,
        string email,
        string name,
        string provider)
    {
        if (string.IsNullOrWhiteSpace(identityUserId))
            throw new ArgumentException("Identity user ID is required.", nameof(identityUserId));

        if (string.IsNullOrWhiteSpace(email))
            throw new ArgumentException("Email is required.", nameof(email));

        // Сначала ищем по постоянному Identity ID.
        var user = await _dbContext.Users
            .FirstOrDefaultAsync(u => u.IdentityUserId == identityUserId);

        // Если связь ещё не установлена, ищем старую запись по email.
        if (user == null)
        {
            user = await _dbContext.Users
                .FirstOrDefaultAsync(u => u.Email == email);

            if (user != null)
            {
                if (user.IdentityUserId != null &&
                    user.IdentityUserId != identityUserId)
                {
                    throw new InvalidOperationException(
                        "This application user is already linked to another Identity account.");
                }

                user.IdentityUserId = identityUserId;
            }
        }

        // Если пользователя ещё нет, создаём его.
        if (user == null)
        {
            var role = await _dbContext.Roles
                .FirstOrDefaultAsync(r => r.Name == "User");

            if (role == null)
            {
                role = new Role
                {
                    Id = Guid.NewGuid(),
                    Name = "User"
                };

                _dbContext.Roles.Add(role);
                await _dbContext.SaveChangesAsync();
            }

            user = new User
            {
                Id = Guid.NewGuid(),
                IdentityUserId = identityUserId,
                Name = name,
                Email = email,
                Provider = provider,
                RoleId = role.Id
            };

            _dbContext.Users.Add(user);
        }

        user.Name = name;
        user.Provider = provider;

        await _dbContext.SaveChangesAsync();

        return user.Id;
    }
}
