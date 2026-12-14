/// <summary>A monster with its own rules for being hurt and dying (the Mummy, the Big Slime).</summary>
internal interface IMonsterDeathHandler
{
    /// <summary>False while the monster cannot be hurt by this hit (a crumbled Mummy, except to bombs).</summary>
    bool CanBeHurt(bool isBomb);

    /// <summary>True to stay alive at zero health (the Mummy crumbles instead, unless bombed).</summary>
    bool PreventDeath(bool isBomb);

    /// <summary>Called as the monster dies (the Big Slime splits).</summary>
    void OnDeath();
}
