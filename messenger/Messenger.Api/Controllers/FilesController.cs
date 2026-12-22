using System.Security.Claims;
using Messenger.Core.Models;
using Messenger.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class FilesController : ControllerBase
{
    private const long DefaultMaxFileSize = 10 * 1024 * 1024;
    private const long RequestOverhead = 2 * 1024 * 1024;
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".log", ".csv", ".json", ".xml", ".pdf", ".png", ".jpg", ".jpeg", ".docx"
    };

    private readonly MessengerDbContext _db;
    private readonly IWebHostEnvironment _environment;
    private readonly IConfiguration _configuration;

    public FilesController(
        MessengerDbContext db,
        IWebHostEnvironment environment,
        IConfiguration configuration)
    {
        _db = db;
        _environment = environment;
        _configuration = configuration;
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (userId == null) return Unauthorized();

        var files = await _db.UploadedFiles.AsNoTracking()
            .Where(file => file.UserId == userId.Value)
            .OrderByDescending(file => file.UploadDate)
            .Select(file => new
            {
                file.Id,
                file.FileName,
                file.Size,
                file.UploadDate
            })
            .ToListAsync(cancellationToken);

        return Ok(files);
    }

    [HttpPost("upload")]
    [RequestSizeLimit(DefaultMaxFileSize + RequestOverhead)]
    [RequestFormLimits(MultipartBodyLengthLimit = DefaultMaxFileSize + RequestOverhead)]
    public async Task<IActionResult> Upload(
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (userId == null) return Unauthorized();

        if (file == null || file.Length == 0)
            return BadRequest(new { message = "Выберите непустой файл." });

        var maxSize = _configuration.GetValue<long?>("Files:MaxFileSizeBytes")
                      ?? DefaultMaxFileSize;

        if (file.Length > maxSize)
            return StatusCode(StatusCodes.Status413PayloadTooLarge,
                new { message = $"Размер файла превышает лимит {maxSize} байт." });

        var originalName = Path.GetFileName(file.FileName);
        var extension = Path.GetExtension(originalName);

        if (!AllowedExtensions.Contains(extension))
            return BadRequest(new { message = "Тип файла не поддерживается." });

        var directory = Path.Combine(
            _environment.ContentRootPath,
            "App_Data",
            "uploads",
            userId.Value.ToString("N"));

        Directory.CreateDirectory(directory);

        var id = Guid.NewGuid();
        var storedName = id.ToString("N") + extension.ToLowerInvariant();
        var fullPath = Path.GetFullPath(Path.Combine(directory, storedName));

        await using (var stream = System.IO.File.Create(fullPath))
            await file.CopyToAsync(stream, cancellationToken);

        var entity = new UploadedFile
        {
            Id = id,
            UserId = userId.Value,
            FileName = originalName,
            FilePath = Path.Combine(
                "App_Data",
                "uploads",
                userId.Value.ToString("N"),
                storedName),
            Size = file.Length,
            UploadDate = DateTime.UtcNow
        };

        _db.UploadedFiles.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(nameof(GetContent), new { id }, new
        {
            entity.Id,
            entity.FileName,
            entity.Size,
            entity.UploadDate
        });
    }

    [HttpGet("{id:guid}/content")]
    public async Task<IActionResult> GetContent(
        Guid id,
        CancellationToken cancellationToken)
    {
        var entity = await FindOwnedFileAsync(id, cancellationToken);
        if (entity == null) return NotFound();

        var extension = Path.GetExtension(entity.FileName);
        var textExtensions = new[] { ".txt", ".log", ".csv", ".json", ".xml" };

        if (!textExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
            return BadRequest(new { message = "Предпросмотр доступен только для текстовых файлов." });

        var path = GetSafePath(entity.FilePath);
        if (!System.IO.File.Exists(path)) return NotFound();

        if (entity.Size > 1024 * 1024)
            return StatusCode(StatusCodes.Status413PayloadTooLarge,
                new { message = "Предпросмотр ограничен файлами до 1 МБ. Используйте скачивание." });

        var content = await System.IO.File.ReadAllTextAsync(path, cancellationToken);
        return Ok(new { entity.Id, entity.FileName, content });
    }

    [HttpGet("{id:guid}/download")]
    public async Task<IActionResult> Download(
        Guid id,
        CancellationToken cancellationToken)
    {
        var entity = await FindOwnedFileAsync(id, cancellationToken);
        if (entity == null) return NotFound();

        var path = GetSafePath(entity.FilePath);
        if (!System.IO.File.Exists(path)) return NotFound();

        return PhysicalFile(path, "application/octet-stream", entity.FileName);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(
        Guid id,
        CancellationToken cancellationToken)
    {
        var entity = await FindOwnedFileAsync(id, cancellationToken);
        if (entity == null) return NotFound();

        var path = GetSafePath(entity.FilePath);
        if (System.IO.File.Exists(path))
            System.IO.File.Delete(path);

        _db.UploadedFiles.Remove(entity);
        await _db.SaveChangesAsync(cancellationToken);

        return NoContent();
    }

    private Guid? GetUserId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier) ??
                    User.FindFirstValue("sub");

        return Guid.TryParse(value, out var id) ? id : null;
    }

    private Task<UploadedFile?> FindOwnedFileAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (userId == null)
            return Task.FromResult<UploadedFile?>(null);

        return _db.UploadedFiles.FirstOrDefaultAsync(
            file => file.Id == id && file.UserId == userId.Value,
            cancellationToken);
    }

    private string GetSafePath(string relativePath)
    {
        var root = Path.GetFullPath(_environment.ContentRootPath);
        var fullPath = Path.GetFullPath(Path.Combine(root, relativePath));

        if (!fullPath.StartsWith(
                root + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Invalid stored file path.");

        return fullPath;
    }
}