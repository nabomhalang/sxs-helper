using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sxs.Core.Maps;

/// <summary>재료 갈래 (사이트가 나눈 그대로 · 색과 모양이 갈래마다 다르다).</summary>
public enum GatherKind { Gem, Rare, Epic, Legendary, Refined }

/// <summary>한 번 캐면 나오는 것 하나 (<paramref name="Percent"/> = 나올 확률).</summary>
public sealed record GatherDrop(string Name, string Amount, int Percent);

/// <summary>채집 자리 (칸 · 왼쪽 위가 0,0 · <paramref name="Area"/> 는 구역 차례, 없으면 -1).</summary>
public readonly record struct GatherSpot(int X, int Y, int Area);

/// <summary>왕국 하나의 재료 하나.</summary>
/// <param name="Icon">그림 파일 이름 (없으면 null — 모양으로만 보인다)</param>
/// <param name="Zone">다시 날 수 있는 칸</param>
public sealed record GatherLayer(GatherKind Kind, string Name, string? Icon, int MinSeconds, int MaxSeconds, int Daily,
    IReadOnlyList<GatherDrop> Drops, IReadOnlyList<GatherSpot> Spots, bool[] Zone);

/// <summary>왕국 하나. 칸은 위에서 아래로 · 왼쪽에서 오른쪽으로.</summary>
public sealed record GatherKingdom(int Id, string Name, int Width, int Height, char[] Ground, short[] AreaAt,
    IReadOnlyList<string> Areas, IReadOnlyList<GatherLayer> Layers)
{
    /// <summary>
    /// 자료의 칸 번호에 더하면 게임이 미니맵 아래에 적는 좌표가 되는 값 (자료의 ox · oy). 자료에 없으면 null — 그때는 좌표를 안 보인다.
    /// </summary>
    public (int X, int Y)? Origin { get; init; }

    /// <summary>
    /// 게임 화면의 좌표 (미니맵 아래 「숲의 나라 4 (160, 94)」 의 그 수). 게임은 아래에서 위로 세므로 우리 칸의 위아래를 되돌린다.
    /// </summary>
    public (int X, int Y)? Game(GatherSpot spot) => Game(spot.X, spot.Y);

    /// <summary>우리 칸 (위에서 아래로) → 게임 좌표.</summary>
    public (int X, int Y)? Game(int cellX, int cellY) => Origin is { } o ? (cellX + o.X, Height - 1 - cellY + o.Y) : null;

    /// <summary>게임 좌표 → 우리 칸 (지도 밖이어도 그대로 셈한다).</summary>
    public (int X, int Y)? Cell((int X, int Y) game) => Origin is { } o ? (game.X - o.X, Height - 1 - (game.Y - o.Y)) : null;
}

/// <summary>
/// 채집 지도 자료 (gathermap.json). 남의 사이트에서 오는 것이라 꼴이 조금이라도 다르면 <see cref="FormatException"/> 을 낸다
/// — 반쯤 읽은 지도를 보여 주지 않고, 전에 받아 둔 것을 계속 쓰게.
/// </summary>
public sealed partial record GatherAtlas(IReadOnlyList<GatherKingdom> Kingdoms)
{
    private const int MaxSide = 1000;

    public static GatherAtlas Parse(ReadOnlySpan<byte> json)
    {
        try
        {
            var reader = new Utf8JsonReader(json);
            using var doc = JsonDocument.ParseValue(ref reader);
            var kingdoms = doc.RootElement.GetProperty("maps").EnumerateArray().Select(Kingdom).ToList();
            if (kingdoms.Count is 0 or > 50 || kingdoms.Select(k => k.Id).Distinct().Count() != kingdoms.Count) throw new FormatException("왕국 수가 이상해요");
            return new GatherAtlas(kingdoms);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or OverflowException or IndexOutOfRangeException)
        {
            throw new FormatException("지도 자료의 꼴이 달라요: " + e.Message, e);
        }
    }

    private static GatherKingdom Kingdom(JsonElement m)
    {
        string name = Text(m, "name");
        int w = m.GetProperty("w").GetInt32(), h = m.GetProperty("h").GetInt32();
        if (w is < 1 or > MaxSide || h is < 1 or > MaxSide) throw new FormatException($"{name}: 크기가 이상해요 ({w}x{h})");
        var areas = m.GetProperty("a").EnumerateArray().Select(a => a.GetString() ?? "").ToList();

        var ground = new char[w * h];
        Runs(Text(m, "t"), w, h, (i, ch) => ground[i] = ch);
        var areaAt = new short[w * h];
        Array.Fill(areaAt, (short)-1);
        Runs(Text(m, "at"), w, h, (i, ch) =>
        {
            int area = ch is >= 'a' and <= 'z' ? ch - 'a' + 26 : ch is >= 'A' and <= 'Z' ? ch - 'A' : -1;
            if (area >= areas.Count) throw new FormatException($"{name}: 없는 구역이 적혀 있어요 ({ch})");
            areaAt[i] = (short)area;
        });

        var layers = new List<GatherLayer>();
        foreach (var l in m.GetProperty("L").EnumerateArray())
        {
            if (!Enum.TryParse<GatherKind>(Text(l, "tier"), ignoreCase: true, out var kind) || !Enum.IsDefined(kind)) continue;      // 모르는 갈래는 빼고 나머지를 보인다
            var zone = new bool[w * h];
            if (l.TryGetProperty("gz", out var gz) && gz.GetString() is { } runs) Runs(runs, w, h, (i, ch) => zone[i] = ch == 'g');
            var spots = new List<GatherSpot>();
            foreach (var s in l.GetProperty("s").EnumerateArray())
            {
                int x = s[0].GetInt32(), y = s[1].GetInt32(), area = s[4].GetInt32();
                if (x < 0 || x >= w || y < 0 || y >= h || area < -1 || area >= areas.Count) throw new FormatException($"{name}: 지도 밖의 자리가 있어요 ({x}, {y}, {area})");
                spots.Add(new GatherSpot(x, h - 1 - y, area));
            }
            string? icon = l.TryGetProperty("icon", out var file) && IconPattern().Match(file.GetString() ?? "") is { Success: true } hit ? hit.Groups[1].Value : null;
            layers.Add(new GatherLayer(kind, Text(l, "name"), icon, l.GetProperty("lo").GetInt32(), l.GetProperty("hi").GetInt32(), l.GetProperty("daily").GetInt32(),
                l.GetProperty("gives").EnumerateArray().Select(g => new GatherDrop(g[0].GetString() ?? "", Amount(g[1]), g[2].GetInt32())).ToList(), spots, zone));
        }
        if (layers.Count == 0) throw new FormatException($"{name}: 재료가 하나도 없어요");
        return new GatherKingdom(m.GetProperty("id").GetInt32(), name, w, h, ground, areaAt, areas, layers) { Origin = Origin(m) };
    }

    /// <summary>ox · oy 가 둘 다 있고 그럴듯한 수일 때만 (게임 좌표는 덤이라, 없다고 지도를 버리지 않는다).</summary>
    private static (int X, int Y)? Origin(JsonElement m) =>
        m.TryGetProperty("ox", out var ox) && m.TryGetProperty("oy", out var oy) && ox.ValueKind == JsonValueKind.Number && oy.ValueKind == JsonValueKind.Number
        && ox.TryGetInt32(out int x) && oy.TryGetInt32(out int y) && Math.Abs(x) <= MaxSide && Math.Abs(y) <= MaxSide ? (x, y) : null;

    private static string Text(JsonElement of, string key) => of.GetProperty(key).GetString() ?? throw new FormatException(key + " 가 비어 있어요");

    private static string Amount(JsonElement g) =>
        g.ValueKind == JsonValueKind.Number ? g.GetInt32().ToString(CultureInfo.InvariantCulture) : WebUtility.HtmlDecode(g.GetString() ?? "").Replace('–', '~');

    /// <summary>「글자 하나 + 잇따른 수」 를 푼다. 자료는 맨 아랫줄부터라 위아래를 뒤집어 넣는다.</summary>
    private static void Runs(string text, int w, int h, Action<int, char> put)
    {
        int at = 0, n = w * h;
        for (int i = 0; i < text.Length;)
        {
            char ch = text[i++];
            if (char.IsAsciiDigit(ch)) throw new FormatException("칸 줄임 글이 이상해요");
            int from = i;
            while (i < text.Length && char.IsAsciiDigit(text[i])) i++;
            int count = i > from ? int.Parse(text.AsSpan(from, i - from), NumberStyles.None, CultureInfo.InvariantCulture) : 1;
            if (count > n - at) throw new FormatException("칸 수가 지도보다 많아요");
            for (; count > 0; count--, at++) put((h - 1 - at / w) * w + at % w, ch);
        }
    }

    // 그림 이름은 주소와 파일 이름에 그대로 들어가므로 이 꼴만 받는다
    [GeneratedRegex(@"^materials/(item_\d{1,9}\.png)$")]
    private static partial Regex IconPattern();
}
