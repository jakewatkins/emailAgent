using NewRelic.LogEnrichers.Serilog;
using Serilog;
using Serilog.Events;
using AgentServices.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddEnvironmentVariables();

var logLevelStr = builder.Configuration["LOG_LEVEL"] ?? "Information";
var minimumLevel = Enum.TryParse<LogEventLevel>(logLevelStr, true, out var parsed)
    ? parsed
    : LogEventLevel.Information;

var licenseKey = builder.Configuration["NEW_RELIC_LICENSE_KEY"] ?? string.Empty;
var appName = builder.Configuration["NEW_RELIC_APP_NAME"] ?? "agentServices";

var logConfig = new LoggerConfiguration()
    .MinimumLevel.Is(minimumLevel)
    .Enrich.FromLogContext()
    .Enrich.WithNewRelicLogsInContext()
    .WriteTo.Console();

if (!string.IsNullOrEmpty(licenseKey))
    logConfig = logConfig.WriteTo.NewRelicLogs(
        endpointUrl: "https://log-api.newrelic.com/log/v1",
        applicationName: appName,
        licenseKey: licenseKey);

Log.Logger = logConfig.CreateLogger();

builder.Host.UseSerilog();
builder.Services.AddControllers();
builder.Services.AddSingleton<ListService>();

var app = builder.Build();
app.MapControllers();
app.Run();

public partial class Program { }
