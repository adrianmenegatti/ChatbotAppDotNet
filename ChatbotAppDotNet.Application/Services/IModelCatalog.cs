namespace ChatbotAppDotNet.Application.Services;

public interface IModelCatalog
{
    string DefaultModel { get; }
    Task<IReadOnlyList<string>> GetModelsAsync(CancellationToken cancellationToken);
    Task<string> ResolveAsync(string? model, CancellationToken cancellationToken);
}
