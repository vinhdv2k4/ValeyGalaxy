using System.Text.Json;

/// <summary>
/// Maps a Data/ObjectInformation index ("388", "(O)388") to its catalog item id: the named item
/// listed in item-catalog.json's "objectIds" ("wood"), otherwise "object_388". The one place this
/// mapping lives, for the catalog and for game data loaded before any service exists.
/// </summary>
public static class ObjectItemIds
{
    private sealed record CatalogIds(Dictionary<string, string>? ObjectIds);

    private static readonly Lazy<Dictionary<string, string>> Named = new(() =>
    {
        string path = Path.Combine(AppContext.BaseDirectory, "item-catalog.json");
        var file = File.Exists(path)
            ? JsonSerializer.Deserialize<CatalogIds>(File.ReadAllText(path),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            : null;
        var byIndex = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (itemId, index) in file?.ObjectIds ?? new())
            byIndex.TryAdd(index, itemId);
        return byIndex;
    });

    public static string ForIndex(string index)
    {
        if (index.StartsWith("(O)", StringComparison.Ordinal)) index = index[3..];
        return Named.Value.TryGetValue(index, out string? named) ? named : "object_" + index;
    }

    public static string ForIndex(int index) =>
        ForIndex(index.ToString(System.Globalization.CultureInfo.InvariantCulture));
}
