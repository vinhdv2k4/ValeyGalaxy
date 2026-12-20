/// <summary>
/// CraftingRecipe's ingredients against inventory stacks: an ingredient is an object index, a category
/// (-4 fish, -5 egg, -6 milk) or -777 for the four wild seeds, in any quality.
/// </summary>
public static class RecipeIngredients
{
    public static string BaseId(string itemId)
    {
        int split = itemId.LastIndexOf('@');
        return split > 0 ? itemId[..split] : itemId;
    }

    public static int Quality(string itemId)
    {
        int split = itemId.LastIndexOf('@');
        return split > 0 && int.TryParse(itemId.AsSpan(split + 1), out int quality) ? quality : 0;
    }

    /// <summary>
    /// CraftingRecipe.getItemCount: parentSheetIndex, Category or isCraftingWildSeeds. Big craftables, furniture,
    /// tools and rings are no ingredients (they have no object index here).
    /// </summary>
    public static bool Matches(int ingredient, string itemId)
    {
        int index = ShippingRules.IndexOf(itemId);
        if (index < 0) return false;
        bool known = GameObjectData.TryGet(index, out var info);
        if (known && info.Type == "Ring") return false;
        if (ingredient >= 0) return index == ingredient;
        return ingredient == -777 ? index is >= 495 and <= 498 : known && info.Category == ingredient;
    }

    /// <summary>CraftingRecipe.doesFarmerHaveIngredientsInInventory: the bag and the containers together.</summary>
    public static bool Has(List<StackEntry> bag, IReadOnlyList<List<StackEntry>> containers,
        IReadOnlyList<(int Item, int Count)> ingredients) =>
        ingredients.All(entry => containers.Append(bag).Sum(stacks =>
            stacks.Where(stack => Matches(entry.Item, stack.ItemId)).Sum(stack => (long)stack.Amount)) >= entry.Count);

    /// <summary>
    /// CraftingRecipe.consumeIngredients: the last ingredient first; the bag from its last slot back, then each
    /// container the same way. A container that lost a stack closes the gap (clearNulls). False when short.
    /// </summary>
    public static bool Consume(List<StackEntry> bag, IReadOnlyList<List<StackEntry>> containers,
        IReadOnlyList<(int Item, int Count)> ingredients)
    {
        for (int i = ingredients.Count - 1; i >= 0; i--)
        {
            int remaining = ingredients[i].Count;
            Take(bag, ingredients[i].Item, ref remaining);
            foreach (var container in containers)
            {
                if (remaining <= 0) break;
                if (!Take(container, ingredients[i].Item, ref remaining)) continue;
                int slot = 0;
                foreach (var stack in container.OrderBy(stack => stack.Slot).ToList()) stack.Slot = slot++;
            }
            if (remaining > 0) return false;
        }
        return true;
    }

    /// <summary>True when a stack was used up.</summary>
    private static bool Take(List<StackEntry> stacks, int ingredient, ref int remaining)
    {
        bool emptied = false;
        foreach (var stack in stacks.Where(stack => stack.Amount > 0 && Matches(ingredient, stack.ItemId))
                     .OrderByDescending(stack => stack.Slot).ToList())
        {
            if (remaining <= 0) break;
            int taken = Math.Min(remaining, stack.Amount);
            stack.Amount -= taken;
            remaining -= taken;
            if (stack.Amount > 0) continue;
            stacks.Remove(stack);
            emptied = true;
        }
        return emptied;
    }
}
