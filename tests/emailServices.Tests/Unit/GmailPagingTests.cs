using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Web;
using EmailAgent.Entities;
using EmailAgent.Services;
using Google.Apis.Http;
using Google.Apis.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace emailServices.Tests.Unit
{
    // Offline: a fake Gmail API holding 7 messages (m1 oldest ... m7 newest), listed newest first, 3 per page at most.
    public class GmailPagingTests
    {
        private const int PageSize = 3;
        private static readonly string[] Inbox = ["m7", "m6", "m5", "m4", "m3", "m2", "m1"];

        private readonly FakeGmail _gmail = new();

        [Fact]
        public async Task GetEmail_FollowsPagesToTheEndOfTheInbox()
        {
            var response = await GetEmail(100);

            Assert.True(response.Success, response.Message);
            Assert.Equal(["m1", "m2", "m3", "m4", "m5", "m6", "m7"], response.Emails.Select(e => e.Id));
            Assert.Equal(7, response.Count);
            Assert.Equal(3, _gmail.ListCalls);
        }

        [Fact]
        public async Task GetEmail_StopsAtTheRequestedCount_KeepingTheNewest()
        {
            var response = await GetEmail(5);

            Assert.Equal(["m3", "m4", "m5", "m6", "m7"], response.Emails.Select(e => e.Id));
            Assert.Equal(2, _gmail.ListCalls);
        }

        private async Task<GetEmailResponse> GetEmail(int count)
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["keyvaultName"] = "offline-test-vault" })
                .Build();
            using var service = new GmailService(configuration,
                new KeyVaultService(configuration, NullLogger<KeyVaultService>.Instance),
                NullLogger<GmailService>.Instance, "offline@example.com");

            // Connecting needs Key Vault, so plug in an already connected client
            typeof(GmailService).GetField("_gmailService", BindingFlags.NonPublic | BindingFlags.Instance)!
                .SetValue(service, new Google.Apis.Gmail.v1.GmailService(new BaseClientService.Initializer
                {
                    HttpClientFactory = new FakeFactory(_gmail),
                    GZipEnabled = false
                }));

            return await service.GetEmail(new GetEmailRequest(0, count));
        }

        private class FakeFactory(HttpMessageHandler handler) : HttpClientFactory
        {
            protected override HttpMessageHandler CreateHandler(CreateHttpClientArgs args) => handler;
        }

        private class FakeGmail : HttpMessageHandler
        {
            public int ListCalls { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var path = request.RequestUri!.AbsolutePath;
                string json;
                if (path.EndsWith("/messages", StringComparison.Ordinal))
                {
                    ListCalls++;
                    var query = HttpUtility.ParseQueryString(request.RequestUri.Query);
                    var start = int.Parse(query["pageToken"] ?? "0");
                    var page = Inbox.Skip(start).Take(Math.Min(PageSize, int.Parse(query["maxResults"] ?? "100"))).ToList();
                    var next = start + page.Count;
                    json = JsonSerializer.Serialize(new
                    {
                        messages = page.Select(id => new { id }),
                        nextPageToken = next < Inbox.Length ? next.ToString() : null
                    });
                }
                else
                {
                    json = JsonSerializer.Serialize(new { id = path[(path.LastIndexOf('/') + 1)..], payload = new { headers = Array.Empty<object>() } });
                }

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                });
            }
        }
    }
}
