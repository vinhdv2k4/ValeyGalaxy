public interface IItemCatalog
{
    bool TryGet(string id, out ItemDefinition item);
    bool TryGetByHash(string hash, out ItemDefinition item);
    bool TryGetTool(string id, out ToolDefinition tool);
    /// <summary>
    /// The item for a Data/ObjectInformation index: the named catalog item when there is one
    /// (388 is "wood"), otherwise "object_N".
    /// </summary>
    bool TryGetObject(int index, out ItemDefinition item);
    IReadOnlyCollection<ItemDefinition> All { get; }
    IReadOnlyCollection<ToolDefinition> AllTools { get; }
}

public sealed record ItemDefinition(string Id, int MaxStack, int BuyPrice, int SellPrice)
{
    public string Name { get; init; } = "";
    public string Category { get; init; } = "General";
    public bool IsTool { get; init; } = false;
    public string LookupHash { get; init; } = "";
    public int Edibility { get; init; }
    public bool IsDrink { get; init; }
    /// <summary>Data/ObjectInformation index for named objects ("parsnip" is 24), or -1.</summary>
    public int ObjectIndex { get; init; } = -1;
    /// <summary>Data/ObjectInformation category number (-75 vegetable, -4 fish, ...), 0 when not an object.</summary>
    public int ObjectCategory => GameObjectData.IndexOf(this) is int index && index >= 0 &&
        GameObjectData.TryGet(index, out var info) ? info.Category : 0;
    internal bool? ShippingAllowed { get; init; }
    /// <summary>Object.canBeShipped (ShippingRules); things only our catalog knows go by their category.</summary>
    public bool CanShip => !IsTool && Category is not ("Special" or "Keepsake") &&
        (ShippingRules.CanShip(Id) ?? CanShipByCategory);
    private bool CanShipByCategory => (ShippingAllowed ?? SellPrice > 0) &&
        Category is ("Resource" or "Crop" or "Seeds" or "Object" or "Fish" or "Egg" or "Milk" or "AnimalProduct" or
            "Vegetable" or "Fruit" or "Artisan" or "Mineral");
}

public sealed record ToolDefinition(
    string Id,
    string Name,
    string ActionKind,
    int PowerTier,
    int EnergyCost
);
