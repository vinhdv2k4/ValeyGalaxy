using System;

/// <summary>Cask requests (server: HouseCellar.cs).</summary>
public sealed partial class OnlineGameState
{
    internal void FillCask(string objectId, string itemId, Action<string> done) => ObjectAction("cask-fill", objectId, itemId, done);
    internal void TakeFromCask(string objectId, string itemId, Action<string> done) => ObjectAction("cask-take", objectId, itemId, done);
}
