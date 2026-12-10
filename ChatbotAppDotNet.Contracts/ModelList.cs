namespace ChatbotAppDotNet.Contracts;

public sealed record ModelList(string DefaultModel, IReadOnlyList<string> Models, IReadOnlyList<string>? ImageModels = null);
