namespace Sxs.Core.Updates;

/// <summary>
/// 「바뀐 부분만 담은 묶음(delta)」 으로 업데이트해도 되는지 따진다.
/// delta 는 바로 앞 버전 위에만 얹을 수 있다. 그래서 깔린 버전에서 새 버전까지
/// 하나도 빠짐없이 이어질 때만 쓸 수 있고, 아니면 전체 묶음을 받아야 한다.
/// </summary>
public static class DeltaChain
{
    /// <param name="fulls">새 버전을 찾는 곳에 올라와 있는 전체 묶음의 버전들</param>
    /// <param name="deltas">같은 곳에 올라와 있는 delta 의 버전들 (버전 x 의 delta = 바로 앞 버전 → x)</param>
    /// <param name="installed">지금 깔려 있는 버전</param>
    /// <param name="target">받으려는 버전</param>
    public static bool IsComplete<T>(IEnumerable<T> fulls, IEnumerable<T> deltas, T installed, T target)
        where T : IComparable<T>
    {
        var released = fulls.ToList();
        var patches = deltas.ToList();

        // 깔린 버전이 목록에 안 보이면 (목록은 가장 새 것 몇 개만 온다) 그 사이에 빠진 버전이 있는지 알 길이 없다
        if (!released.Any(v => v.CompareTo(installed) == 0)) return false;

        var steps = released.Where(v => v.CompareTo(installed) > 0 && v.CompareTo(target) <= 0).ToList();
        return steps.Count > 0 && steps.All(v => patches.Any(d => d.CompareTo(v) == 0));
    }
}
