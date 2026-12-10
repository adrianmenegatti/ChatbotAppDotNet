using ChatbotAppDotNet.Application.Models;
using ChatbotAppDotNet.Application.Services;
using ChatbotAppDotNet.Application.Exceptions;
using System.ClientModel;
using System.Text.Json;
using ChatbotAppDotNet.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ChatbotAppDotNet.Infrastructure.Services;

public sealed class SqliteConversationService(
    IDbContextFactory<ChatDbContext> database, IChatService chatService, ConversationLocks locks, IImageGenerationService imageService) : IConversationService
{
    public async Task<ConversationSnapshot> CreateAsync(CancellationToken cancellationToken)
    {
        await using var db = await database.CreateDbContextAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var conversation = new StoredConversation { Id = Guid.NewGuid(), CreatedAtUtc = now, UpdatedAtUtc = now };
        db.Conversations.Add(conversation);
        await db.SaveChangesAsync(cancellationToken);
        return new ConversationSnapshot(conversation.Id, []);
    }

    public async Task<ConversationSnapshot?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await database.CreateDbContextAsync(cancellationToken);
        // A single query gives a consistent conversation/transcript snapshot.
        var conversation = await db.Conversations.AsNoTracking().Include(item => item.Messages)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        return conversation is null ? null : new ConversationSnapshot(id, conversation.Messages.OrderBy(message => message.Sequence)
            .Select(message => ToMessage(message)).ToArray());
    }

    public async Task<ChatHistoryMessage?> SendAsync(Guid id, string message, CancellationToken cancellationToken, IReadOnlyList<ChatImage>? images = null,
        Func<string, CancellationToken, Task>? onDelta = null, string? model = null)
    {
        if (images is not { Count: > 0 }) ArgumentException.ThrowIfNullOrWhiteSpace(message);
        return await ExecuteTurnAsync(id, message, images, async history =>
        {
            var reply = await chatService.ChatAsync(message, history, cancellationToken, images, onDelta, model);
            return new ChatHistoryMessage("assistant", reply.Text, Usage: reply.Usage);
        }, cancellationToken);
    }

    public Task<ChatHistoryMessage?> GenerateImageAsync(Guid id, string prompt, string model, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        return ExecuteTurnAsync(id, prompt, null, async _ =>
        {
            var generated = await imageService.GenerateAsync(prompt, model, cancellationToken);
            return new ChatHistoryMessage("assistant", "Generated image.", [generated.Image], generated.Usage);
        }, cancellationToken);
    }

    private async Task<ChatHistoryMessage?> ExecuteTurnAsync(Guid id, string message, IReadOnlyList<ChatImage>? images,
        Func<IReadOnlyList<ChatHistoryMessage>, Task<ChatHistoryMessage>> generate, CancellationToken cancellationToken)
    {
        using var lease = await locks.AcquireAsync(id, cancellationToken);
        await using var db = await database.CreateDbContextAsync(cancellationToken);
        var conversation = await db.Conversations.Include(item => item.Messages)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (conversation is null) return null;
        var history = conversation.Messages.OrderBy(item => item.Sequence)
            .Select(item => ToMessage(item)).ToArray();

        // Do not hold a database transaction open while waiting for the provider.
        ChatHistoryMessage reply;
        try
        {
            reply = await generate(history);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ChatProviderTimeoutException(exception);
        }
        catch (Exception exception) when (exception is ClientResultException or HttpRequestException or AggregateException)
        {
            throw new ChatProviderException(exception);
        }
        cancellationToken.ThrowIfCancellationRequested();
        var sequence = conversation.Messages.Count == 0 ? 0 : conversation.Messages.Max(item => item.Sequence) + 1;
        var now = DateTime.UtcNow;
        db.Messages.Add(new StoredMessage
        {
            Id = Guid.NewGuid(), ConversationId = id, Sequence = sequence,
            Role = "user", Content = message, CreatedAtUtc = now,
            ImagesJson = images is { Count: > 0 } ? JsonSerializer.Serialize(images) : null
        });
        db.Messages.Add(new StoredMessage
        {
            Id = Guid.NewGuid(), ConversationId = id, Sequence = sequence + 1,
            Role = "assistant", Content = reply.Content, CreatedAtUtc = now,
            ImagesJson = reply.Images is { Count: > 0 } ? JsonSerializer.Serialize(reply.Images) : null,
            InputTokens = reply.Usage?.InputTokens, OutputTokens = reply.Usage?.OutputTokens, TotalTokens = reply.Usage?.TotalTokens
        });
        conversation.UpdatedAtUtc = now;
        conversation.Version++;
        try
        {
            // EF saves both messages and metadata in one transaction.
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConversationConflictException(exception);
        }
        return reply;
    }

    private static ChatHistoryMessage ToMessage(StoredMessage message) => new(message.Role, message.Content,
        ReadImages(message.ImagesJson), TokenUsage.FromCounts(message.InputTokens, message.OutputTokens, message.TotalTokens));

    private static ChatImage[]? ReadImages(string? json) =>
        json is null ? null : JsonSerializer.Deserialize<ChatImage[]>(json);

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        using var lease = await locks.AcquireAsync(id, cancellationToken);
        await using var db = await database.CreateDbContextAsync(cancellationToken);
        // SQLite's foreign key cascade also removes all stored messages.
        return await db.Conversations.Where(item => item.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;
    }
}
