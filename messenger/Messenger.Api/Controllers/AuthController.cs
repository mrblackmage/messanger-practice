using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Messenger.Core.Models.Dto;
using Messenger.Core.Services;

namespace Messenger.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IJwtService _jwtService;
    private readonly IMemoryCache _cache;
    private static readonly object ExternalCodeLock = new();

    public AuthController(IJwtService jwtService, IMemoryCache cache)
    {
        _jwtService = jwtService;
        _cache = cache;
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginDto dto)
    {
        var token = await _jwtService.GenerateTokenAsync(dto.Email, dto.Password);
        return token == null ? Unauthorized(new { message = "Неверный email или пароль." }) : Ok(token);
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Name) || string.IsNullOrWhiteSpace(dto.Email) ||
            string.IsNullOrWhiteSpace(dto.Password))
            return BadRequest(new { message = "Имя, email и пароль обязательны." });

        var token = await _jwtService.RegisterAndGenerateTokenAsync(dto.Name.Trim(), dto.Email.Trim(), dto.Password);
        return token == null
            ? BadRequest(new { message = "Регистрация не удалась. Проверьте пароль и email." })
            : Ok(token);
    }

    [HttpPost("external/exchange")]
    public async Task<IActionResult> ExchangeExternalCode([FromBody] ExternalCodeDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Code))
            return BadRequest(new { message = "Код авторизации отсутствует." });

        var key = "external-login:" + dto.Code;
        string? identityUserId;
        lock (ExternalCodeLock)
        {
            if (!_cache.TryGetValue<string>(key, out identityUserId) || string.IsNullOrWhiteSpace(identityUserId))
                return Unauthorized(new { message = "Код авторизации истёк или уже использован." });
            _cache.Remove(key);
        }
        var token = await _jwtService.GenerateTokenForExternalUserAsync(identityUserId);
        return token == null ? Unauthorized(new { message = "Не удалось создать токен." }) : Ok(token);
    }
}
