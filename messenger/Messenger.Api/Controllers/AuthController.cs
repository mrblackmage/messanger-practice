using Microsoft.AspNetCore.Mvc;
using Messenger.Core.Models.Dto;
using Messenger.Core.Services;

namespace Messenger.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IJwtService _jwtService;

    public AuthController(IJwtService jwtService)
    {
        _jwtService = jwtService;
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginDto dto)
    {
        var token = await _jwtService.GenerateTokenAsync(dto.Email, dto.Password);
        if (token == null)
            return Unauthorized(new { message = "Invalid email or password" });

        return Ok(token);
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterDto dto)
    {
        var token = await _jwtService.RegisterAndGenerateTokenAsync(dto.Name, dto.Email, dto.Password);
        if (token == null)
            return BadRequest(new { message = "Registration failed" });

        return Ok(token);
    }
}