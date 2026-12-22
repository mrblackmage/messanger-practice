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

    public LogParserController(ILogParserService parserService) => _parserService = parserService;

    [HttpPost("parse")]
    public async Task<IActionResult> ParseLogs()
    {
        try
        {
            var count = await _parserService.ParseAllLogsAsync();
            return Ok(new { message = "Парсинг завершён", entriesParsed = count });
        }
        catch (DirectoryNotFoundException ex)
        {
            return Problem(title: "Папка с логами не найдена", detail: ex.Message,
                statusCode: StatusCodes.Status400BadRequest);
        }
        catch (IOException ex)
        {
            return Problem(title: "Не удалось прочитать файл логов", detail: ex.Message,
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    [HttpGet]
    public async Task<IActionResult> GetLogs(
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? ip = null)
    {
        if (!ValidRange(from, to))
            return BadRequest(new { message = "Параметр from должен быть не позже to." });

        return Ok(await _parserService.GetLogsAsync(AsUtc(from), AsUtc(to), ip));
    }

    [HttpGet("group-by-ip")]
    public async Task<IActionResult> GroupByIp(
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null)
    {
        if (!ValidRange(from, to))
            return BadRequest(new { message = "Параметр from должен быть не позже to." });

        return Ok(await _parserService.GroupByIpAsync(AsUtc(from), AsUtc(to)));
    }

    [HttpGet("group-by-date")]
    public async Task<IActionResult> GroupByDate(
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null)
    {
        if (!ValidRange(from, to))
            return BadRequest(new { message = "Параметр from должен быть не позже to." });

        return Ok(await _parserService.GroupByDateAsync(AsUtc(from), AsUtc(to)));
    }

    private static DateTime? AsUtc(DateTime? value) =>
        value.HasValue
            ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc)
            : null;

    private static bool ValidRange(DateTime? from, DateTime? to) =>
        !from.HasValue || !to.HasValue || from.Value <= to.Value;
}