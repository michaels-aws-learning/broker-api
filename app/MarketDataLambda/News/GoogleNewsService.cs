using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace MarketDataLambda.News;

public interface IGoogleNewsService
{
    /// <summary>
    /// News for each symbol (fetched in parallel), newest first, at most <paramref name="limit"/> per symbol.
    /// A symbol whose feed fails gets an empty list and an <see cref="SymbolNews.Error"/>; the others are unaffected.
    /// </summary>
    Task<IReadOnlyList<SymbolNews>> GetForSymbolsAsync(IReadOnlyList<string> symbols, int limit, CancellationToken ct);
}

/// <summary>
/// Reads the Google News RSS search feed (<c>https://news.google.com/rss/search?q=...&amp;hl=en-US&amp;gl=US&amp;ceid=US:en</c>)
/// and turns its items into <see cref="NewsArticle"/>s. Feeds are cached per symbol for <see cref="GoogleNewsOptions.CacheMinutes"/>.
/// </summary>
public sealed class GoogleNewsService : IGoogleNewsService
{
    public const string FeedUnavailable = "Google News is unavailable for this symbol right now.";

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

    public async Task<IReadOnlyList<SymbolNews>> GetForSymbolsAsync(IReadOnlyList<string> symbols, int limit, CancellationToken ct)
        => await Task.WhenAll(symbols.Select(symbol => GetForSymbolAsync(symbol, limit, ct)));

    private async Task<SymbolNews> GetForSymbolAsync(string symbol, int limit, CancellationToken ct)
    {
        var query = string.Format(CultureInfo.InvariantCulture, _options.QueryFormat, symbol);
        try
        {
            var articles = await GetFeedAsync(query, ct);
            return new SymbolNews(symbol, query, articles.Take(limit).ToList());
        }
        catch (Exception ex) when (ex is HttpRequestException or XmlException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Google News feed for {Symbol} failed: {ExceptionType} {ExceptionMessage}",
                symbol, ex.GetType().Name, ex.Message);
            return new SymbolNews(symbol, query, [], FeedUnavailable);
        }
    }

    /// <summary>All articles for <paramref name="query"/>, newest first. Only successful fetches are cached.</summary>
    private async Task<IReadOnlyList<NewsArticle>> GetFeedAsync(string query, CancellationToken ct)
    {
        var url = BuildUrl(query);
        if (_options.CacheMinutes > 0 && _cache.TryGetValue(url, out IReadOnlyList<NewsArticle>? cached) && cached != null)
            return cached;

        using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Google News returned {(int)response.StatusCode}.", null, response.StatusCode);

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var articles = await ParseRssAsync(stream, ct);

        if (_options.CacheMinutes > 0)
            _cache.Set(url, articles, TimeSpan.FromMinutes(_options.CacheMinutes));
        return articles;
    }

    internal string BuildUrl(string query) =>
        $"{_options.BaseUrl.TrimEnd('?', '/')}?q={Uri.EscapeDataString(query)}" +
        $"&hl={Uri.EscapeDataString(_options.Language)}&gl={Uri.EscapeDataString(_options.Country)}" +
        $"&ceid={Uri.EscapeDataString(_options.Edition)}";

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
        });
        return services;
    }
}
