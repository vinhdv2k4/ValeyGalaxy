/// <summary>
/// What the farmer finds for the first time (Farmer.foundArtifact, Utility.checkItemFirstInventoryAdd), told by what the
/// server's answer changed: the first artifact, lost book and geode are held up with their words, and every other book
/// is a message. The words are ours (Strings/StringsFromCSFiles is not in the content).
/// </summary>
internal static class FirstFinds
{
    private const string Geode = "object_535", Book = "object_102";

    internal static void Announce(OnlineGameSnapshot before, OnlineGameSnapshot after, OnlineGameState online)
    {
        if (before?.milestones == null || after?.milestones == null) return;
        if (after.lostBooksFound > before.lostBooksFound)
        {
            GameAudio.Play("newRecipe");
            const string text = "Bạn đã tìm thấy một cuốn sách thất lạc. Thư viện đã có thêm sách mới!";
            if (before.milestones.HasSeen("lostBookFound")) HudToast.ShowPlain(text);
            else HoldUp(online, Book, text);
        }
        else if (Count(before.artifactsFound) == 0 && before.lostBooksFound == 0 && Count(after.artifactsFound) > 0)
            HoldUp(online, "object_" + after.artifactsFound[0], "Bạn đã tìm thấy một cổ vật! Có lẽ bảo tàng trong thị trấn sẽ quan tâm đến nó.");
        if (Gained(before, after, "geodeFound"))
            HoldUp(online, Geode, "Bạn đã tìm thấy một khối geode! Không biết bên trong có gì? Thợ rèn trong thị trấn có thể mở nó ra.");
        // The end of Gunther's visit to the farm.
        if (Gained(before, after, "rustyKey"))
            LocationManager.LocalFarmerComponent<NetworkPlayerController>()?.PresentReward(null, "Bạn đã nhận được Chìa khóa gỉ.");
    }

    private static bool Gained(OnlineGameSnapshot before, OnlineGameSnapshot after, string flag) =>
        after.milestones.HasSeen(flag) && !before.milestones.HasSeen(flag);

    private static int Count(int[] found) => found?.Length ?? 0;

    private static void HoldUp(OnlineGameState online, string itemId, string text) =>
        LocationManager.LocalFarmerComponent<NetworkPlayerController>()?.PresentReward(online.ResolveItem(itemId)?.GetIcon(), text);
}
