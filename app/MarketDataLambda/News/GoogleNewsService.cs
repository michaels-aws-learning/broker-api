using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace MarketDataLambda.News;

/// <summary>Optional Google News search operators added to each symbol's query.</summary>
/// <param name="When">Recency, e.g. <c>12h</c> or <c>1d</c> (sent as <c>when:1d</c>).</param>
/// <param name="Site">Publisher domain, e.g. <c>reuters.com</c> (sent as <c>site:reuters.com</c>).</param>
public sealed record NewsSearchFilters(string? When = null, string? Site = null)
{
    public static readonly NewsSearchFilters None = new();
}

/// <summary>A Google News feed could not be fetched or read.</summary>
public sealed class GoogleNewsUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

public interface IGoogleNewsService
{
    /// <summary>
    /// Search results for each symbol (fetched in parallel), newest first, at most <paramref name="limit"/> per symbol.
    /// A symbol whose feed fails gets an empty list and an <see cref="SymbolNews.Error"/>; the others are unaffected.
    /// </summary>
    Task<IReadOnlyList<SymbolNews>> GetForSymbolsAsync(
        IReadOnlyList<string> symbols, int limit, NewsSearchFilters filters, CancellationToken ct);

    /// <summary>Google News top stories (the front page). Throws <see cref="GoogleNewsUnavailableException"/> on failure.</summary>
    Task<IReadOnlyList<NewsArticle>> GetTopStoriesAsync(int limit, CancellationToken ct);

    /// <summary>
    /// Top stories of one section (<see cref="GoogleNewsService.Topics"/>, e.g. <c>BUSINESS</c>).
    /// Throws <see cref="GoogleNewsUnavailableException"/> on failure.
    /// </summary>
    Task<IReadOnlyList<NewsArticle>> GetTopicAsync(string topic, int limit, CancellationToken ct);
}

/// <summary>
/// Reads Google News RSS feeds and turns their items into <see cref="NewsArticle"/>s, newest first:
/// <list type="bullet">
/// <item>search: <c>{BaseUrl}/search?q=NVDA stock when:1d&amp;hl=en-US&amp;gl=US&amp;ceid=US:en</c></item>
/// <item>top stories: <c>{BaseUrl}?hl=...</c></item>
/// <item>section: <c>{BaseUrl}/headlines/section/topic/BUSINESS?hl=...</c> (Google redirects it to a
/// <c>/rss/topics/...</c> URL, which HttpClient follows)</item>
/// </list>
/// Each feed URL is cached for <see cref="GoogleNewsOptions.CacheMinutes"/>.
/// </summary>
public sealed class GoogleNewsService : IGoogleNewsService
{
    public const string FeedUnavailable = "Google News is unavailable for this symbol right now.";

    /// <summary>Google News sections (the <c>topic</c> path segment), upper case.</summary>
    public static readonly IReadOnlySet<string> Topics = new HashSet<string>(StringComparer.Ordinal)
    {
        "WORLD", "NATION", "BUSINESS", "TECHNOLOGY", "ENTERTAINMENT", "SPORTS", "SCIENCE", "HEALTH",
    };

    private readonly HttpClient _http;
    private readonly IMemoryCache _cache;
    private readonly GoogleNewsOptions _options;
    private readonly ILogger<GoogleNewsService> _logger;

    public GoogleNewsService(HttpClient http, IMemoryCache cache, IOptions<GoogleNewsOptions> options, ILogger<GoogleNewsService> logger)
    {
        _http = http;
        _cache = cache;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<IReadOnlyList<SymbolNews>> GetForSymbolsAsync(
        IReadOnlyList<string> symbols, int limit, NewsSearchFilters filters, CancellationToken ct)
        => await Task.WhenAll(symbols.Select(symbol => GetForSymbolAsync(symbol, limit, filters, ct)));

    public async Task<IReadOnlyList<NewsArticle>> GetTopStoriesAsync(int limit, CancellationToken ct)
        => (await GetFeedAsync(Url(""), "top stories", ct)).Take(limit).ToList();

    public async Task<IReadOnlyList<NewsArticle>> GetTopicAsync(string topic, int limit, CancellationToken ct)
    {
        if (!Topics.Contains(topic))
            throw new ArgumentOutOfRangeException(nameof(topic), topic, "Unknown Google News topic.");
        return (await GetFeedAsync(Url($"/headlines/section/topic/{topic}"), $"{topic} topic", ct)).Take(limit).ToList();
    }

    private async Task<SymbolNews> GetForSymbolAsync(string symbol, int limit, NewsSearchFilters filters, CancellationToken ct)
    {
        var query = BuildQuery(symbol, filters);
        try
        {
            var articles = await GetFeedAsync(Url("/search", query), $"search for {symbol}", ct);
            return new SymbolNews(symbol, query, articles.Take(limit).ToList());
        }
        catch (GoogleNewsUnavailableException)
        {
            return new SymbolNews(symbol, query, [], FeedUnavailable);
        }
    }

    /// <summary>The symbol's search text (<see cref="GoogleNewsOptions.QueryFormat"/>) plus any <c>site:</c>/<c>when:</c> operators.</summary>
    internal string BuildQuery(string symbol, NewsSearchFilters filters)
    {
        var query = string.Format(CultureInfo.InvariantCulture, _options.QueryFormat, symbol);
        if (filters.Site != null)
            query += " site:" + filters.Site;
        if (filters.When != null)
            query += " when:" + filters.When;
        return query;
    }

    internal string Url(string path, string? query = null)
    {
        var url = _options.BaseUrl.TrimEnd('/', '?') + path + "?";
        if (query != null)
            url += $"q={Uri.EscapeDataString(query)}&";
        return url + $"hl={Uri.EscapeDataString(_options.Language)}&gl={Uri.EscapeDataString(_options.Country)}" +
               $"&ceid={Uri.EscapeDataString(_options.Edition)}";
    }

    /// <summary>All articles of the feed at <paramref name="url"/>, newest first. Only successful fetches are cached.</summary>
    private async Task<IReadOnlyList<NewsArticle>> GetFeedAsync(string url, string feedName, CancellationToken ct)
    {
        if (_options.CacheMinutes > 0 && _cache.TryGetValue(url, out IReadOnlyList<NewsArticle>? cached) && cached != null)
            return cached;

        IReadOnlyList<NewsArticle> articles;
        try
        {
            using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"Google News returned {(int)response.StatusCode}.", null, response.StatusCode);

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            articles = await ParseRssAsync(stream, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or XmlException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Google News {Feed} failed: {ExceptionType} {ExceptionMessage}",
                feedName, ex.GetType().Name, ex.Message);
            throw new GoogleNewsUnavailableException($"Google News {feedName} is unavailable.", ex);
        }

        if (_options.CacheMinutes > 0)
            _cache.Set(url, articles, TimeSpan.FromMinutes(_options.CacheMinutes));
        return articles;
    }

    /// <summary>
    /// Parses an RSS 2.0 document. Items without a title or link are skipped. DTDs are refused, so the
    /// feed can't expand entities or load external resources.
    /// </summary>
    internal static async Task<IReadOnlyList<NewsArticle>> ParseRssAsync(Stream xml, CancellationToken ct)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, Async = true };
        using var reader = XmlReader.Create(xml, settings);
        var doc = await XDocument.LoadAsync(reader, LoadOptions.None, ct);

        var items = doc.Root?.Element("channel")?.Elements("item") ?? [];
        var articles = new List<NewsArticle>();
        foreach (var item in items)
        {
            var title = Text(item, "title");
            var link = Text(item, "link");
            if (title == null || link == null)
                continue;

            var source = item.Element("source");
            var sourceName = Clean(source?.Value);
            articles.Add(new NewsArticle(
                StripSourceSuffix(title, sourceName),
                link,
                sourceName,
                Clean(source?.Attribute("url")?.Value),
                ParseDate(Text(item, "pubDate")),
                Text(item, "guid")));
        }

        return articles
            .OrderByDescending(a => a.PublishedAt ?? DateTimeOffset.MinValue)
            .ToList();
    }

    private static string? Text(XElement item, string name) => Clean(item.Element(name)?.Value);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Google titles end with " - {publisher}", which is already in <c>source</c>.</summary>
    private static string StripSourceSuffix(string title, string? source)
    {
        if (source == null)
            return title;
        var suffix = " - " + source;
        return title.EndsWith(suffix, StringComparison.Ordinal) && title.Length > suffix.Length
            ? title[..^suffix.Length].TrimEnd()
            : title;
    }

    /// <summary>RSS dates are RFC 1123, e.g. <c>Mon, 30 Nov 2026 14:05:00 GMT</c>.</summary>
    private static DateTimeOffset? ParseDate(string? value) =>
        value != null && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date)
            ? date
            : null;
}

public static class GoogleNewsServiceCollectionExtensions
{
    public static IServiceCollection AddGoogleNews(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<GoogleNewsOptions>(configuration.GetSection(GoogleNewsOptions.SectionName));
        services.AddMemoryCache();
        services.AddHttpClient<IGoogleNewsService, GoogleNewsService>((sp, http) =>
            {
                var options = sp.GetRequiredService<IOptions<GoogleNewsOptions>>().Value;
                http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
                // Google refuses some requests without a user agent.
                http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; MarketDataLambda/1.0)");
                http.DefaultRequestHeaders.Accept.ParseAdd("application/rss+xml, application/xml;q=0.9, */*;q=0.1");
            })
            // Section feeds answer with a redirect to a /rss/topics/... URL; follow it (this is the default, made explicit).
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = true, MaxAutomaticRedirections = 5 });
        return services;
    }
}
