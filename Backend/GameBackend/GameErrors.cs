/// <summary>
/// Player-facing errors the client acts on (retry, reload, drop the item...). Each one has a stable
/// code that <see cref="ApiError"/> sends next to the Vietnamese text ("code" in the JSON), so the
/// client decides on the code and the wording can change freely. Return these constants instead of
/// writing the text again: the code is looked up from the message.
/// </summary>
public static class GameErrors
{
    public const string BagFull = "Túi đồ đã đầy.";
    public const string StateChanged = "Dữ liệu vừa thay đổi, hãy thử lại.";
    public const string AlreadyProcessed = "Yêu cầu này đã được xử lý.";
    public const string PositionNotSynced = "Vị trí người chơi chưa đồng bộ.";
    public const string VegetationChanged = "Cây cỏ ở đây đã thay đổi. Hãy vào lại bản đồ.";
    public const string FishCatchInvalid = "Mẻ cá không hợp lệ hoặc đã hết hạn.";
    public const string ResourceClaimInvalid = "Không nhặt được vật phẩm này.";
    public const string ResourceCollected = "Vật phẩm này đã được nhặt rồi.";
    public const string DailyResourceLimit = "Bạn đã nhặt đủ tài nguyên hôm nay.";
    public const string MineFloorLimit = "Bạn đã khai thác quá nhiều tầng mỏ hôm nay.";
    public const string MineGemLimit = "Bạn đã nhặt đủ đá quý hôm nay.";
    public const string FarmerExists = "Tài khoản này đã có nông dân.";
    public const string JojaNotEnoughMoney = "Bạn không đủ 5.000g.";
    public const string ToolNotReady = "Công cụ của bạn chưa xong.";
    public const string InvalidRequest = "Yêu cầu không hợp lệ.";

    /// <summary>The codes, as the client's ApiErrorCodes names them.</summary>
    public static class Codes
    {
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
        public const string InvalidRequest = "invalid_request";
    }

    private static readonly Dictionary<string, string> CodeByMessage = new(StringComparer.Ordinal)
    {
        [BagFull] = Codes.BagFull,
        [StateChanged] = Codes.StateChanged,
        [AlreadyProcessed] = Codes.AlreadyProcessed,
        [PositionNotSynced] = Codes.PositionNotSynced,
        [VegetationChanged] = Codes.VegetationChanged,
        [FishCatchInvalid] = Codes.FishCatchInvalid,
        [ResourceClaimInvalid] = Codes.ResourceClaimInvalid,
        [ResourceCollected] = Codes.ResourceCollected,
        [DailyResourceLimit] = Codes.DailyResourceLimit,
        [MineFloorLimit] = Codes.MineFloorLimit,
        [MineGemLimit] = Codes.MineGemLimit,
        [FarmerExists] = Codes.FarmerExists,
        [FarmerNames.TakenMessage] = Codes.FarmerNameTaken,
        [JojaNotEnoughMoney] = Codes.NotEnoughMoney,
        [ToolNotReady] = Codes.ToolNotReady,
        [InvalidRequest] = Codes.InvalidRequest,
    };

    /// <summary>The code of a message from this class, or null for a message the client only shows.</summary>
    public static string? CodeOf(string? message) =>
        message != null && CodeByMessage.TryGetValue(message, out var code) ? code : null;
}
