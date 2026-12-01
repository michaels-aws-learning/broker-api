using System.Net;
using System.Text;
using System.Text.Json;
using MarketDataLambda.Controllers;
using MarketDataLambda.News;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace MarketDataLambda.Tests;

public class GoogleNewsTests
{
    private const string Feed = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <rss version="2.0" xmlns:media="http://search.yahoo.com/mrss/">
          <channel>
            <title>"AAPL stock" - Google News</title>
            <item>
              <title>Apple shares rise after earnings - Reuters</title>
              <link>https://news.google.com/rss/articles/older?oc=5</link>
              <guid isPermaLink="false">older-guid</guid>
              <pubDate>Mon, 30 Nov 2026 14:05:00 GMT</pubDate>
              <description>&lt;a href="https://news.google.com/rss/articles/older"&gt;Apple shares rise&lt;/a&gt;</description>
              <source url="https://www.reuters.com">Reuters</source>
            </item>
            <item>
              <title>AT&amp;T and Apple - a partnership - CNBC</title>
              <link>https://news.google.com/rss/articles/newer?oc=5</link>
              <guid isPermaLink="false">newer-guid</guid>
              <pubDate>Tue, 01 Dec 2026 09:30:00 GMT</pubDate>
              <source url="https://www.cnbc.com">CNBC</source>
            </item>
            <item>
              <title></title>
              <link>https://news.google.com/rss/articles/no-title</link>
            </item>
          </channel>
        </rss>
        """;

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(respond(request));
        }
    }

    private static HttpResponseMessage Rss(string xml = Feed) =>
        new(HttpStatusCode.OK) { Content = new StringContent(xml, Encoding.UTF8, "application/rss+xml") };

    private static (GoogleNewsService service, StubHandler handler) Service(
        Func<HttpRequestMessage, HttpResponseMessage> respond, int cacheMinutes = 5)
    {
        var handler = new StubHandler(respond);
        var service = new GoogleNewsService(
            new HttpClient(handler),
            new MemoryCache(new MemoryCacheOptions()),
            Options.Create(new GoogleNewsOptions { CacheMinutes = cacheMinutes }),
            NullLogger<GoogleNewsService>.Instance);
        return (service, handler);
    }

    [Fact]
    public async Task ParsesItemsNewestFirstAndStripsThePublisherFromTitles()
    {
        var articles = await GoogleNewsService.ParseRssAsync(new MemoryStream(Encoding.UTF8.GetBytes(Feed)), CancellationToken.None);

        Assert.Equal(2, articles.Count);
        var newest = articles[0];
        Assert.Equal("AT&T and Apple - a partnership", newest.Title);
        Assert.Equal("https://news.google.com/rss/articles/newer?oc=5", newest.Url);
        Assert.Equal("CNBC", newest.Source);
        Assert.Equal("https://www.cnbc.com", newest.SourceUrl);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 9, 30, 0, TimeSpan.Zero), newest.PublishedAt);
        Assert.Equal("newer-guid", newest.Id);
        Assert.Equal("Apple shares rise after earnings", articles[1].Title);
    }

    [Fact]
    public async Task RefusesFeedsWithADtd()
    {
        const string xml = """<?xml version="1.0"?><!DOCTYPE rss [<!ENTITY x "boom">]><rss><channel><item><title>&x;</title><link>l</link></item></channel></rss>""";

        await Assert.ThrowsAsync<System.Xml.XmlException>(
            () => GoogleNewsService.ParseRssAsync(new MemoryStream(Encoding.UTF8.GetBytes(xml)), CancellationToken.None));
    }

    [Fact]
    public async Task BuildsTheGoogleNewsSearchUrlPerSymbolAndAppliesTheLimit()
    {
        var (service, handler) = Service(_ => Rss());

        var result = Assert.Single(await service.GetForSymbolsAsync(["BRK.B"], limit: 1, NewsSearchFilters.None, CancellationToken.None));

        Assert.Equal("BRK.B", result.Symbol);
        Assert.Equal("BRK.B stock", result.Query);
        Assert.Null(result.Error);
        Assert.Single(result.Articles);
        Assert.Equal(
            "https://news.google.com/rss/search?q=BRK.B%20stock&hl=en-US&gl=US&ceid=US%3Aen",
            Assert.Single(handler.Requests).AbsoluteUri);
    }

    [Fact]
    public async Task AFailingSymbolGetsAnErrorWithoutFailingTheOthers()
    {
        var (service, _) = Service(req => req.RequestUri!.Query.Contains("BAD")
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : Rss());

        var results = await service.GetForSymbolsAsync(["AAPL", "BAD"], 10, NewsSearchFilters.None, CancellationToken.None);

        Assert.Equal(["AAPL", "BAD"], results.Select(r => r.Symbol));
        Assert.Equal(2, results[0].Articles.Count);
        Assert.Null(results[0].Error);
        Assert.Empty(results[1].Articles);
        Assert.Equal(GoogleNewsService.FeedUnavailable, results[1].Error);
    }

    [Fact]
    public async Task SuccessfulFeedsAreCachedFailuresAreNot()
    {
        var calls = 0;
        var (service, handler) = Service(_ => ++calls == 1 ? new HttpResponseMessage(HttpStatusCode.TooManyRequests) : Rss());

        await service.GetForSymbolsAsync(["AAPL"], 10, NewsSearchFilters.None, CancellationToken.None); // fails, not cached
        await service.GetForSymbolsAsync(["AAPL"], 10, NewsSearchFilters.None, CancellationToken.None); // fetched and cached
        await service.GetForSymbolsAsync(["AAPL"], 10, NewsSearchFilters.None, CancellationToken.None); // from cache

        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task SearchFiltersAreAddedToTheQuery()
    {
        var (service, handler) = Service(_ => Rss());

        var result = Assert.Single(await service.GetForSymbolsAsync(
            ["NVDA"], 10, new NewsSearchFilters(When: "1d", Site: "reuters.com"), CancellationToken.None));

        Assert.Equal("NVDA stock site:reuters.com when:1d", result.Query);
        Assert.Equal(
            "https://news.google.com/rss/search?q=NVDA%20stock%20site%3Areuters.com%20when%3A1d&hl=en-US&gl=US&ceid=US%3Aen",
            Assert.Single(handler.Requests).AbsoluteUri);
    }

    [Fact]
    public async Task TopStoriesAndTopicsUseTheirFeedUrls()
    {
        var (service, handler) = Service(_ => Rss());

        var top = await service.GetTopStoriesAsync(1, CancellationToken.None);
        var business = await service.GetTopicAsync("BUSINESS", 50, CancellationToken.None);

        Assert.Single(top);
        Assert.Equal(2, business.Count);
        Assert.Equal(
            [
                "https://news.google.com/rss?hl=en-US&gl=US&ceid=US%3Aen",
                "https://news.google.com/rss/headlines/section/topic/BUSINESS?hl=en-US&gl=US&ceid=US%3Aen",
            ],
            handler.Requests.Select(u => u.AbsoluteUri));
    }

    [Fact]
    public async Task AFailingFeedThrowsUnavailable()
    {
        var (service, _) = Service(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        await Assert.ThrowsAsync<GoogleNewsUnavailableException>(() => service.GetTopStoriesAsync(10, CancellationToken.None));
    }

    private sealed class FakeNews(Func<IReadOnlyList<string>, IReadOnlyList<SymbolNews>> respond, bool feedsFail = false) : IGoogleNewsService
    {
        public IReadOnlyList<string>? Symbols { get; private set; }
        public NewsSearchFilters? Filters { get; private set; }
        public string? Feed { get; private set; }
        public int Limit { get; private set; }

        public Task<IReadOnlyList<SymbolNews>> GetForSymbolsAsync(
            IReadOnlyList<string> symbols, int limit, NewsSearchFilters filters, CancellationToken ct)
        {
            Symbols = symbols;
            Filters = filters;
            Limit = limit;
            return Task.FromResult(respond(symbols));
        }

        public Task<IReadOnlyList<NewsArticle>> GetTopStoriesAsync(int limit, CancellationToken ct) => FeedResult("TOP", limit);

        public Task<IReadOnlyList<NewsArticle>> GetTopicAsync(string topic, int limit, CancellationToken ct) => FeedResult(topic, limit);

        private Task<IReadOnlyList<NewsArticle>> FeedResult(string feed, int limit)
        {
            Feed = feed;
            Limit = limit;
            if (feedsFail)
                throw new GoogleNewsUnavailableException("down");
            return Task.FromResult<IReadOnlyList<NewsArticle>>([new NewsArticle("t", "u", null, null, null, null)]);
        }
    }

    private static GoogleNewsController Controller(IGoogleNewsService news) =>
        new(news) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };

    private static IReadOnlyList<SymbolNews> Ok(IReadOnlyList<string> symbols) =>
        symbols.Select(s => new SymbolNews(s, s + " stock", [])).ToList();

    [Fact]
    public async Task NormalizesAndDeduplicatesSymbolsAndDefaultsTheLimit()
    {
        var news = new FakeNews(Ok);

        var result = await Controller(news).Get(" aapl, MSFT ,aapl,,", null, null, null, CancellationToken.None);

        var body = Assert.IsType<GoogleNewsResponse>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.Equal(["AAPL", "MSFT"], news.Symbols);
        Assert.Equal(GoogleNewsController.DefaultLimit, news.Limit);
        Assert.Equal(2, body.News.Count);
    }

    [Fact]
    public async Task PassesNormalizedFiltersToTheService()
    {
        var news = new FakeNews(Ok);

        await Controller(news).Get("NVDA", null, " 12H ", " Reuters.com ", CancellationToken.None);

        Assert.Equal(new NewsSearchFilters("12h", "reuters.com"), news.Filters);
    }

    [Theory]
    [InlineData(null, null, null, null, "symbols is required")]
    [InlineData("AAPL", 0, null, null, "limit must be between")]
    [InlineData("AAPL", 51, null, null, "limit must be between")]
    [InlineData("A,B,C,D,E,F,G,H,I,J,K", null, null, null, "At most 10 symbols")]
    [InlineData("AAPL,<script>", null, null, null, "is not a valid symbol")]
    [InlineData("AAPL", null, "1w", null, "when must be")]
    [InlineData("AAPL", null, "0d", null, "when must be")]
    [InlineData("AAPL", null, "1d OR x", null, "when must be")]
    [InlineData("AAPL", null, null, "https://reuters.com", "site must be")]
    [InlineData("AAPL", null, null, "reuters.com OR when:1y", "site must be")]
    [InlineData("AAPL", null, null, "localhost", "site must be")]
    public async Task InvalidRequestsAre400(string? symbols, int? limit, string? when, string? site, string detail)
    {
        var news = new FakeNews(Ok);

        var result = Assert.IsType<ObjectResult>(await Controller(news).Get(symbols, limit, when, site, CancellationToken.None));

        Assert.Equal(400, result.StatusCode);
        Assert.Contains(detail, Assert.IsType<ProblemDetails>(result.Value).Detail);
        Assert.Null(news.Symbols);
    }

    [Fact]
    public async Task AllFeedsFailingIs502()
    {
        var news = new FakeNews(symbols => symbols.Select(s => new SymbolNews(s, s, [], "down")).ToList());

        var result = Assert.IsType<ObjectResult>(await Controller(news).Get("AAPL,MSFT", null, null, null, CancellationToken.None));

        Assert.Equal(502, result.StatusCode);
    }

    [Fact]
    public async Task TopStoriesReturnsTheTopFeed()
    {
        var news = new FakeNews(Ok);

        var result = await Controller(news).TopStories(5, CancellationToken.None);

        var body = Assert.IsType<NewsFeedResponse>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.Equal("top", body.Feed);
        Assert.Single(body.Articles);
        Assert.Equal(("TOP", 5), (news.Feed, news.Limit));
    }

    [Theory]
    [InlineData("business", "BUSINESS")]
    [InlineData(" Technology ", "TECHNOLOGY")]
    public async Task TopicIsCaseInsensitive(string topic, string expected)
    {
        var news = new FakeNews(Ok);

        var result = await Controller(news).Topic(topic, null, CancellationToken.None);

        var body = Assert.IsType<NewsFeedResponse>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.Equal(expected.ToLowerInvariant(), body.Feed);
        Assert.Equal((expected, GoogleNewsController.DefaultLimit), (news.Feed, news.Limit));
    }

    [Fact]
    public async Task UnknownTopicIs400()
    {
        var news = new FakeNews(Ok);

        var result = Assert.IsType<ObjectResult>(await Controller(news).Topic("crypto", null, CancellationToken.None));

        Assert.Equal(400, result.StatusCode);
        Assert.Contains("business", Assert.IsType<ProblemDetails>(result.Value).Detail);
        Assert.Null(news.Feed);
    }

    [Fact]
    public async Task FeedFailureIs502()
    {
        var news = new FakeNews(Ok, feedsFail: true);

        var top = Assert.IsType<ObjectResult>(await Controller(news).TopStories(null, CancellationToken.None));
        var topic = Assert.IsType<ObjectResult>(await Controller(news).Topic("business", null, CancellationToken.None));

        Assert.Equal((502, 502), (top.StatusCode, topic.StatusCode));
    }

    [Fact]
    public void LambdaEnvironmentVariablesOverrideAppSettings()
    {
        // The CDK stack sets GoogleNews__{Key} on the function; the Lambda host reads environment variables after
        // appsettings.json, so the deployed values must win.
        var variables = new Dictionary<string, string>
        {
            ["GoogleNews__QueryFormat"] = "\"{0}\" shares",
            ["GoogleNews__CacheMinutes"] = "12",
            ["GoogleNews__Edition"] = "GB:en",
        };
        var previous = variables.Keys.ToDictionary(k => k, Environment.GetEnvironmentVariable);
        foreach (var (key, value) in variables)
            Environment.SetEnvironmentVariable(key, value);
        try
        {
            var configuration = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["GoogleNews:QueryFormat"] = "{0} stock",
                    ["GoogleNews:CacheMinutes"] = "5",
                    ["GoogleNews:Language"] = "en-US",
                })
                .AddEnvironmentVariables()
                .Build();
            var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection()
                .AddLogging()
                .AddGoogleNews(configuration)
                .BuildServiceProvider();

            var options = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions
                .GetRequiredService<IOptions<GoogleNewsOptions>>(services).Value;
            Assert.Equal("\"{0}\" shares", options.QueryFormat);
            Assert.Equal(12, options.CacheMinutes);
            Assert.Equal("GB:en", options.Edition);
            Assert.Equal("en-US", options.Language);
        }
        finally
        {
            foreach (var (key, value) in previous)
                Environment.SetEnvironmentVariable(key, value);
        }
    }

    [Fact]
    public void SerializesWithSnakeCaseFields()
    {
        var json = JsonSerializer.Serialize(new GoogleNewsResponse([
            new SymbolNews("AAPL", "AAPL stock", [new NewsArticle("t", "u", "s", "su", DateTimeOffset.UnixEpoch, "g")])
        ]));

        Assert.Contains("\"source_url\":\"su\"", json);
        Assert.Contains("\"published_at\":\"1970-01-01T00:00:00+00:00\"", json);
        Assert.Contains("\"error\":null", json);
    }
}
