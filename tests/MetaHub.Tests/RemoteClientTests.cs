using System.Net;
using MetaHub.Jellyfin.Api;
using MetaHub.Jellyfin.Configuration;
using Xunit;

namespace MetaHub.Tests;

public class RemoteClientTests
{
    [Theory]
    [InlineData("3", "2")]
    [InlineData("\"Anime\"", "\"Ongoing\"")]
    public async Task Lookup_accepts_both_enum_formats(string mediaType, string status)
    {
        var client = Client((request, _) =>
        {
            Assert.Equal("/api/lookup?source=mal&id=1%262&lang=de", request.RequestUri!.PathAndQuery);
            Assert.Equal("test-key", request.Headers.GetValues("X-Api-Key").Single());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($$"""
                    {"mediaType":{{mediaType}},"status":{{status}},"genres":["Drama"],"studios":["Example"]}
                    """)
            });
        });

        var work = await client.LookupAsync("mal", "1&2", "de", default);
        Assert.NotNull(work);
        Assert.Equal("Anime", work!.MediaType);
        Assert.Equal("Ongoing", work.Status);
        Assert.Equal("Drama", Assert.Single(work.Genres));
        Assert.Equal("Example", Assert.Single(work.Studios));
    }

    [Fact]
    public async Task Timeout_is_a_miss_but_caller_cancellation_propagates()
    {
        using var cts = new CancellationTokenSource();
        var timeout = Client((_, _) => throw new TaskCanceledException());
        Assert.Empty(await timeout.GetImagesAsync(Guid.NewGuid(), cts.Token));

        var cancelled = Client((_, token) =>
        {
            cts.Cancel();
            return Task.FromCanceled<HttpResponseMessage>(token);
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => cancelled.GetEpisodesAsync(Guid.NewGuid(), cts.Token));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"mediaType\":999}")]
    public async Task Invalid_response_is_a_miss(string body)
    {
        var client = Client((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body)
        }));
        Assert.Null(await client.GetWorkAsync(Guid.NewGuid(), default));
    }

    private static MetaHubApiClient Client(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        => new(new Factory(send), new PluginConfiguration { ApiKey = "test-key", ApiBaseUrl = "https://example.test/" });

    private sealed class Factory(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => send(request, token);
    }
}
