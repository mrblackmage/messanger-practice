using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Messenger.Core.Models;
using Messenger.Core.Models.Dto;
using Messenger.Core.Services;
using Messenger.Infrastructure.Data;

namespace Messenger.Infrastructure.Services;

public class JwtService : IJwtService
{
    private readonly UserManager<IdentityUser> _userManager;
    private readonly IConfiguration _configuration;
    private readonly MessengerDbContext _dbContext;
    private readonly IUserSyncService _userSyncService;

    public JwtService(
        UserManager<IdentityUser> userManager,
        IConfiguration configuration,
        MessengerDbContext dbContext,
        IUserSyncService userSyncService)
    {
        _userManager = userManager;
        _configuration = configuration;
        _dbContext = dbContext;
        _userSyncService = userSyncService;
    }

    public async Task<TokenDto?> GenerateTokenAsync(string email, string password)
    {
        var identityUser = await _userManager.FindByEmailAsync(email);
        if (identityUser == null) return null;

        var isValid = await _userManager.CheckPasswordAsync(identityUser, password);
        if (!isValid) return null;

        return await CreateTokenAsync(identityUser);
    }

    public async Task<TokenDto?> RegisterAndGenerateTokenAsync(string name, string email, string password)
    {
        var identityUser = new IdentityUser
        {
            UserName = email,
            Email = email
        };

        var result = await _userManager.CreateAsync(identityUser, password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                Console.WriteLine($"Identity Error: {error.Description}");
            }
            return null;
        }
        var userId = await _userSyncService.SyncUserAsync(identityUser.Id, email, name, "Local");

        return await CreateTokenAsync(identityUser);
    }

    private async Task<TokenDto> CreateTokenAsync(IdentityUser identityUser)
    {
        var ourUser = await _dbContext.Users.FirstOrDefaultAsync(u => u.Email == identityUser.Email);
        if (ourUser == null)
        {
            throw new InvalidOperationException(
                $"Пользователь с email {identityUser.Email} не найден в таблице Users. " +
                "Возможно, UserSyncService не сработал при регистрации.");
        }

        var ourUserId = ourUser.Id.ToString();
        var ourUserName = ourUser.Name;

        // 1. Получаем роли пользователя из ASP.NET Identity
        var userRoles = await _userManager.GetRolesAsync(identityUser);

        // 2. Создаём список claims (вместо массива, чтобы добавить роли)
        var authClaims = new List<Claim>
        {
            new Claim(JwtRegisteredClaimNames.Sub, ourUserId),
            new Claim(ClaimTypes.NameIdentifier, ourUserId),
            new Claim(ClaimTypes.Name, ourUserName),
            new Claim(ClaimTypes.Email, identityUser.Email!),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };

        // 3. Добавляем каждую роль в JWT-токен (нужно для [Authorize(Roles = "Admin")])
        foreach (var role in userRoles)
        {
            authClaims.Add(new Claim(ClaimTypes.Role, role));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_configuration["Jwt:Key"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var expireMinutes = int.Parse(_configuration["Jwt:ExpireMinutes"] ?? "60");
        var expiration = DateTime.UtcNow.AddMinutes(expireMinutes);

        var token = new JwtSecurityToken(
            issuer: _configuration["Jwt:Issuer"],
            audience: _configuration["Jwt:Audience"],
            claims: authClaims,
            expires: expiration,
            signingCredentials: creds
        );

        return new TokenDto
        {
            Token = new JwtSecurityTokenHandler().WriteToken(token),
            Expiration = expiration,
            UserId = ourUserId,
            UserName = ourUserName
        };
    }
}