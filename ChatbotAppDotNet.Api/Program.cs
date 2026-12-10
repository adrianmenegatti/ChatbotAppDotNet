using ChatbotAppDotNet.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddInfrastructure(builder.Configuration, builder.Environment.ContentRootPath);

var app = builder.Build();
if (builder.Configuration.GetValue("Database:ApplyMigrationsOnStartup", true))
    await app.Services.InitializeInfrastructureAsync();
app.UseExceptionHandler();
app.MapControllers();
app.Run();
