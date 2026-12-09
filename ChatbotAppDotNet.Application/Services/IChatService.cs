namespace ChatbotAppDotNet.Application.Services;

public interface IChatService
{
    Task<string> ChatAsync(string prompt, CancellationToken cancellationToken = default);
}