using ChatbotAppDotNet.Application.Exceptions;
using ChatbotAppDotNet.Infrastructure.Services;
using ChatbotAppDotNet.Infrastructure.Persistence;
using ChatbotAppDotNet.Application.Models;
using ChatbotAppDotNet.Application.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ChatbotAppDotNet.Tests;

internal sealed class SqliteTestDatabase : IDbContextFactory<ChatDbContext>, IDisposable
{
    private readonly DbContextOptions<ChatDbContext> options;
    private readonly bool ownsFile;
    public string Filename { get; }
    public ConversationLocks Locks { get; } = new();

    public SqliteTestDatabase(string? filename = null)
    {
        ownsFile = filename is null;
        Filename = filename ?? Path.Combine(Path.GetTempPath(), $"chatbot-tests-{Guid.NewGuid():N}.db");
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Filename, Pooling = false, ForeignKeys = true
        }.ToString();
        options = new DbContextOptionsBuilder<ChatDbContext>().UseSqlite(connectionString).Options;
        using var db = CreateDbContext();
        db.Database.Migrate(); // Exercise the real migrations, never EnsureCreated or EF InMemory.
    }

    public ChatDbContext CreateDbContext() => new(options);
    public SqliteConversationService Store(IChatService? chat = null, ConversationLocks? locks = null, IImageGenerationService? imageService = null) =>
        new(this, chat ?? new StubChat(), locks ?? Locks, imageService ?? new StubImageGeneration());

    public void Dispose()
    {
        if (!ownsFile) return;
        foreach (var suffix in new[] { "", "-wal", "-shm", "-journal" })
            File.Delete(Filename + suffix);
    }
}

internal sealed class StubChat : IChatService
{
    public Exception? Failure { get; set; }
    public Func<Func<string, CancellationToken, Task>, CancellationToken, Task<string>>? StreamHandler { get; set; }
    public Func<string, IReadOnlyList<ChatHistoryMessage>, CancellationToken, Task<string>>? Handler { get; set; }
    public List<IReadOnlyList<ChatImage>?> ImageRequests { get; } = [];
    public List<ChatHistoryMessage[]> Histories { get; } = [];

    public Task<string> ChatAsync(string prompt, IReadOnlyList<ChatHistoryMessage> history,
        CancellationToken cancellationToken = default, IReadOnlyList<ChatImage>? images = null,
        Func<string, CancellationToken, Task>? onDelta = null, string? model = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Histories.Add(history.ToArray());
        ImageRequests.Add(images);
        if (onDelta is not null && StreamHandler is not null) return StreamHandler(onDelta, cancellationToken);
        if (Failure is not null) return Task.FromException<string>(Failure);
        return Handler?.Invoke(prompt, history, cancellationToken) ?? Task.FromResult($"Reply: {prompt}");
    }
}

internal sealed class StubImageGeneration : IImageGenerationService
{
    public Func<CancellationToken, Task<ChatImage>>? Handler { get; set; }
    public Task<ChatImage> GenerateAsync(string prompt, string model, CancellationToken cancellationToken) =>
        Handler?.Invoke(cancellationToken) ?? Task.FromResult(new ChatImage("image/png", ImageAttachmentTests.Png));
}
