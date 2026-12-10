namespace Sxs.Core.Run;

/// <summary>난수. 시험과 재생에서는 씨앗을 줘서 늘 같은 순서로 나오게 한다.</summary>
public interface IRandom
{
    /// <summary>0 이상 1 미만.</summary>
    double NextDouble();

    /// <summary>0 이상의 아무 정수.</summary>
    int Next();

    /// <summary>min 이상 max 미만.</summary>
    int Next(int minInclusive, int maxExclusive);
}

/// <summary>
/// .NET 의 Random. 씨앗을 주면 PowerShell 판(.NET Framework)의 <c>New-Object Random 씨앗</c> 과 같은 순서로 나온다
/// (.NET 은 씨앗을 준 Random 에 옛 계산법을 그대로 둔다) — 재생으로 두 판을 맞춰 볼 때 쓴다.
/// </summary>
public sealed class SystemRandom : IRandom
{
    private readonly Random _random;

    public SystemRandom() => _random = new Random();

    public SystemRandom(int seed) => _random = new Random(seed);

    public double NextDouble() => _random.NextDouble();

    public int Next() => _random.Next();

    public int Next(int minInclusive, int maxExclusive) => _random.Next(minInclusive, maxExclusive);
}
