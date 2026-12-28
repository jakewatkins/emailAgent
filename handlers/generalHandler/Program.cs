using EmailAgent.Entities;
using GeneralHandler;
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

// "Delete" in every handler means move to the provider's trash (Gmail Trash / Outlook Deleted Items),
// so mistakes can be recovered.
app.MapPost("/email/spam", (Email email, IMailboxOperations mailbox, ILogger<Program> logger) =>
    Trash("Spam", email, mailbox, logger));

// Recruiting: trash for now. This handler will grow (e.g. LLM assessment of the job).
app.MapPost("/email/recruiting", (Email email, IMailboxOperations mailbox, ILogger<Program> logger) =>
    Trash("Recruiting", email, mailbox, logger));

// Jacob: mail meant for someone who used my address. Forward it to him, then trash it, only if the forward was sent.
app.MapPost("/email/jacob", async (Email email, IMailboxOperations mailbox, IConfiguration config, ILogger<Program> logger) =>
{
    if (Invalid("Jacob", email, logger) is { } invalid)
        return invalid;

    var forwardTo = config["Handlers:Jacob:ForwardTo"];
    if (string.IsNullOrWhiteSpace(forwardTo))
    {
        logger.LogError("Jacob: Handlers:Jacob:ForwardTo is not set; email {EmailId} left in place", email.Id);
        return Results.Problem(statusCode: 500, title: "Jacob handling failed", detail: "Handlers:Jacob:ForwardTo is not set");
    }

    logger.LogInformation("Jacob: forwarding email {EmailId} from {From} in {Service}/{Mailbox} to {ForwardTo}",
        email.Id, email.From, email.Service, email.Mailbox, forwardTo);

    var sent = await mailbox.SendAsync(email.Service, email.Mailbox, ForwardBuilder.Build(email, forwardTo));
    if (!sent.Success)
    {
        logger.LogError("Jacob: email {EmailId} from {From} was not forwarded and is left in place: {ErrorCode} {ErrorMessage}",
            email.Id, email.From, sent.ErrorCode, sent.ErrorMessage);
        return Results.Problem(statusCode: StatusFor(sent.ErrorCode), title: "Jacob handling failed",
            detail: $"Forward not sent, email left in place: {sent.ErrorMessage}");
    }

    var trashed = await mailbox.TrashAsync(email.Service, email.Mailbox, email.Id);
    if (!trashed.Success)
    {
        logger.LogError("Jacob: forward of {EmailId} was sent but trashing it failed: {ErrorMessage}", email.Id, trashed.ErrorMessage);
        return Results.Problem(statusCode: StatusFor(trashed.ErrorCode), title: "Jacob handling failed",
            detail: $"The forward was sent, but the email could not be trashed: {trashed.ErrorMessage}");
    }

    logger.LogInformation("Jacob: forwarded email {EmailId} from {From} to {ForwardTo} and trashed it",
        email.Id, email.From, forwardTo);
    return Results.Ok(new { emailId = email.Id, action = "forwarded and trashed", forwardedTo = forwardTo });
});

// Default: classifications without a handler of their own. Only logs the email; the mailbox isn't touched.
app.MapPost("/email/default", (ClassifiedEmail email, ILogger<Program> logger) =>
{
    logger.LogInformation("Default: {Classification} email in {Mailbox} from {From}: {Subject}",
        email.Classification, email.Mailbox, email.From, email.Subject);
    return Results.Ok(new { emailId = email.Id, action = "logged" });
});

app.Run();

static async Task<IResult> Trash(string handler, Email email, IMailboxOperations mailbox, ILogger<Program> logger)
{
    if (Invalid(handler, email, logger) is { } invalid)
        return invalid;

    logger.LogInformation("{Handler}: trashing email {EmailId} from {From} in {Service}/{Mailbox}",
        handler, email.Id, email.From, email.Service, email.Mailbox);

    var result = await mailbox.TrashAsync(email.Service, email.Mailbox, email.Id);

    if (!result.Success)
    {
        logger.LogError("{Handler}: email {EmailId} from {From} was not trashed: {ErrorCode} {ErrorMessage}",
            handler, email.Id, email.From, result.ErrorCode, result.ErrorMessage);
        return Results.Problem(statusCode: StatusFor(result.ErrorCode), title: $"{handler} handling failed", detail: result.ErrorMessage);
    }

    logger.LogInformation("{Handler}: trashed email {EmailId} from {From}", handler, email.Id, email.From);
    return Results.Ok(new { emailId = email.Id, action = "trashed" });
}

// Every handler needs the email's id and mailbox to act on it
static IResult? Invalid(string handler, Email email, ILogger<Program> logger)
{
    if (!string.IsNullOrWhiteSpace(email.Id) && !string.IsNullOrWhiteSpace(email.Mailbox))
        return null;

    logger.LogWarning("{Handler} request rejected: email id and mailbox are required (id={EmailId}, mailbox={Mailbox})",
        handler, email.Id, email.Mailbox);
    return Results.Problem(statusCode: 400, title: "Invalid email", detail: "Email id and mailbox are required");
}

// EmailOperationErrorCodes values are HTTP statuses; a failure without a code is treated as 500.
static int StatusFor(int errorCode) => errorCode >= 400 ? errorCode : 500;

// Make the implicit Program class public so integration tests can access it
public partial class Program { }
