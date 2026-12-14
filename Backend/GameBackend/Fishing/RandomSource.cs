using System.Security.Cryptography;

/// <summary>Randomness the game rules draw from, so tests can replay a fixed sequence.</summary>
public interface IRandomSource
{
    /// <summary>A value in [0, 1).</summary>
    double NextDouble();

    /// <summary>A value in [<paramref name="minInclusive"/>, <paramref name="maxExclusive"/>).</summary>
    int Next(int minInclusive, int maxExclusive);
}

/// <summary>Unpredictable server-side rolls: players cannot guess or replay them.</summary>
public sealed class SecureRandomSource : IRandomSource
{
    public double NextDouble() => RandomNumberGenerator.GetInt32(int.MaxValue) / (double)int.MaxValue;

    public int Next(int minInclusive, int maxExclusive) =>
        maxExclusive <= minInclusive ? minInclusive : RandomNumberGenerator.GetInt32(minInclusive, maxExclusive);
}

/// <summary>A repeatable sequence for tests.</summary>
public sealed class SeededRandomSource(int seed) : IRandomSource
{
    private readonly Random random = new(seed);

    public double NextDouble() => random.NextDouble();

    public int Next(int minInclusive, int maxExclusive) =>
        maxExclusive <= minInclusive ? minInclusive : random.Next(minInclusive, maxExclusive);
}
