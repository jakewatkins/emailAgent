using System.Text.Json;
using MailboxCleaner.Models;
using MailboxCleaner.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Serilog;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: mailboxCleaner <path-to-email-json-file>");
    return 1;
}

var emailFilePath = args[0];
var appDirectory = AppContext.BaseDirectory;

var configuration = new ConfigurationBuilder()
    .SetBasePath(appDirectory)
    .AddJsonFile("settings.json", optional: false, reloadOnChange: false)
    .Build();

Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(configuration)
    .CreateLogger();

using var loggerFactory = new LoggerFactory().AddSerilog(Log.Logger);
var logger = loggerFactory.CreateLogger("mailboxCleaner");

var deleteEmailUrl = configuration["deleteEmail"];
var testMode = configuration.GetValue<int>("testMode");

if (string.IsNullOrWhiteSpace(deleteEmailUrl))
{
    Console.Error.WriteLine("Error: settings.json is missing the 'deleteEmail' setting.");
    Log.CloseAndFlush();
    return 1;
}

if (!File.Exists(emailFilePath))
{
    Console.Error.WriteLine($"Error: email JSON file not found: {emailFilePath}");
    Log.CloseAndFlush();
    return 1;
}

string fileContent;
try
{
    fileContent = File.ReadAllText(emailFilePath);
}
catch (UnauthorizedAccessException ex)
{
    Console.Error.WriteLine($"Error: could not open email JSON file: {ex.Message}");
    Log.CloseAndFlush();
    return 1;
}
catch (IOException ex)
{
    Console.Error.WriteLine($"Error: could not read email JSON file: {ex.Message}");
    Log.CloseAndFlush();
    return 1;
}

List<EmailRecord>? emails;
try
{
    emails = JsonSerializer.Deserialize<List<EmailRecord>>(fileContent);
}
catch (JsonException ex)
{
    Console.Error.WriteLine($"Error: email JSON file is not a valid JSON array: {ex.Message}");
    Log.CloseAndFlush();
    return 1;
}

if (emails is null)
{
    Console.Error.WriteLine("Error: email JSON file is not a valid JSON array.");
    Log.CloseAndFlush();
    return 1;
}

if (emails.Count == 0)
{
    Console.WriteLine("No emails to process.");
    Log.CloseAndFlush();
    return 0;
}

var auditFilePath = Path.Combine(
    Path.GetDirectoryName(Path.GetFullPath(emailFilePath)) ?? ".",
    Path.GetFileNameWithoutExtension(emailFilePath) + "-deleted.json");
var auditFile = AuditFile.Load(auditFilePath);

var candidates = emails.Where(e => !auditFile.WasSuccessfullyDeleted(e.Id)).ToList();
if (testMode == 1)
{
    candidates = candidates.Take(5).ToList();
}

Console.WriteLine($"{candidates.Count} email(s) will be processed.");

using var httpClient = new HttpClient();
var deleteClient = new EmailDeleteClient(httpClient, deleteEmailUrl, logger);

var successCount = 0;
var failureCount = 0;

foreach (var email in candidates)
{
    //Console.WriteLine($"{email.Service}: {email.Subject}");

    var userEmail = email.To.Count > 0 ? email.To[0] : string.Empty;
    var result = await deleteClient.DeleteAsync(email.Id, email.Service, userEmail);

    auditFile.RecordResult(email.Id, result);

    if (result.Deleted)
    {
        successCount++;
        Console.Write('.');
    }
    else
    {
        failureCount++;
        Console.Write('!');
    }
}

Console.WriteLine();
Console.WriteLine($"Done. {successCount} email(s) deleted successfully, {failureCount} failed.");

if (failureCount > 0)
{
    logger.LogWarning("{FailureCount} email deletion(s) failed", failureCount);
}

Log.CloseAndFlush();
return 0;
