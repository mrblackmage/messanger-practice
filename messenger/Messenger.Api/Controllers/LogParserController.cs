using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Messenger.Core.Services;

namespace Messenger.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class LogParserController : ControllerBase
{
    private readonly ILogParserService _parserService;

    public LogParserController(ILogParserService parserService)
    {
        _parserService = parserService;
    }

    /// Запустить парсинг вручную
    [HttpPost("parse")]
    public async Task<IActionResult> ParseLogs()
    {
        try
        {
            var count = await _parserService.ParseAllLogsAsync();
            return Ok(new { message = "Парсинг завершён", entriesParsed = count });
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// Получить логи с фильтрацией
    [HttpGet]
    public async Task<IActionResult> GetLogs(
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? ip = null)
    {
        var logs = await _parserService.GetLogsAsync(from, to, ip);
        return Ok(logs);
    }

    /// Группировка по IP
    [HttpGet("group-by-ip")]
    public async Task<IActionResult> GroupByIp(
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null)
    {
        var result = await _parserService.GroupByIpAsync(from, to);
        return Ok(result);
    }

    /// Группировка по дате
    [HttpGet("group-by-date")]
    public async Task<IActionResult> GroupByDate(
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null)
    {
        var result = await _parserService.GroupByDateAsync(from, to);
        return Ok(result);
    }
}