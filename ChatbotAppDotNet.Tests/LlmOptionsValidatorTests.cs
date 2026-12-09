using ChatbotAppDotNet.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ChatbotAppDotNet.Tests;

public sealed class LlmOptionsValidatorTests
{
    [Theory]
    [InlineData("https://provider.example/v1")]
    [InlineData("http://localhost:5000")]
    public void Validate_AcceptsConfiguredHttpEndpoints(string endpoint)
    {
        var options = ValidOptions();
        options.Endpoint = endpoint;
        Assert.True(new LlmOptionsValidator().Validate(null, options).Succeeded);
    }

    [Theory]
    [InlineData("ApiKey", "")]
    [InlineData("ApiKey", " ")]
    [InlineData("ApiKey", "YOUR_API_KEY")]
    [InlineData("Model", "")]
    [InlineData("Model", "\t")]
    [InlineData("Model", "YOUR_MODEL")]
    [InlineData("Endpoint", "")]
    [InlineData("Endpoint", "not-a-url")]
    [InlineData("Endpoint", "/relative/path")]
    [InlineData("Endpoint", "ftp://provider.example")]
    public void Validate_RejectsInvalidSetting(string setting, string value)
    {
        var options = ValidOptions();
        switch (setting)
        {
            case "ApiKey": options.ApiKey = value; break;
            case "Model": options.Model = value; break;
            case "Endpoint": options.Endpoint = value; break;
        }
        var result = new LlmOptionsValidator().Validate(null, options);
        Assert.True(result.Failed);
        Assert.Contains($"Llm:{setting}", Assert.Single(result.Failures!));
        if (setting != "ApiKey")
            Assert.DoesNotContain(options.ApiKey, result.FailureMessage!);
    }

    [Fact]
    public void Validate_ReportsAllMissingSettings()
    {
        var result = new LlmOptionsValidator().Validate(null, new LlmOptions());
        Assert.True(result.Failed);
        Assert.Equal(3, result.Failures!.Count());
    }

    [Fact]
    public void ResolvingOptions_ThrowsForInvalidConfiguration()
    {
        var services = new ServiceCollection();
        services.AddOptions<LlmOptions>();
        services.AddSingleton<IValidateOptions<LlmOptions>, LlmOptionsValidator>();
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IOptions<LlmOptions>>().Value);
        Assert.Equal(3, exception.Failures.Count());
    }

    private static LlmOptions ValidOptions() => new()
    {
        ApiKey = "test-secret", Endpoint = "https://provider.example/v1", Model = "test-model"
    };
}
