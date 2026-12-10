using ChatbotAppDotNet.Application.Services;
using ChatbotAppDotNet.Infrastructure.Configuration;
using ChatbotAppDotNet.Infrastructure.Persistence;
using ChatbotAppDotNet.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ChatbotAppDotNet.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services,
        IConfiguration configuration, string contentRoot)
    {
        services.AddOptions<LlmOptions>()
            .Bind(configuration.GetSection(LlmOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<LlmOptions>, LlmOptionsValidator>();
        services.AddHttpClient("ModelDiscovery", client => client.Timeout = TimeSpan.FromSeconds(15));
        services.AddSingleton<IModelCatalog>(provider => new ModelCatalog(
            provider.GetRequiredService<IHttpClientFactory>().CreateClient("ModelDiscovery"),
            provider.GetRequiredService<IOptions<LlmOptions>>()));
        services.AddSingleton<LlmClientFactory>();
        services.AddSingleton<ILlmClientFactory>(provider => provider.GetRequiredService<LlmClientFactory>());
        services.AddSingleton<IImageClientFactory>(provider => provider.GetRequiredService<LlmClientFactory>());
        services.AddTransient<IChatService, ChatService>();
        services.AddTransient<IImageGenerationService, ImageGenerationService>();
        services.AddSingleton<ConversationLocks>();
        services.AddScoped<IConversationService, SqliteConversationService>();
        var connectionString = SqliteDatabase.ResolveConnectionString(
            configuration.GetConnectionString("ChatDatabase"), contentRoot);
        services.AddDbContextFactory<ChatDbContext>(options => options.UseSqlite(connectionString));
        return services;
    }

    public static async Task InitializeInfrastructureAsync(this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        await using var db = await services.GetRequiredService<IDbContextFactory<ChatDbContext>>()
            .CreateDbContextAsync(cancellationToken);
        await db.Database.MigrateAsync(cancellationToken);
    }
}
