namespace MarketDataLambda.News;

/// <summary>Google News RSS search settings, bound from the "GoogleNews" configuration section.</summary>
public sealed class GoogleNewsOptions
{
    public const string SectionName = "GoogleNews";

    /// <summary>
    /// Google News RSS root. Feeds are <c>{BaseUrl}</c> (top stories), <c>{BaseUrl}/search</c> and
    /// <c>{BaseUrl}/headlines/section/topic/{TOPIC}</c>.
    /// </summary>
    public string BaseUrl { get; set; } = "https://news.google.com/rss";

    /// <summary>
    /// Search text for a symbol; <c>{0}</c> is the upper-case symbol. A bare symbol like <c>F</c> or <c>T</c> matches
    /// unrelated stories, so the default adds "stock".
    /// </summary>
    public string QueryFormat { get; set; } = "{0} stock";

    /// <summary>Interface language (<c>hl</c>).</summary>
    public string Language { get; set; } = "en-US";

    /// <summary>Country edition (<c>gl</c>).</summary>
    public string Country { get; set; } = "US";

    /// <summary>Edition id (<c>ceid</c>), country:language.</summary>
    public string Edition { get; set; } = "US:en";

    public int TimeoutSeconds { get; set; } = 10;

    /// <summary>
    /// How long a symbol's feed is reused within a Lambda container. Keeps repeat requests fast and avoids
    /// hammering Google, which throttles frequent callers. 0 disables caching.
    /// </summary>
    public int CacheMinutes { get; set; } = 5;
}
