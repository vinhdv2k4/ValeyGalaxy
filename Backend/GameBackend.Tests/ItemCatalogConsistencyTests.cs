using System.Text.RegularExpressions;

public sealed class ItemCatalogConsistencyTests
{
    [Fact]
    public void EveryUnityItemAssetMatchesAServerItemAndStackLimit()
    {
        var root = FindProjectRoot();
        var catalog = System.Text.Json.JsonSerializer.Deserialize<CatalogFile>(
            File.ReadAllText(Path.Combine(root, "Backend", "GameBackend", "item-catalog.json")),
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.NotNull(catalog.Items);
        var server = catalog.Items!.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var assets = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var path in Directory.GetFiles(Path.Combine(root, "Assets", "Resources", "OnlineItems"), "*.asset"))
        {
            var yaml = File.ReadAllText(path);
            var id = Regex.Match(yaml, @"(?m)^  itemId: (.+)$").Groups[1].Value.Trim();
            var max = Regex.Match(yaml, @"(?m)^  maxStackSize: (\d+)\r?$").Groups[1].Value;
            Assert.False(string.IsNullOrEmpty(id), path);
            Assert.True(int.TryParse(max, out var stack), path);
            Assert.True(assets.TryAdd(id, stack), $"Duplicate Unity item ID: {id}");
        }

        // The client builds most items from their id at runtime (OnlineItemCatalog.Resolve); the
        // hand-made assets that remain must still be items the server knows, with the same stack.
        Assert.NotEmpty(assets);
        foreach (var (id, stack) in assets)
        {
            Assert.True(server.TryGetValue(id, out var definition), $"Unity item {id} is missing on the server.");
            Assert.True(definition!.MaxStack == stack, $"{id}: server stacks {definition.MaxStack}, Unity {stack}.");
        }
    }

    private static string FindProjectRoot()
    {
        // Walk up from the test binaries, then from this source file (builds may use -o elsewhere).
        foreach (string start in new[] { AppContext.BaseDirectory, SourceDirectory() })
        for (var directory = new DirectoryInfo(start); directory != null; directory = directory.Parent)
            if (Directory.Exists(Path.Combine(directory.FullName, "Assets", "Resources", "OnlineItems")))
                return directory.FullName;
        throw new DirectoryNotFoundException("Unity project root not found.");
    }

    private static string SourceDirectory([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
        Path.GetDirectoryName(path) ?? AppContext.BaseDirectory;

    private sealed record CatalogFile(ItemDefinition[]? Items);
}
