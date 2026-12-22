using Sxs.Core.Maps;

namespace Sxs.Core.Gather;

/// <summary>이어서 돌 때 들르는 나라 하나: 그 나라에서 고른 재료의 자리들 (차례는 돌 때 캐릭터 자리에서 정한다) · 등급마다 하루에 캘 수 있는 수.</summary>
public sealed record GatherStop(GatherKingdom Kingdom, IReadOnlyList<GatherTarget> Spots, IReadOnlyDictionary<GatherKind, int> Room);

/// <summary>
/// 여러 나라 이어서 채집에서 고른 것: 나라마다 캘 재료의 등급. 설정에는 「11:legendary;13:epic,legendary」 꼴로 적는다
/// (나라 번호 : 등급 이름 · 빈 글 = 다 끔 — 처음 값과 다르다).
/// </summary>
public static class GatherRoutes
{
    /// <summary>이어서 돌 수 있는 나라 (숲 · 바위 · 안개 — 재료 그림을 다 모은 나라). 차례도 이대로.</summary>
    public static readonly IReadOnlyList<int> Nations = [11, 12, 13];

    /// <summary>고를 수 있는 등급 (흔한 것부터). 광석 · 보석은 대신 캐지 않는다.</summary>
    public static readonly IReadOnlyList<GatherKind> Kinds = [GatherKind.Rare, GatherKind.Epic, GatherKind.Legendary];

    /// <summary>처음 값: 세 나라의 가장 귀한 것만 (12-23 에 손으로 이어 돌던 그대로).</summary>
    public const string Default = "11:legendary;12:legendary;13:legendary";

    /// <summary>자리 하나에 걸리는 시간 (12-22 ~ 12-23 의 다 돈 열 판 평균 · 초).</summary>
    public const double SpotSeconds = 10.6;

    /// <summary>적어 둔 글 → 고른 것. 모르는 나라 · 등급은 버린다. null 이면 처음 값.</summary>
    public static IReadOnlyDictionary<int, IReadOnlySet<GatherKind>> Read(string? text)
    {
        var picks = Nations.ToDictionary(n => n, _ => new HashSet<GatherKind>());
        foreach (string part in (text ?? Default).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pair = part.Split(':', 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2 || !int.TryParse(pair[0], out int nation) || !picks.TryGetValue(nation, out var on)) continue;
            foreach (string word in pair[1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                foreach (var kind in Kinds)
                    if (Name(kind).Equals(word, StringComparison.OrdinalIgnoreCase)) on.Add(kind);
        }
        return picks.ToDictionary(p => p.Key, p => (IReadOnlySet<GatherKind>)p.Value);
    }

    /// <summary>고른 것 → 적어 둘 글 (아무것도 안 고른 나라는 안 적는다).</summary>
    public static string Save(IReadOnlyDictionary<int, IReadOnlySet<GatherKind>> picks) =>
        string.Join(";", Nations.Where(n => picks.TryGetValue(n, out var on) && Kinds.Any(on.Contains))
            .Select(n => $"{n}:{string.Join(",", Kinds.Where(picks[n].Contains).Select(Name))}"));

    /// <summary>적어 둔 글에서 그 나라의 재료 하나를 켜고 끈 글 (창의 재료 단추).</summary>
    public static string Turn(string? text, int nation, GatherKind kind, bool on)
    {
        var picks = Read(text).ToDictionary(p => p.Key, p => (IReadOnlySet<GatherKind>)(p.Key != nation ? p.Value
            : on ? p.Value.Append(kind).ToHashSet() : p.Value.Where(k => k != kind).ToHashSet()));
        return Save(picks);
    }

    /// <summary>들를 나라들. 고른 것 중 대신 캘 수 있는 재료(<see cref="GatherAutoViews.Can"/>)의 자리만 · 자리가 하나도 없는 나라는 뺀다.</summary>
    public static IReadOnlyList<GatherStop> Stops(GatherAtlas atlas, IReadOnlyDictionary<int, IReadOnlySet<GatherKind>> picks)
    {
        var stops = new List<GatherStop>();
        foreach (int nation in Nations)
        {
            if (atlas.Kingdoms.FirstOrDefault(k => k.Id == nation) is not { } kingdom || !picks.TryGetValue(nation, out var on)) continue;
            var spots = GatherAutoViews.Spots(kingdom, on.Contains, -1);
            if (spots.Count > 0) stops.Add(new GatherStop(kingdom, spots, GatherAutoViews.Room(kingdom, spots)));
        }
        return stops;
    }

    /// <summary>도는 차례: 지금 있는 나라부터, 나머지는 원래 차례대로 (지금 나라를 모르거나 안 골랐으면 원래 차례).</summary>
    public static IReadOnlyList<GatherStop> From(IReadOnlyList<GatherStop> stops, int? here) => [.. stops.OrderBy(s => s.Kingdom.Id == here ? 0 : 1)];

    /// <summary>자리를 다 도는 데 걸리는 시간 (분 · 올림 · 나라를 옮기는 시간은 뺀 것).</summary>
    public static int Minutes(int spots) => (int)Math.Ceiling(spots * SpotSeconds / 60);

    private static string Name(GatherKind kind) => kind.ToString().ToLowerInvariant();
}
