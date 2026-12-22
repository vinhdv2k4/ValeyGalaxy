public interface IItemUseBehavior
{
    FarmerAnimationAction UseAnimation { get; }
    bool Apply(ItemUseContext context);
}
