using MailRouter;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Serilog;

var configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
    .AddEnvironmentVariables()
    .Build();

Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(configuration)
    .CreateLogger();

try
{
    Log.Information("mailRouter starting");

    var settings = configuration.GetSection("MailRouter").Get<MailRouterSettings>()
        ?? throw new InvalidOperationException("MailRouter configuration section is missing or invalid");

    using var httpClient = new HttpClient();
    httpClient.Timeout = TimeSpan.FromSeconds(60);

    using var loggerFactory = LoggerFactory.Create(builder =>
        builder.AddSerilog(Log.Logger, dispose: false));

    var agentServices = new AgentServicesClient(
        httpClient,
        settings.AgentServicesUrl,
        loggerFactory.CreateLogger<AgentServicesClient>());

    var llmClassifier = new LlmClassifier(
        httpClient,
        settings.LLMServiceUrl,
        settings.LLMModel,
        settings.PromptTemplate,
        settings.Classifications,
        loggerFactory.CreateLogger<LlmClassifier>());

    var processor = new EmailProcessor(
        settings,
        agentServices,
        llmClassifier,
        httpClient,
        loggerFactory.CreateLogger<EmailProcessor>());

    await processor.ProcessAsync();

    Log.Information("mailRouter complete");
    return 0;
}
catch (Exception ex)
{
    Log.Fatal(ex, "mailRouter terminated unexpectedly");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}
