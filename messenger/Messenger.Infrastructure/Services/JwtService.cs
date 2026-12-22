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
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly IConfiguration _configuration;
    private readonly MessengerDbContext _dbContext;
    private readonly IUserSyncService _userSyncService;

    public JwtService(
        UserManager<IdentityUser> userManager,
        RoleManager<IdentityRole> roleManager,
        IConfiguration configuration,
        MessengerDbContext dbContext,
        IUserSyncService userSyncService)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _configuration = configuration;
        _dbContext = dbContext;
        _userSyncService = userSyncService;
    }

    public async Task<TokenDto?> GenerateTokenAsync(string email, string password)
    {
        var identityUser = await _userManager.FindByEmailAsync(email);

        if (identityUser == null)
            return null;

        var isValid = await _userManager.CheckPasswordAsync(identityUser, password);

        if (!isValid)
            return null;

        return await CreateTokenAsync(identityUser);
    }

    public async Task<TokenDto?> RegisterAndGenerateTokenAsync(
        string name,
        string email,
        string password)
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
                Console.WriteLine($"Identity Error: {error.Description}");

            return null;
        }

        await _userSyncService.SyncUserAsync(
            identityUser.Id,
            email,
            name,
            "Local");

        return await CreateTokenAsync(identityUser);
    }

    public async Task<TokenDto?> GenerateTokenForExternalUserAsync(
    string identityUserId)
    {
        if (string.IsNullOrWhiteSpace(identityUserId))
            throw new ArgumentException(
                "Identity user ID is required.",
                nameof(identityUserId));

        var identityUser = await _userManager.FindByIdAsync(identityUserId);

        if (identityUser == null)
            return null;

        if (string.IsNullOrWhiteSpace(identityUser.Email))
            throw new InvalidOperationException(
                "External user email is missing.");

        return await CreateTokenAsync(identityUser);
    }

    public async Task<TokenDto> CreateTokenAsync(IdentityUser identityUser)
    {
        // Сначала ищем по Identity ID.
        var ourUser = await _dbContext.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.IdentityUserId == identityUser.Id);

        // Для старых записей используем email.
        if (ourUser == null)
        {
            ourUser = await _dbContext.Users
                .Include(u => u.Role)
                .FirstOrDefaultAsync(u => u.Email == identityUser.Email);

            if (ourUser == null)
            {
                throw new InvalidOperationException(
                    $"Пользователь {identityUser.Email} не найден в таблице Users.");
            }

            if (ourUser.IdentityUserId != null &&
                ourUser.IdentityUserId != identityUser.Id)
            {
                throw new InvalidOperationException(
                    "Application user is linked to another Identity account.");
            }

            ourUser.IdentityUserId = identityUser.Id;
            await _dbContext.SaveChangesAsync();
        }

        if (ourUser.Role == null)
        {
            throw new InvalidOperationException(
                $"Роль пользователя {ourUser.Email} не найдена.");
        }

        // Роль прикладного пользователя — источник истины.
        var roleName = ourUser.Role.Name;

        // Создаём роль Identity, если её ещё нет.
        if (!await _roleManager.RoleExistsAsync(roleName))
        {
            var createRoleResult = await _roleManager.CreateAsync(
                new IdentityRole(roleName));

            if (!createRoleResult.Succeeded)
            {
                throw new InvalidOperationException(
                    "Не удалось создать Identity role: " +
                    string.Join("; ", createRoleResult.Errors.Select(e => e.Description)));
            }
        }

        // Удаляем устаревшие роли Identity.
        var currentRoles = await _userManager.GetRolesAsync(identityUser);

        var rolesToRemove = currentRoles
            .Where(role => role != roleName)
            .ToList();

        if (rolesToRemove.Count > 0)
        {
            var removeResult = await _userManager.RemoveFromRolesAsync(
                identityUser,
                rolesToRemove);

            if (!removeResult.Succeeded)
            {
                throw new InvalidOperationException(
                    "Не удалось обновить роли пользователя: " +
                    string.Join("; ", removeResult.Errors.Select(e => e.Description)));
            }
        }

        // Добавляем актуальную роль, если её ещё нет.
        if (!currentRoles.Contains(roleName))
        {
            var addResult = await _userManager.AddToRoleAsync(
                identityUser,
                roleName);

            if (!addResult.Succeeded)
            {
                throw new InvalidOperationException(
                    "Не удалось назначить роль пользователя: " +
                    string.Join("; ", addResult.Errors.Select(e => e.Description)));
            }
        }

        var ourUserId = ourUser.Id.ToString();
        var ourUserName = ourUser.Name;

        var authClaims = new List<Claim>
        {
            new Claim(JwtRegisteredClaimNames.Sub, ourUserId),
            new Claim(ClaimTypes.NameIdentifier, ourUserId),
            new Claim(ClaimTypes.Name, ourUserName),
            new Claim(ClaimTypes.Email, identityUser.Email!),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, roleName)
        };

        var jwtKey = _configuration["Jwt:Key"];

        if (string.IsNullOrWhiteSpace(jwtKey))
            throw new InvalidOperationException("JWT key is not configured.");

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
        var credentials = new SigningCredentials(
            key,
            SecurityAlgorithms.HmacSha256);

        var expireMinutes = int.Parse(
            _configuration["Jwt:ExpireMinutes"] ?? "60");

        var expiration = DateTime.UtcNow.AddMinutes(expireMinutes);

        var token = new JwtSecurityToken(
            issuer: _configuration["Jwt:Issuer"],
            audience: _configuration["Jwt:Audience"],
            claims: authClaims,
            expires: expiration,
            signingCredentials: credentials);

        return new TokenDto
        {
            Token = new JwtSecurityTokenHandler().WriteToken(token),
            Expiration = expiration,
            UserId = ourUserId,
            UserName = ourUserName
        };
    }
}
