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

    public async Task<Guid> SyncUserAsync(string identityUserId, string email, string name, string provider)
    {
        // Ищем существующего пользователя по email
        var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Email == email);

        if (user == null)
        {
            // Создаём нового пользователя
            // Сначала получаем роль User (или создаём, если нет)
            var role = await _dbContext.Roles.FirstOrDefaultAsync(r => r.Name == "User");
            if (role == null)
            {
                role = new Role { Id = Guid.NewGuid(), Name = "User" };
                _dbContext.Roles.Add(role);
                await _dbContext.SaveChangesAsync();
            }

            user = new User
            {
                Id = Guid.NewGuid(),
                Name = name,
                Email = email,
                Provider = provider,
                RoleId = role.Id
            };
            _dbContext.Users.Add(user);
            await _dbContext.SaveChangesAsync();
        }
        else
        {
            // Обновляем имя и провайдер, если изменились
            user.Name = name;
            user.Provider = provider;
            await _dbContext.SaveChangesAsync();
        }

        return user.Id;
    }
}