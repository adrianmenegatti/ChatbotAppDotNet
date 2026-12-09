using System.ClientModel;
using ChatbotAppDotNet.Application.Services;
using ChatbotAppDotNet.Infrastructure.Configuration;
using ChatbotAppDotNet.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using var cancellation = new CancellationTokenSource();
ConsoleCancelEventHandler cancelHandler = (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
};
Console.CancelKeyPress += cancelHandler;

try
{
    var builder = Host.CreateApplicationBuilder(args);
    builder.Services.AddOptions<LlmOptions>()
        .Bind(builder.Configuration.GetSection(LlmOptions.SectionName));
    builder.Services.AddSingleton<IValidateOptions<LlmOptions>, LlmOptionsValidator>();
    builder.Services.AddTransient<ILlmClientFactory, LlmClientFactory>();
    builder.Services.AddTransient<IChatService, ChatService>();

    using var host = builder.Build();
    // Resolve options now so configuration errors are reported before accepting input.
    _ = host.Services.GetRequiredService<IOptions<LlmOptions>>().Value;

    Console.WriteLine("Welcome to Chatbot!");
    Console.WriteLine();
    Console.WriteLine("Please enter your prompt or type 'exit' to exit...");
    var prompt = Console.ReadLine()?.Trim();
    cancellation.Token.ThrowIfCancellationRequested();
    if (string.IsNullOrWhiteSpace(prompt) || string.Equals(prompt, "exit", StringComparison.OrdinalIgnoreCase))
        return 0;

    var chatService = host.Services.GetRequiredService<IChatService>();
    var response = await chatService.ChatAsync(prompt, cancellation.Token);
    Console.WriteLine(response);
    return 0;
}
catch (OptionsValidationException exception)
{
    Console.Error.WriteLine($"Configuration error: {string.Join(" ", exception.Failures)}");
    return 1;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Request cancelled.");
    return 130;
}
catch (Exception exception) when (exception is ClientResultException or HttpRequestException or AggregateException)
{
    Console.Error.WriteLine("The request failed. Check your connection, endpoint, API key, and model configuration.");
    return 1;
}
finally
{
    Console.CancelKeyPress -= cancelHandler;
}
