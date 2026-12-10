using Microsoft.EntityFrameworkCore;

namespace ChatbotAppDotNet.Infrastructure.Persistence;

public sealed class ChatDbContext(DbContextOptions<ChatDbContext> options) : DbContext(options)
{
    public DbSet<StoredConversation> Conversations => Set<StoredConversation>();
    public DbSet<StoredMessage> Messages => Set<StoredMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var conversations = modelBuilder.Entity<StoredConversation>();
        conversations.ToTable("Conversations");
        conversations.HasKey(conversation => conversation.Id);
        conversations.Property(conversation => conversation.Version).IsConcurrencyToken();
        conversations.HasMany(conversation => conversation.Messages).WithOne()
            .HasForeignKey(message => message.ConversationId).OnDelete(DeleteBehavior.Cascade);

        var messages = modelBuilder.Entity<StoredMessage>();
        messages.ToTable("Messages", table =>
        {
            table.HasCheckConstraint("CK_Messages_Role", "Role IN ('user', 'assistant')");
            table.HasCheckConstraint("CK_Messages_Sequence", "Sequence >= 0");
        });
        messages.HasKey(message => message.Id);
        messages.Property(message => message.Role).IsRequired().HasMaxLength(16);
        messages.Property(message => message.Content).IsRequired();
        messages.HasIndex(message => new { message.ConversationId, message.Sequence }).IsUnique();
    }
}

public sealed class StoredConversation
{
    public Guid Id { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public long Version { get; set; }
    public List<StoredMessage> Messages { get; set; } = [];
}

public sealed class StoredMessage
{
    public Guid Id { get; set; }
    public Guid ConversationId { get; set; }
    public long Sequence { get; set; }
    public string Role { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public string? ImagesJson { get; set; }
    public long? InputTokens { get; set; }
    public long? OutputTokens { get; set; }
    public long? TotalTokens { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
