public sealed class SeedUseBehavior : IItemUseBehavior
{
    public FarmerAnimationAction UseAnimation => FarmerAnimationAction.SeedThrow;

    public bool Apply(ItemUseContext context)
    {
        // Planting needs the backend state transaction used by NetworkPlayerController.
        return false;
    }
}
