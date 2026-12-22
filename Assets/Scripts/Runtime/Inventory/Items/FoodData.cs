using System.Collections.Generic;

/// <summary>
/// Data/ObjectInformation fields 6 to 8 of the foods: "drink", the buff and its minutes, by object index.
/// The export in Assets/Content has no such fields, so the values are the 1.5 ones as known (see PARITY.md 24).
/// Edibility comes with the server's catalog.
/// </summary>
internal static class FoodData
{
    // Joja Cola, the milks, coffee and tea, the kegs' drinks, the tonics and elixirs, Piña Colada, Ginger Ale.
    private static readonly HashSet<int> Drinks = new()
        { 167, 184, 186, 253, 303, 346, 348, 349, 350, 351, 395, 436, 438, 459, 614, 772, 773, 873, 903 };

    private static readonly Dictionary<int, (FoodBuffModifiers Buff, int Minutes)> Buffs = new()
    {
        [201] = (new() { farming = 2, maxStamina = 50 }, 600),               // Complete Breakfast
        [204] = (new() { luck = 3 }, 960),                                   // Lucky Lunch
        [207] = (new() { maxStamina = 30, magneticRadius = 32 }, 600),       // Bean Hotpot
        [210] = (new() { farming = 1 }, 480),                                // Hashbrowns
        [211] = (new() { foraging = 2 }, 960),                               // Pancakes
        [213] = (new() { fishing = 2 }, 600),                                // Fish Taco
        [214] = (new() { magneticRadius = 64 }, 600),                        // Crispy Bass
        [215] = (new() { farming = 2, speed = 1 }, 600),                     // Pepper Poppers
        [218] = (new() { farming = 2, maxStamina = 30 }, 600),               // Tom Kha Soup
        [219] = (new() { fishing = 1 }, 400),                                // Trout Soup
        [225] = (new() { luck = 1 }, 600),                                   // Fried Eel
        [226] = (new() { luck = 1, speed = 1 }, 600),                        // Spicy Eel
        [230] = (new() { maxStamina = 50 }, 300),                            // Red Plate
        [231] = (new() { mining = 1, defense = 3 }, 400),                    // Eggplant Parmesan
        [235] = (new() { foraging = 2, defense = 2 }, 660),                  // Autumn's Bounty
        [236] = (new() { luck = 2, defense = 2 }, 660),                      // Pumpkin Soup
        [237] = (new() { maxStamina = 40, speed = 1 }, 300),                 // Super Meal
        [238] = (new() { mining = 2 }, 300),                                 // Cranberry Sauce
        [239] = (new() { defense = 2 }, 480),                                // Stuffing
        [240] = (new() { farming = 3 }, 480),                                // Farmer's Lunch
        [241] = (new() { foraging = 3 }, 480),                               // Survival Burger
        [242] = (new() { fishing = 3 }, 480),                                // Dish O' The Sea
        [243] = (new() { mining = 3, magneticRadius = 32 }, 480),            // Miner's Treat
        [244] = (new() { attack = 3 }, 480),                                 // Roots Platter
        [253] = (new() { speed = 1 }, 360),                                  // Triple Shot Espresso
        [265] = (new() { fishing = 4 }, 300),                                // Seafoam Pudding
        [279] = (new() { mining = 2, luck = 5, speed = 1, defense = 5, attack = 5 }, 720), // Magic Rock Candy
        [395] = (new() { speed = 1 }, 120),                                  // Coffee
        [614] = (new() { maxStamina = 30 }, 360),                            // Green Tea
        [727] = (new() { fishing = 1 }, 1440),                               // Chowder
        [728] = (new() { fishing = 3 }, 1440),                               // Fish Stew
        [729] = (new() { fishing = 2 }, 1440),                               // Escargot
        [730] = (new() { fishing = 3, maxStamina = 50 }, 1440),              // Lobster Bisque
        [731] = (new() { farming = 1, fishing = 1, mining = 1 }, 1440),      // Maple Bar
        [732] = (new() { speed = 1, defense = 1 }, 1440),                    // Crab Cakes
        [733] = (new() { fishing = 1, luck = 1 }, 860),                      // Shrimp Cocktail
        [903] = (new() { luck = 1 }, 300),                                   // Ginger Ale
        [904] = (new() { mining = 1, luck = 1, defense = 1 }, 430),          // Banana Pudding
        [905] = (new() { defense = 3 }, 430),                                // Mango Sticky Rice
        [907] = (new() { foraging = 4 }, 430),                               // Tropical Curry
        [921] = (new() { mining = 1 }, 400),                                 // Squid Ink Ravioli
    };

    /// <summary>Object.Edibility of what cannot be eaten at all.</summary>
    internal const int NotFood = -300;

    // Edibility below or at zero (sap, a red mushroom, a void egg...), which the server's catalog gives as 0.
    private static readonly Dictionary<int, int> Unhealthy = new()
    {
        [18] = 0, [92] = -1, [128] = -40, [154] = -10, [165] = -50, [283] = -15, [305] = -15, [308] = -30, [402] = 0,
        [418] = 0, [420] = -20, [803] = -2
    };

    internal static int UnhealthyEdibility(int index) => Unhealthy.TryGetValue(index, out int known) ? known : NotFood;

    internal static bool IsDrink(int index) => Drinks.Contains(index);

    internal static (FoodBuffModifiers Modifiers, int Minutes) BuffOf(int index) =>
        Buffs.TryGetValue(index, out var buff) ? buff : (null, 0);
}
