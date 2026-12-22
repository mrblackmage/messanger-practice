using Messenger.Core.Models;
using Messenger.Core.Services;
using Messenger.Infrastructure.Data;
using Messenger.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Messenger.Tests;

public class LogParserIdempotencyTests
{
    [Fact]
    public async Task ParsingSameFileTwice_DoesNotInsertDuplicateEntries()
    {
        var directory = Path.Combine(Path.GetTempPath(), "messenger-logs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, "access.log");
        const string line = "127.0.0.1 - frank [10/Oct/2000:13:55:36 -0700] \"GET /home HTTP/1.1\" 200 512 \"-\" \"Mozilla/5.0\"";
        await File.WriteAllTextAsync(file, line);

        var options = new DbContextOptionsBuilder<MessengerDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;

        try
        {
            await using var db = new MessengerDbContext(options);
            var service = new LogParserService(db, new LogParserSettings
            {
                LogsDirectory = directory,
                FileMask = "*.log"
            });

            var firstImport = await service.ParseFileAsync(file);
            var secondImport = await service.ParseFileAsync(file);
            var storedCount = await db.LogEntries.CountAsync();

            Assert.Equal(1, firstImport);
            Assert.Equal(0, secondImport);
            Assert.Equal(1, storedCount);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
