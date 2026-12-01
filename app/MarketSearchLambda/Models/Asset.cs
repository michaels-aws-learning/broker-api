using System.Text.Json.Serialization;
using MongoDB.Bson.Serialization.Attributes;

namespace MarketSearchLambda.Models;

/// <summary>
/// One record in the AssetList collection: an Alpaca asset (same field names as Alpaca's <c>GET /v1/assets</c>),
/// returned to clients in that same shape. Mongo's <c>_id</c> and any other stored fields are ignored.
/// </summary>
[BsonIgnoreExtraElements]
public sealed class Asset
{
    // Not named "Id": the driver would map that to Mongo's _id.
    [BsonElement("id"), JsonPropertyName("id")]
    public string? AssetId { get; set; }

    [BsonElement("class"), JsonPropertyName("class")]
    public string? AssetClass { get; set; }

    [BsonElement("exchange"), JsonPropertyName("exchange")]
    public string? Exchange { get; set; }

    [BsonElement("symbol"), JsonPropertyName("symbol")]
    public string? Symbol { get; set; }

    [BsonElement("name"), JsonPropertyName("name")]
    public string? Name { get; set; }

    [BsonElement("status"), JsonPropertyName("status")]
    public string? Status { get; set; }

    [BsonElement("tradable"), JsonPropertyName("tradable")]
    public bool? Tradable { get; set; }

    [BsonElement("marginable"), JsonPropertyName("marginable")]
    public bool? Marginable { get; set; }

    [BsonElement("shortable"), JsonPropertyName("shortable")]
    public bool? Shortable { get; set; }

    /// <summary><c>easy_to_borrow</c> or <c>hard_to_borrow</c>. US equities only; absent for other classes.</summary>
    [BsonElement("borrow_status"), JsonPropertyName("borrow_status")]
    public string? BorrowStatus { get; set; }

    [BsonElement("fractionable"), JsonPropertyName("fractionable")]
    public bool? Fractionable { get; set; }

    [BsonElement("attributes"), JsonPropertyName("attributes")]
    public List<string>? Attributes { get; set; }
}
