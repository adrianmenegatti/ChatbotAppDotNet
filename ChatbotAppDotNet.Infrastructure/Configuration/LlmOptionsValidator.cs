using Microsoft.Extensions.Options;

namespace ChatbotAppDotNet.Infrastructure.Configuration;

public sealed class LlmOptionsValidator : IValidateOptions<LlmOptions>
{
    public ValidateOptionsResult Validate(string? name, LlmOptions options)
    {
        List<string> errors = [];
        if (string.IsNullOrWhiteSpace(options.ApiKey) || options.ApiKey == "YOUR_API_KEY")
            errors.Add("Llm:ApiKey must be configured.");
        if (string.IsNullOrWhiteSpace(options.Model) || options.Model == "YOUR_MODEL")
            errors.Add("Llm:Model must be configured.");
        if (!Uri.TryCreate(options.Endpoint, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            errors.Add("Llm:Endpoint must be an absolute HTTP or HTTPS URL.");

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
