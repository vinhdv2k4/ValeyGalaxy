/// <summary>
/// The version of a farmer's save (PlayerProgress.SaveVersion) and the steps that bring an older one up to date. They run
/// in order when a save is read and are stored with its next change. Never change a step that has been released: add one.
/// </summary>
internal static class SaveMigrations
{
    private static readonly Action<PlayerProgress>[] Steps =
    [
        // 1: saves from before the version number. Their play session has no DayMs: PlayerSession.ClockMs takes it from the time.
        _ => { }
    ];

    internal static int Current => Steps.Length;

    internal static void Apply(PlayerProgress progress) => Apply(progress, Steps);

    internal static void Apply(PlayerProgress progress, IReadOnlyList<Action<PlayerProgress>> steps)
    {
        if (progress.SaveVersion > steps.Count)
            throw new InvalidOperationException(
                $"Save phiên bản {progress.SaveVersion} mới hơn máy chủ ({steps.Count}); hãy cập nhật máy chủ.");
        for (int version = Math.Max(0, progress.SaveVersion); version < steps.Count; version++)
        {
            steps[version](progress);
            progress.SaveVersion = version + 1;
        }
    }
}
