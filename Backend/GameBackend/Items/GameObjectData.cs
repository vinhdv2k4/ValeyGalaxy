using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// What the game's Data/ObjectInformation says about an object that the rules need: category,
/// type ("Arch" for artifacts), edibility, price and the context tags gift tastes mention
/// (object-gift-data.json, keyed by object index).
/// </summary>
public sealed record GameObjectInfo(
    [property: JsonPropertyName("c")] int Category,
    [property: JsonPropertyName("t")] string Type,
    [property: JsonPropertyName("e")] int Edibility,
    [property: JsonPropertyName("p")] int Price,
    [property: JsonPropertyName("g")] string[] Tags)
{
    public bool IsArtifact => Type.Contains("Arch", StringComparison.Ordinal);
}

public static class GameObjectData
{
    private static readonly Lazy<Dictionary<string, GameObjectInfo>> Objects = new(() =>
    {
        string path = Path.Combine(AppContext.BaseDirectory, "object-gift-data.json");
        return File.Exists(path)
            ? JsonSerializer.Deserialize<Dictionary<string, GameObjectInfo>>(File.ReadAllText(path)) ?? new()
            : new();
    });

    /// <summary>Every known object by index.</summary>
    public static IReadOnlyDictionary<string, GameObjectInfo> All => Objects.Value;

    public static bool TryGet(string objectIndex, out GameObjectInfo info) =>
        Objects.Value.TryGetValue(objectIndex, out info!);

    public static bool TryGet(int objectIndex, out GameObjectInfo info) =>
        TryGet(objectIndex.ToString(System.Globalization.CultureInfo.InvariantCulture), out info);

    /// <summary>The object index behind a catalog item ("object_96", or a named item's index).</summary>
    public static int IndexOf(ItemDefinition item)
    {
        if (item.ObjectIndex >= 0) return item.ObjectIndex;
        string id = item.Id.Split('@')[0].Split('#')[0];
        return id.StartsWith("object_", StringComparison.Ordinal) && int.TryParse(id[7..], out int index) ? index : -1;
    }

    /// <summary>
    /// Game1.pressActionButton: anything whose edibility is not -300 is eaten, also what makes the farmer
    /// sick (the catalog keeps 0 for those, see JsonItemCatalog.ApplyEdibility).
    /// </summary>
    public static bool CanBeEaten(ItemDefinition item) => item.Edibility > 0 ||
        TryGet(NpcGiftTastes.ObjectIndexOf(item), out var info) && info.Edibility != -300;

    public static bool IsArtifact(ItemDefinition item) =>
        IndexOf(item) is int index && index >= 0 && TryGet(index, out var info) && info.IsArtifact;
}
