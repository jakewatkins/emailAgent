#!/usr/bin/env dotnet
#:project ../src/emailServices/emailServices.csproj
#:property TargetFramework=net10.0
#:property PublishAot=false
#:property NoWarn=$(NoWarn);NU1701;NU1903

// Permanently deletes everything in the Inbox of the two accounts below. Other folders are left alone.
// Nothing goes to the trash, so it cannot be undone.
// It shows how many emails it found and deletes nothing until you type DELETE.
//
// Usage: dotnet run scripts/delete-inbox-email.cs

using EmailAgent.Services;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Gmail.v1.Data;
using Google.Apis.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Graph;
using Microsoft.Graph.Models.ODataErrors;
using Microsoft.Identity.Client;
using Gmail = Google.Apis.Gmail.v1.GmailService;

const string GmailAccount = "jakew@guerillaprogrammer.com";
const string OutlookAccount = "RunsInCirclesScreaming@msn.com";

var log = NullLogger.Instance;
var keyVault = new KeyVaultService(
    new ConfigurationBuilder().AddInMemoryCollection([new("keyvaultName", "kvGPSecrets")]).Build(),
    NullLogger<KeyVaultService>.Instance);

Console.WriteLine("Counting Inbox emails...");
var gmail = await ConnectGmail();
var gmailIds = await ListGmail();
Console.WriteLine($"  {GmailAccount}: {gmailIds.Count}");

var outlook = await ConnectOutlook();
var outlookIds = await ListOutlook();
Console.WriteLine($"  {OutlookAccount}: {outlookIds.Count}");

if (gmailIds.Count + outlookIds.Count == 0)
    return 0;

Console.Write("Permanently delete all of these? This cannot be undone. Type DELETE to continue: ");
if (Console.ReadLine() != "DELETE")
{
    Console.WriteLine("Cancelled. Nothing was deleted.");
    return 1;
}

// Gmail deletes up to 1000 emails per request
var gmailDeleted = 0;
foreach (var ids in gmailIds.Chunk(1000))
{
    await gmail.Users.Messages.BatchDelete(new BatchDeleteMessagesRequest { Ids = ids }, "me").ExecuteAsync();
    gmailDeleted += ids.Length;
    Console.WriteLine($"  {GmailAccount}: {gmailDeleted}/{gmailIds.Count}");
}

// Outlook deletes one email per request and allows 4 requests at a time per mailbox
var outlookDone = 0;
var outlookFailed = 0;
await Parallel.ForEachAsync(outlookIds, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (id, cancel) =>
{
    try
    {
        await outlook.Me.Messages[id].PermanentDelete.PostAsync(cancellationToken: cancel);
    }
    catch (ODataError ex) when (ex.ResponseStatusCode == 404)
    {
        // Already gone
    }
    catch (Exception ex)
    {
        Interlocked.Increment(ref outlookFailed);
        Console.Error.WriteLine($"  Outlook delete failed: {ex.Message}");
    }

    var done = Interlocked.Increment(ref outlookDone);
    if (done % 100 == 0 || done == outlookIds.Count)
        Console.WriteLine($"  {OutlookAccount}: {done}/{outlookIds.Count}");
});

Console.WriteLine($"Done. Deleted {gmailDeleted} Gmail and {outlookIds.Count - outlookFailed} Outlook emails; {outlookFailed} failed.");
return outlookFailed == 0 ? 0 : 1;

async Task<Gmail> ConnectGmail()
{
    var credential = await GoogleWebAuthorizationBroker.AuthorizeAsync(
        new ClientSecrets
        {
            ClientId = await keyVault.GetSecretAsync("googleClientId"),
            ClientSecret = await keyVault.GetSecretAsync("googleClientSecret")
        },
        [Gmail.Scope.MailGoogleCom], GmailAccount, CancellationToken.None,
        new KeyVaultDataStore(keyVault, GmailAccount, log));

    var service = new Gmail(new BaseClientService.Initializer { HttpClientInitializer = credential });
    RequireAccount((await service.Users.GetProfile("me").ExecuteAsync()).EmailAddress, GmailAccount);
    return service;
}

async Task<List<string>> ListGmail()
{
    var ids = new List<string>();
    var request = gmail.Users.Messages.List("me");
    request.LabelIds = "INBOX";
    request.MaxResults = 500;
    do
    {
        var page = await request.ExecuteAsync();
        ids.AddRange((page.Messages ?? []).Select(m => m.Id));
        request.PageToken = page.NextPageToken;
    }
    while (!string.IsNullOrEmpty(request.PageToken));
    return ids;
}

async Task<GraphServiceClient> ConnectOutlook()
{
    var app = PublicClientApplicationBuilder
        .Create(await keyVault.GetSecretAsync("outlookClientId"))
        .WithAuthority("https://login.microsoftonline.com/consumers")
        .WithRedirectUri("http://localhost")
        .Build();
    var cache = new KeyVaultTokenCache(keyVault, OutlookAccount, log);
    app.UserTokenCache.SetBeforeAccessAsync(cache.BeforeAccessNotification);
    app.UserTokenCache.SetAfterAccessAsync(cache.AfterAccessNotification);

    // The provider signs in with the first saved account, so that is the one to check
    RequireAccount((await app.GetAccountsAsync()).FirstOrDefault()?.Username, OutlookAccount);
    return new GraphServiceClient(new MSALAuthenticationProvider(app, ["Mail.ReadWrite"], log));
}

async Task<List<string>> ListOutlook()
{
    var ids = new List<string>();
    var page = await outlook.Me.MailFolders["Inbox"].Messages.GetAsync(request =>
    {
        request.QueryParameters.Select = ["id"];
        request.QueryParameters.Top = 500;
    });
    while (page != null)
    {
        ids.AddRange(page.Value!.Select(m => m.Id!));
        page = page.OdataNextLink == null ? null : await outlook.Me.MailFolders["Inbox"].Messages.WithUrl(page.OdataNextLink).GetAsync();
    }
    return ids;
}

static void RequireAccount(string? actual, string expected)
{
    if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException($"Expected to be signed in as {expected}, but found {actual ?? "no saved sign-in"}.");
}
