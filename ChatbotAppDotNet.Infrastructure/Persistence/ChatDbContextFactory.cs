using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ChatbotAppDotNet.Infrastructure.Persistence;

// Keeps migration tooling independent of API startup and provider credentials.
public sealed class ChatDbContextFactory : IDesignTimeDbContextFactory<ChatDbContext>
{
    public ChatDbContext CreateDbContext(string[] args)
    {
        var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "ChatbotAppDotNet.Api")))
            directory = directory.Parent;
        if (directory is null)
            throw new InvalidOperationException("Run EF commands from inside the ChatbotAppDotNet repository.");

        var apiRoot = Path.Combine(directory.FullName, "ChatbotAppDotNet.Api");
        var connectionString = SqliteDatabase.ResolveConnectionString(
            Environment.GetEnvironmentVariable("ConnectionStrings__ChatDatabase"), apiRoot);
        return new ChatDbContext(new DbContextOptionsBuilder<ChatDbContext>().UseSqlite(connectionString).Options);
    }
}
