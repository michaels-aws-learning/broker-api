using MongoDB.Bson;

namespace AssetSyncLambda.Sync;

public enum AssetChangeKind
{
    Added,
    Updated,
}

/// <summary>One field that differs between the stored asset and Alpaca's. Null means the field is absent on that side.</summary>
public sealed record FieldChange(string Field, BsonValue? Before, BsonValue? After);

/// <summary>An asset to insert (<see cref="AssetChangeKind.Added"/>) or replace (<see cref="AssetChangeKind.Updated"/>).</summary>
/// <param name="Document">The full document to write: Alpaca's fields plus the sync timestamps.</param>
/// <param name="ExistingMongoId">The stored document's <c>_id</c>, for updates.</param>
/// <param name="Changes">What changed, for updates; empty for inserts.</param>
public sealed record AssetChange(
    AssetChangeKind Kind, BsonDocument Document, BsonValue? ExistingMongoId, IReadOnlyList<FieldChange> Changes)
{
    public string AssetId => Document[AssetFields.Id].AsString;
    public string? Symbol => AssetDiff.GetString(Document, AssetFields.Symbol);
}

public sealed record AssetSyncPlan(
    IReadOnlyList<AssetChange> Changes, int Unchanged, int DuplicateIncoming, int DuplicateStored);

/// <summary>Decides, per Alpaca asset, whether to insert it, update the stored copy, or leave it alone.</summary>
public static class AssetDiff
{
    /// <summary>
    /// Matches Alpaca assets to stored ones by the Alpaca asset <c>id</c>.
    /// <list type="bullet">
    /// <item>Not stored: insert, with <c>created_at</c> and <c>updated_at</c> set to <paramref name="now"/>.</item>
    /// <item>Stored, and any Alpaca field differs, was added or was removed: replace, keeping <c>created_at</c>.</item>
    /// <item>Otherwise: unchanged, nothing is written.</item>
    /// </list>
    /// Stored assets that Alpaca no longer returns are left as they are.
    /// </summary>
    public static AssetSyncPlan Plan(IEnumerable<BsonDocument> incoming, IEnumerable<BsonDocument> stored, DateTime now)
    {
        var storedById = new Dictionary<string, BsonDocument>(StringComparer.Ordinal);
        var duplicateStored = 0;
        foreach (var doc in stored)
        {
            var id = GetString(doc, AssetFields.Id);
            if (id != null && !storedById.TryAdd(id, doc))
                duplicateStored++;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var changes = new List<AssetChange>();
        var unchanged = 0;
        var duplicateIncoming = 0;
        var timestamp = new BsonDateTime(DateTime.SpecifyKind(now, DateTimeKind.Utc));

        foreach (var asset in incoming)
        {
            var id = GetString(asset, AssetFields.Id);
            if (id == null)
                continue;
            if (!seen.Add(id))
            {
                duplicateIncoming++;
                continue;
            }

            if (!storedById.TryGetValue(id, out var existing))
            {
                changes.Add(new AssetChange(AssetChangeKind.Added, WithTimestamps(asset, timestamp, timestamp), null, []));
                continue;
            }

            var fieldChanges = Compare(existing, asset);
            if (fieldChanges.Count == 0)
            {
                unchanged++;
                continue;
            }

            var createdAt = existing.TryGetValue(AssetFields.CreatedAt, out var c) && !c.IsBsonNull ? c : timestamp;
            changes.Add(new AssetChange(
                AssetChangeKind.Updated, WithTimestamps(asset, createdAt, timestamp), existing[AssetFields.MongoId], fieldChanges));
        }

        return new AssetSyncPlan(changes, unchanged, duplicateIncoming, duplicateStored);
    }

    /// <summary>The Alpaca fields that differ between <paramref name="stored"/> and <paramref name="incoming"/>, in Alpaca's field order.</summary>
    public static IReadOnlyList<FieldChange> Compare(BsonDocument stored, BsonDocument incoming)
    {
        var changes = new List<FieldChange>();

        foreach (var field in incoming)
        {
            if (AssetFields.NotFromAlpaca.Contains(field.Name))
                continue;
            if (!stored.TryGetValue(field.Name, out var before))
                changes.Add(new FieldChange(field.Name, null, field.Value));
            else if (!before.Equals(field.Value))
                changes.Add(new FieldChange(field.Name, before, field.Value));
        }

        foreach (var field in stored)
        {
            if (!AssetFields.NotFromAlpaca.Contains(field.Name) && !incoming.Contains(field.Name))
                changes.Add(new FieldChange(field.Name, field.Value, null));
        }

        return changes;
    }

    internal static string? GetString(BsonDocument doc, string field) =>
        doc.TryGetValue(field, out var value) && value.IsString && !string.IsNullOrWhiteSpace(value.AsString)
            ? value.AsString
            : null;

    // A copy, so the Alpaca document passed in is never modified.
    private static BsonDocument WithTimestamps(BsonDocument asset, BsonValue createdAt, BsonValue updatedAt)
    {
        var doc = asset.DeepClone().AsBsonDocument;
        doc.Remove(AssetFields.MongoId);
        doc.Set(AssetFields.CreatedAt, createdAt);
        doc.Set(AssetFields.UpdatedAt, updatedAt);
        return doc;
    }
}
