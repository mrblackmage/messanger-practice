using Messenger.Core.Models.Dto;

namespace Messenger.Core.Services;

public interface IJwtService
{
    Task<TokenDto?> GenerateTokenAsync(string email, string password);

    Task<TokenDto?> RegisterAndGenerateTokenAsync(
        string name,
        string email,
        string password);

    Task<TokenDto?> GenerateTokenForExternalUserAsync(
        string identityUserId);
}