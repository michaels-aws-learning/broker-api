using System.Text.Json.Serialization;

namespace MarketDataLambda.News;

/// <summary>Response of <c>GET /api/v1/news/google</c>: one entry per requested symbol, in request order.</summary>
public sealed record GoogleNewsResponse(
    [property: JsonPropertyName("news")] IReadOnlyList<SymbolNews> News);

/// <summary>Response of the top stories and section endpoints.</summary>
/// <param name="Feed">Which feed: <c>top</c>, or the section in lower case (e.g. <c>business</c>).</param>
public sealed record NewsFeedResponse(
    [property: JsonPropertyName("feed")] string Feed,
    [property: JsonPropertyName("articles")] IReadOnlyList<NewsArticle> Articles);

/// <summary>News for one symbol. When its feed could not be fetched, <see cref="Articles"/> is empty and <see cref="Error"/> is set.</summary>
/// <param name="Query">The search text sent to Google News for this symbol.</param>
public sealed record SymbolNews(
    [property: JsonPropertyName("symbol")] string Symbol,
    [property: JsonPropertyName("query")] string Query,
    [property: JsonPropertyName("articles")] IReadOnlyList<NewsArticle> Articles,
    [property: JsonPropertyName("error")] string? Error = null);

/// <summary>One article from the Google News RSS feed.</summary>
/// <param name="Title">Headline, without the " - Publisher" suffix Google appends.</param>
/// <param name="Url">Google News link; it redirects to the publisher's article.</param>
/// <param name="Source">Publisher name.</param>
/// <param name="SourceUrl">Publisher's home page.</param>
/// <param name="PublishedAt">Publication time (UTC).</param>
/// <param name="Id">Google's stable article id (the RSS guid), for de-duplicating across symbols.</param>
public sealed record NewsArticle(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("source")] string? Source,
    [property: JsonPropertyName("source_url")] string? SourceUrl,
    [property: JsonPropertyName("published_at")] DateTimeOffset? PublishedAt,
    [property: JsonPropertyName("id")] string? Id);
