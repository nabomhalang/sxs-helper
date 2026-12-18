namespace Sxs.Core.Maps;

/// <summary>지도 자리에 대신 보일 글.</summary>
public sealed record GatherNote(string Title, string Sub);

/// <summary>채집 지도 화면에 적는 글 (윈도우 · 맥이 같은 말을 쓰게).</summary>
public static class GatherViews
{
    /// <summary>지도가 아직 없을 때 그 자리에 보일 글 (지도가 있으면 null).</summary>
    public static GatherNote? Cover(GatherState state, bool hasMap) => hasMap ? null
        : state == GatherState.Failed ? new("지도를 받지 못했어요", "인터넷이 되는지 보고 「다시 받기」 를 눌러 주세요")
        : new("지도를 받는 중이에요", "처음 한 번만 받아 두면 다음부터는 바로 열려요");

    /// <summary>다시 나는 데 걸리는 시간: 「4~7분마다」.</summary>
    public static string Every(GatherLayer layer)
    {
        int from = Minutes(layer.MinSeconds), to = Minutes(layer.MaxSeconds);
        return from == to ? $"{from}분마다" : $"{from}~{to}분마다";
    }

    private static int Minutes(int seconds) => Math.Max(1, (int)Math.Round(seconds / 60.0, MidpointRounding.AwayFromZero));

    public static string LayerSub(GatherLayer layer) => $"{Every(layer)} · 하루 {layer.Daily}번";

    /// <summary>캐면 나오는 것: 「감자 4개 (70%) · 고구마 2개 (30%)」.</summary>
    public static string Drops(GatherLayer layer) =>
        string.Join(" · ", layer.Drops.Select(d => $"{GatherNames.Item(d.Name)} {d.Amount}개" + (d.Percent < 100 ? $" ({d.Percent}%)" : "")));

    /// <summary>지도 왼쪽 위: 어디를 보고 있고 채집 자리가 몇 곳인가.</summary>
    public static (string Title, string Sub) Head(GatherBoard board)
    {
        if (board.Kingdom is not { } k) return ("", "");
        int count = board.Count(board.Area);
        return (board.Area < 0 ? GatherNames.Kingdom(k).Full : GatherNames.Area(k, board.Area),
            k.Layers.All(l => !board.IsOn(l.Kind)) ? "오른쪽에서 재료를 켜 주세요" : $"채집 자리 {count}곳");
    }

    /// <summary>채집 자리를 가리켰을 때의 설명. 첫 줄은 게임이 미니맵 아래에 적는 꼴 그대로: 「숲의 나라 4 (160, 94)」.</summary>
    public static (string Title, string Text) Spot(GatherKingdom kingdom, GatherHit hit) =>
        (GatherNames.Item(hit.Layer.Name), Where(kingdom, hit.Spot) + Drops(hit.Layer) + $"\n{Every(hit.Layer)} 밝은 곳 어디선가 다시 나요");

    /// <summary>어디인가 한 줄 (구역 · 게임 좌표 — 아는 것만. 둘 다 모르면 빈 글).</summary>
    private static string Where(GatherKingdom kingdom, GatherSpot spot)
    {
        string area = spot.Area >= 0 ? GatherNames.Area(kingdom, spot.Area) : "";
        string at = kingdom.Game(spot) is { } g ? $"({g.X}, {g.Y})" : "";
        return area.Length + at.Length == 0 ? "" : (area.Length > 0 && at.Length > 0 ? area + " " + at : area + at) + "\n";
    }

    /// <summary>설명 상자를 놓을 자리: 가리킨 자리의 오른쪽 · 왼쪽 · 아래 · 위 가운데 들어가는 첫 곳 (가리킨 자리를 안 덮게).</summary>
    public static (double X, double Y) TipAt(double x, double y, double width, double height, double roomWidth, double roomHeight)
    {
        const double Gap = 18, Edge = 8;
        double side = Math.Clamp(y - height / 2, Edge, Math.Max(Edge, roomHeight - height - Edge)), middle = Math.Clamp(x - width / 2, Edge, Math.Max(Edge, roomWidth - width - Edge));
        if (x + Gap + width <= roomWidth - Edge) return (x + Gap, side);
        if (x - Gap - width >= Edge) return (x - Gap - width, side);
        return (middle, y + Gap + height <= roomHeight - Edge ? y + Gap : Math.Max(Edge, y - Gap - height));
    }

    /// <summary>오른쪽 아래: 어디 자료이고 언제 것인가.</summary>
    public static string Source(GatherState state, bool hasMap, DateTime? checkedAtUtc) =>
        $"자료: {GatherMap.SiteName}" + (state switch
        {
            GatherState.Loading when hasMap => " · 새로 받는 중이에요",
            GatherState.Failed when hasMap => " · 이번엔 못 받아서 전에 받은 지도예요",
            GatherState.Loading or GatherState.Failed => "",
            _ => checkedAtUtc is { } at ? $" · {at.ToLocalTime():M월 d일} 확인" : "",
        });

    public const string Foot = "재료 이름은 영어판을 옮긴 거라 게임과 다를 수 있어요. 그림으로 맞춰 봐 주세요.";

    /// <summary>진짜 자료를 받아 봤을 때: 창에 우리말로 못 보이거나 빈 것 (점검용 · 없으면 빈 목록).</summary>
    public static IReadOnlyList<string> Problems(GatherAtlas atlas)
    {
        var found = new List<string>();
        if (atlas.Kingdoms.Count < 7) found.Add($"왕국이 {atlas.Kingdoms.Count}곳뿐이에요");
        foreach (var k in atlas.Kingdoms)
        {
            if (GatherNames.Kingdom(k).Full == k.Name) found.Add("모르는 왕국 " + k.Name);
            if (Enumerable.Range(0, k.Areas.Count).Any(a => GatherNames.AreaNumber(k, a) is null)) found.Add(k.Name + " 구역 번호를 못 읽어요");
            foreach (var l in k.Layers)
            {
                if (l.Spots.Count == 0) found.Add($"{k.Name} {l.Name} 자리가 없어요");
                if (l.Spots.Any(s => k.Ground[s.Y * k.Width + s.X] == ' ')) found.Add($"{k.Name} {l.Name} 이 빈 칸에 있어요");
                found.AddRange(l.Drops.Select(d => d.Name).Append(l.Name).Where(n => GatherNames.Item(n) == n).Select(n => "모르는 재료 " + n));
            }
        }
        return [.. found.Distinct()];
    }

    /// <summary>설정에 적는 꼴: 끈 갈래를 쉼표로 (「gem,refined」).</summary>
    public static string SaveOff(IEnumerable<GatherKind> off) => string.Join(',', off.Order().Select(k => k.ToString().ToLowerInvariant()));

    public static IEnumerable<GatherKind> ReadOff(string? text) =>
        (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => Enum.TryParse<GatherKind>(t, ignoreCase: true, out var kind) && Enum.IsDefined(kind) ? kind : (GatherKind?)null).OfType<GatherKind>();
}
