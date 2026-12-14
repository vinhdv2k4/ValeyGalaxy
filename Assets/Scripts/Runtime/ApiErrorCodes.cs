using System.Runtime.CompilerServices;

/// <summary>
/// Stable codes of the errors the game acts on (retry, reload, drop the item...). The server sends
/// one next to its Vietnamese text ("code" in its error reply, Backend GameErrors.Codes); the
/// client's own failures (no connection, not signed in...) are tagged here. Decide with
/// <see cref="Is"/>, never on the wording, which may change.
/// </summary>
public static class ApiErrorCodes
{
    // Sent by the server (same names as GameErrors.Codes).
    public const string BagFull = "bag_full";
    public const string StateChanged = "state_changed";
    public const string AlreadyProcessed = "already_processed";
    public const string PositionNotSynced = "position_not_synced";
    public const string VegetationChanged = "vegetation_changed";
    public const string FishCatchInvalid = "fish_catch_invalid";
    public const string ResourceClaimInvalid = "resource_claim_invalid";
    public const string ResourceCollected = "resource_collected";
    public const string DailyResourceLimit = "daily_resource_limit";
    public const string MineFloorLimit = "mine_floor_limit";
    public const string MineGemLimit = "mine_gem_limit";
    public const string FarmerExists = "farmer_exists";
    public const string FarmerNameTaken = "farmer_name_taken";
    public const string NotEnoughMoney = "not_enough_money";
    public const string ToolNotReady = "tool_not_ready";

    // The client's own failures.
    public const string Offline = "offline";
    public const string SessionExpired = "session_expired";
    public const string NotSignedIn = "not_signed_in";
    /// <summary>The request was refused before it was sent (missing item, attempt...).</summary>
    public const string InvalidRequest = "invalid_request";

    // Keyed by the message instance, so the code travels with the very string the callbacks pass
    // on, and two errors with the same wording never share a code by accident.
    private static readonly ConditionalWeakTable<string, string> codes = new ConditionalWeakTable<string, string>();

    /// <summary>The message as a fresh string that carries <paramref name="code"/>; unchanged when either is empty.</summary>
    public static string Tag(string message, string code)
    {
        if (string.IsNullOrEmpty(message) || string.IsNullOrEmpty(code)) return message;
        string tagged = new string(message.ToCharArray());
        codes.Add(tagged, code);
        return tagged;
    }

    /// <summary>The code an error carries, or null for a message that is only shown.</summary>
    public static string Of(string error) =>
        error != null && codes.TryGetValue(error, out string code) ? code : null;

    public static bool Is(string error, string code) => code != null && Of(error) == code;
}
