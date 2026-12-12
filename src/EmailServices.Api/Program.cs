using EmailServices.Api.Services;
using EmailServices.Api.DTOs;
using EmailAgent.Entities;
using Microsoft.AspNetCore.Mvc;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Serilog sinks and levels come from the "Serilog" configuration section, so destinations
// (files, New Relic, ...) can be changed without code changes.
// preserveStaticLogger: each host gets its own logger instead of sharing the static Log.Logger
// (which makes parallel in-process test hosts write into each other's sinks).
builder.Host.UseSerilog((context, config) =>
    config.ReadFrom.Configuration(context.Configuration), preserveStaticLogger: true);

// Add services
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() { Title = "Email Services API", Version = "v1" });
});
builder.Services.AddHealthChecks();

// Register application services
builder.Services.AddScoped<IEmailOperationsService, EmailOperationsService>();

var app = builder.Build();

// Configure pipeline
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

// Health check endpoints
app.MapHealthChecks("/health");
app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false
});

// API endpoints
app.MapGet("/api/v1/emails", async (
    string service,
    string userEmail,
    int count,
    IEmailOperationsService emailService,
    ILogger<Program> logger) =>
{
    try
    {
        var correlationId = Guid.NewGuid().ToString();
        logger.LogInformation("Processing get emails request for {Service}/{UserEmail} with correlation {CorrelationId}",
            service, userEmail, correlationId);

        var result = await emailService.GetEmailsAsync(service, userEmail, count > 0 ? count : 10);

        return Results.Ok(new ApiResponse<object>(true, result));
    }
    catch (ArgumentException ex)
    {
        return Results.Problem(
            statusCode: 400,
            title: "Invalid request",
            detail: ex.Message);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error processing get emails request for {Service}/{UserEmail}", service, userEmail);
        return Results.Problem(
            statusCode: 500,
            title: "Internal server error",
            detail: "An error occurred while retrieving emails");
    }
})
.WithName("GetEmails");

app.MapDelete("/api/v1/emails/{emailId}", async (
    string emailId,
    string service,
    string userEmail,
    IEmailOperationsService emailService,
    ILogger<Program> logger) =>
{
    try
    {
        var correlationId = Guid.NewGuid().ToString();
        logger.LogInformation("Processing delete email request for {EmailId} with correlation {CorrelationId}",
            emailId, correlationId);

        var result = await emailService.DeleteEmailAsync(emailId, service, userEmail);

        if (result.Success)
        {
            return Results.Ok(new ApiResponse<object>(true, new { EmailId = emailId, Deleted = true }));
        }

        return Results.Problem(
            statusCode: StatusFor(result.ErrorCode),
            title: "Email deletion failed",
            detail: result.ErrorMessage);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error processing delete request for email {EmailId}", emailId);
        return Results.Problem(
            statusCode: 500,
            title: "Internal server error",
            detail: "An error occurred while processing the email deletion request");
    }
})
.WithName("DeleteEmail");

app.MapPut("/api/v1/emails/{emailId}/move", async (
    string emailId,
    string service,
    string userEmail,
    string folder,
    IEmailOperationsService emailService,
    ILogger<Program> logger) =>
{
    try
    {
        var correlationId = Guid.NewGuid().ToString();
        logger.LogInformation("Processing move email request for {EmailId} to folder {Folder} with correlation {CorrelationId}",
            emailId, folder, correlationId);

        var result = await emailService.MoveEmailAsync(emailId, service, userEmail, folder);

        if (result.Success)
        {
            return Results.Ok(new ApiResponse<object>(true, new { EmailId = emailId, Moved = true, Folder = folder }));
        }

        return Results.Problem(
            statusCode: StatusFor(result.ErrorCode),
            title: "Email move failed",
            detail: result.ErrorMessage);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error processing move request for email {EmailId}", emailId);
        return Results.Problem(
            statusCode: 500,
            title: "Internal server error",
            detail: "An error occurred while processing the email move request");
    }
})
.WithName("MoveEmail");

app.MapPost("/api/v1/folders", async (
    string service,
    string userEmail,
    string folderName,
    IEmailOperationsService emailService,
    ILogger<Program> logger) =>
{
    try
    {
        var correlationId = Guid.NewGuid().ToString();
        logger.LogInformation("Processing create folder request for {Service}/{UserEmail} folder {FolderName} with correlation {CorrelationId}",
            service, userEmail, folderName, correlationId);

        var result = await emailService.CreateFolderAsync(service, userEmail, folderName);

        if (result.Success)
            return Results.Ok(new ApiResponse<object>(true, result));

        return Results.Problem(
            statusCode: StatusFor(result.ErrorCode),
            title: "Folder creation failed",
            detail: result.Message);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error creating folder for {Service}/{UserEmail}", service, userEmail);
        return Results.Problem(
            statusCode: 500,
            title: "Internal server error",
            detail: "An error occurred while creating the folder");
    }
})
.WithName("CreateFolder");

app.MapPost("/api/v1/emails/send", async (
    string service,
    string userEmail,
    SendEmailRequest request,
    IEmailOperationsService emailService,
    ILogger<Program> logger) =>
{
    try
    {
        var correlationId = Guid.NewGuid().ToString();
        logger.LogInformation("Processing send email request for {Service}/{UserEmail} with correlation {CorrelationId}",
            service, userEmail, correlationId);

        var result = await emailService.SendEmailAsync(service, userEmail, request);

        if (result.Success)
            return Results.Ok(new ApiResponse<SendEmailResult>(true, result));

        return Results.Problem(
            statusCode: StatusFor(result.ErrorCode),
            title: "Email send failed",
            detail: result.ErrorMessage);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error processing send request for {Service}/{UserEmail}", service, userEmail);
        return Results.Problem(
            statusCode: 500,
            title: "Internal server error",
            detail: "An error occurred while sending the email");
    }
})
// A 25 MB attachment (the Gmail limit) is about 33 MB once base64 encoded; Kestrel's default limit is ~28.6 MB
.WithMetadata(new RequestSizeLimitAttribute(40_000_000))
.WithName("SendEmail");

app.Run();

// EmailOperationErrorCodes values are HTTP statuses; a failure without a code is treated as 500.
static int StatusFor(int errorCode) => errorCode >= 400 ? errorCode : 500;

// Make the implicit Program class public so integration tests can access it
public partial class Program { }
