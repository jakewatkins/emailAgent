using EmailAgent.Entities;
using GeneralHandler.Services;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Serilog sinks and levels come from the "Serilog" configuration section.
builder.Host.UseSerilog((context, config) =>
    config.ReadFrom.Configuration(context.Configuration), preserveStaticLogger: true);

builder.Services.AddHealthChecks();
builder.Services.AddSingleton<IMailboxOperations, MailboxOperations>();

var app = builder.Build();

app.MapHealthChecks("/health");

// Spam: move the email to the provider's trash (Gmail Trash / Outlook Deleted Items) so mistakes can be recovered.
app.MapPost("/email/spam", async (Email email, IMailboxOperations mailbox, ILogger<Program> logger) =>
{
    if (string.IsNullOrWhiteSpace(email.Id) || string.IsNullOrWhiteSpace(email.Mailbox))
    {
        logger.LogWarning("Spam request rejected: email id and mailbox are required (id={EmailId}, mailbox={Mailbox})",
            email.Id, email.Mailbox);
        return Results.Problem(statusCode: 400, title: "Invalid email", detail: "Email id and mailbox are required");
    }

    logger.LogInformation("Spam: trashing email {EmailId} from {From} in {Service}/{Mailbox}",
        email.Id, email.From, email.Service, email.Mailbox);

    var result = await mailbox.TrashAsync(email.Service, email.Mailbox, email.Id);

    return result.Success
        ? Results.Ok(new { emailId = email.Id, action = "trashed" })
        : Results.Problem(statusCode: StatusFor(result.ErrorCode), title: "Spam handling failed", detail: result.ErrorMessage);
});

app.Run();

// EmailOperationErrorCodes values are HTTP statuses; a failure without a code is treated as 500.
static int StatusFor(int errorCode) => errorCode >= 400 ? errorCode : 500;

// Make the implicit Program class public so integration tests can access it
public partial class Program { }
