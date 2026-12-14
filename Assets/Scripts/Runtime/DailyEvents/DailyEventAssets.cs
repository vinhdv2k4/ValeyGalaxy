using System;
using DailyEvents;
using Newtonsoft.Json;
using UnityEngine;

internal static class DailyEventAssets
{
    private static readonly Lazy<DailyEventCalendar> Source = new(() =>
    {
        var asset = Resources.Load<TextAsset>("DailyEvents/Calendar");
        if (asset == null) throw new InvalidOperationException("Missing DailyEvents/Calendar.");
        return new DailyEventCalendar(JsonConvert.DeserializeObject<DailyEventFile>(asset.text));
    });

    internal static DailyEventCalendar Calendar => Source.Value;

    /// <summary>The Data/Crops entry that gives <paramref name="harvestItemId"/> (Mixed Seeds' crops).</summary>
    internal static DailyEventCrop CropForHarvest(string harvestItemId) =>
        string.IsNullOrEmpty(harvestItemId) ? null : Calendar.FindCropByHarvest(harvestItemId);

    /// <summary>
    /// The starter crops are assets made before Data/Crops was in the calendar: give them its
    /// trellis, scythe and tint fields too.
    /// </summary>
    internal static void Complete(CropDefinition definition, string harvestItemId)
    {
        var crop = definition == null ? null : CropForHarvest(harvestItemId);
        if (crop == null) return;
        definition.raised = crop.raised;
        definition.requiresScythe = crop.method == 1;
    }

    internal static ItemData CreateSeed(string id, Func<string, ItemData> resolve)
    {
        var crop = Calendar.FindCrop(id);
        if (crop == null) return null;
        var objectAtlas = Resources.Load<Texture2D>("Maps/springobjects");
        var template = Resources.Load<ItemData>("OnlineItems/Item_CauliflowerSeeds");
        var seed = ScriptableObject.CreateInstance<ItemData>();
        // A Coffee Bean is its own seed and harvest: resolving the harvest would come back here.
        var harvest = crop.harvest == id ? seed : resolve(crop.harvest);
        // Some calendar crops (strawberry, festival seeds) carry no names: keep the item's own.
        if (harvest != null && !string.IsNullOrEmpty(crop.name)) harvest.displayName = crop.name;
        var definition = ScriptableObject.CreateInstance<CropDefinition>();
        definition.harvestItem = harvest;
        definition.cropAtlas = template?.cropDefinition?.cropAtlas;
        definition.objectAtlas = objectAtlas;
        definition.harvestObjectIndex = crop.harvestIcon;
        definition.spriteRow = crop.row;
        definition.phaseDays = crop.phases;
        definition.regrowDays = crop.regrow;
        definition.requiresScythe = crop.method == 1;
        definition.raised = crop.raised;
        definition.minHarvest = crop.minHarvest;
        definition.maxHarvest = crop.maxHarvest;
        definition.extraCropChance = (float)crop.extraChance;
        int tints = (crop.tints?.Length ?? 0) / 3;
        definition.tintColors = new Color32[tints];
        for (int i = 0; i < tints; i++)
            definition.tintColors[i] = new Color32((byte)crop.tints[i * 3], (byte)crop.tints[i * 3 + 1],
                (byte)crop.tints[i * 3 + 2], 255);

        seed.itemId = id;
        seed.displayName = !string.IsNullOrEmpty(crop.seedName) ? crop.seedName
            : ItemNames.Get(id) ?? id.Replace('_', ' ');
        seed.kind = PlayerItemKind.Seeds;
        seed.icon = ItemData.CreateAtlasSprite(objectAtlas, crop.seedIcon);
        seed.cropDefinition = definition;
        return seed;
    }
}
