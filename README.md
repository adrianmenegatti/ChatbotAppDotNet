# ChatbotAppDotNet

A .NET 10 command-line bot that answers one question and exits.

## Local setup

1. Install the .NET 10 SDK.
2. Copy `ChatbotAppDotNet.Cli/appsettings.Development.example.json` to
   `ChatbotAppDotNet.Cli/appsettings.Development.json`.
3. Set `Llm:ApiKey`, `Llm:Endpoint`, and `Llm:Model` for your provider.
4. Run `dotnet run --project ChatbotAppDotNet.Cli --launch-profile ChatbotAppDotNet.Cli`.

The launch profile selects the Development environment. The local Development
settings file is ignored by Git and excluded from publish output. Never put real
credentials in the example file or the shared appsettings.json file.

For published applications, configure `Llm__ApiKey`, `Llm__Endpoint`, and
`Llm__Model` using environment variables. Environment variables override JSON settings.

Enter one question to receive one response. Empty input, end-of-input, or `exit`
(case-insensitive) exits without a request. Failed configuration or API requests
return exit code 1; cancelled requests return 130. There is no conversation history
or interactive model selection in this version.

## Build

```sh
dotnet build ChatbotAppDotNet.sln
```

## Unit tests

Run `dotnet test ChatbotAppDotNet.sln`. The xUnit test project uses fake chat
clients and dummy settings; no API key or network access to a provider is required.
Tests cover prompt validation, request messages, independent questions, cancellation,
provider failures, client disposal, and configuration validation.
