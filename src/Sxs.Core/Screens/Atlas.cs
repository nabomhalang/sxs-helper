using Sxs.Core.Vision;

namespace Sxs.Core.Screens;

/// <summary>화면 지도의 기준 조각 하나: data/atlas/ref 안의 파일과 화면에서의 왼쪽 위 자리.</summary>
public sealed record AtlasPiece(string File, int X, int Y, Picture Picture);

/// <summary>한 걸음: From 화면에서 Tap 자리를 누르거나 Key(안드로이드 키 · 4 = 뒤로)를 누르면 To 화면.</summary>
public sealed record AtlasStep(string From, string To, (int X, int Y)? Tap, int? Key)
{
    public override string ToString() => Tap is { } tap ? $"tap:{tap.X},{tap.Y}>{To}" : $"key:{Key}>{To}";
}

/// <summary>지도의 화면 하나.</summary>
/// <param name="Zone">구역 (자료 파일 이름).</param>
/// <param name="ZoneName">창에 보이는 구역 이름.</param>
/// <param name="IsPopup">다른 화면 위에 뜨는 창.</param>
/// <param name="Back">나가는 법 (없으면 null).</param>
/// <param name="Links">여기서 누르면 가는 화면들 (가는 화면 id 순).</param>
public sealed record AtlasScreen(
    string Id, string Name, string Zone, string ZoneName, bool IsPopup,
    IReadOnlyList<AtlasPiece> Need, AtlasStep? Back, IReadOnlyList<AtlasStep> Links, string Note)
{
    /// <summary>늘 있지는 않은 단추의 그림 (가는 화면 id → 조각). 없는 길은 늘 누를 수 있는 것.</summary>
    public IReadOnlyDictionary<string, AtlasPiece> Marks { get; init; } = new Dictionary<string, AtlasPiece>();
}

/// <summary>
/// 화면 지도 (data/atlas/*.toml): 지금 화면이 무엇인지와 화면 사이의 길.
/// 던전 흐름은 <see cref="ScreenTable"/> 이 맡고, 지도는 그 밖의 화면(저택 · 메뉴 · 퀘스트 · 길드 · 팝업 …)에 이름을 붙인다.
/// 지도는 화면 이름(제목 조각)만 본다 — 누를 것이 그 자리에 보이는지는 안 본다.
/// PowerShell 판의 lib/atlas.ps1 (Import-Atlas · Find-Screen · Get-AtlasRoute) 자리.
/// </summary>
public sealed class Atlas
{
    /// <summary>조각 평균 색 차이가 이 값 이하면 맞음 (<see cref="ScreenTable.Threshold"/> 와 같음).</summary>
    public const double Threshold = ScreenTable.Threshold;

    private readonly Dictionary<string, AtlasScreen> _byId;

    /// <summary>
    /// 보는 순서: 팝업 먼저 (팝업이 반쯤 덮어도 밑 화면 조각이 맞을 수 있어서) · 그다음 조각이 많은(더 구체적인) 화면부터 · 같으면 id 순.
    /// </summary>
    public IReadOnlyList<AtlasScreen> Screens { get; }

    private Atlas(List<AtlasScreen> screens)
    {
        Screens = screens;
        _byId = screens.ToDictionary(s => s.Id, StringComparer.Ordinal);
    }

    /// <summary>id 로 찾기 (없으면 null).</summary>
    public AtlasScreen? Get(string id) => _byId.GetValueOrDefault(id);

    /// <param name="dir">data/atlas 폴더.</param>
    public static Atlas Load(string dir)
    {
        if (!Directory.Exists(dir)) throw new GameDataException("화면 지도 폴더가 없어요: atlas");
        var screens = new List<AtlasScreen>();
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        var pictures = new Dictionary<string, Picture>(StringComparer.Ordinal);

        foreach (var path in Directory.GetFiles(dir, "*.toml").OrderBy(f => f, StringComparer.Ordinal))
        {
            string zone = Path.GetFileNameWithoutExtension(path);
            var node = TomlNode.Read(path, $"atlas/{zone}.toml");
            string zoneName = node.TextOr("zone_name", zone);
            foreach (var s in node.Tables("screens", (t, i) => t.TryGetValue("id", out var v) && v is string name ? $"화면 '{name}'" : $"화면 {i + 1}번째"))
            {
                string id = s.Text("id"), name = s.Text("name");
                if (seen.TryGetValue(id, out var first))
                    throw new GameDataException($"화면 id '{id}' 가 두 번 있어요 (atlas/{first}.toml · atlas/{zone}.toml).");
                seen[id] = zone;

                string layer = s.TextOr("layer", "screen");
                if (layer is not ("screen" or "popup"))
                    throw new GameDataException($"{s.Where} 의 layer = \"{layer}\" 를 모르겠어요 (되는 것: screen · popup).");

                AtlasPiece Piece(TomlNode n)
                {
                    string file = n.Text("file");
                    var at = n.NeedNumbers("at", 2);
                    if (!pictures.TryGetValue(file, out var picture))
                    {
                        string full = Path.Combine(dir, "ref", file);
                        if (!File.Exists(full)) throw new GameDataException($"기준 조각이 없어요: atlas/ref/{file}");
                        try
                        {
                            pictures[file] = picture = Picture.Load(full);
                        }
                        catch (InvalidDataException e)
                        {
                            throw new GameDataException($"기준 조각을 못 읽었어요: atlas/ref/{file}", e);
                        }
                    }
                    return new AtlasPiece(file, at[0], at[1], picture);
                }
                var need = s.Tables("need", (t, i) => $"need {i + 1}번째").Select(Piece).ToList();
                if (need.Count == 0) throw new GameDataException($"{s.Where} 에 need 가 없어요.");

                AtlasStep? back = null;
                if (s.Table("back", "back") is { } b)
                {
                    string to = b.Text("to");
                    if (b.Numbers("tap", 2) is { } tap) back = new AtlasStep(id, to, (tap[0], tap[1]), null);
                    else if (b.Has("key")) back = new AtlasStep(id, to, null, b.Number("key"));
                    else throw new GameDataException($"{b.Where} 에 tap 이나 key 가 있어야 해요.");
                }

                var links = new List<AtlasStep>();
                if (s.Table("links", "links") is { } l)
                    foreach (var to in l.Keys.OrderBy(k => k, StringComparer.Ordinal))
                    {
                        var at = l.NeedNumbers(to, 2);
                        links.Add(new AtlasStep(id, to, (at[0], at[1]), null));
                    }

                var marks = new Dictionary<string, AtlasPiece>(StringComparer.Ordinal);
                if (s.Table("marks", "marks") is { } m)
                    foreach (var to in m.Keys)
                    {
                        if (links.All(link => link.To != to)) throw new GameDataException($"{m.Where} 의 {to} 로 가는 길(links)이 없어요.");
                        marks[to] = Piece(m.Table(to, to)!);
                    }

                screens.Add(new AtlasScreen(id, name, zone, zoneName, layer == "popup", need, back, links, s.TextOr("note", "")) { Marks = marks });
            }
        }

        var ordered = screens.OrderBy(s => s.IsPopup ? 0 : 1).ThenByDescending(s => s.Need.Count).ThenBy(s => s.Id, StringComparer.Ordinal).ToList();
        foreach (var s in ordered)
            foreach (var step in s.Links.Concat(s.Back is null ? [] : [s.Back]))
                if (!seen.ContainsKey(step.To)) throw new GameDataException($"화면 '{s.Id}' 가 가리키는 '{step.To}' 가 지도에 없어요.");
        return new Atlas(ordered);
    }

    /// <summary>맞는 화면 하나 (보는 순서대로 · need 조각이 다 맞는 첫 화면). 없으면 null.</summary>
    public AtlasScreen? Find(Picture frame)
    {
        foreach (var screen in Screens)
        {
            bool ok = true;
            foreach (var piece in screen.Need)
                if (Matcher.Diff(frame, piece.Picture, piece.X, piece.Y) > Threshold) { ok = false; break; }
            if (ok) return screen;
        }
        return null;
    }

    /// <summary>
    /// 길 찾기: from 화면 → to 화면, 가장 짧은 길 (너비 우선 · 한 화면에서는 links 를 id 순으로 보고 그다음 back).
    /// 같은 화면이면 빈 목록 · 길이 없거나 모르는 화면이면 null.
    /// </summary>
    public IReadOnlyList<AtlasStep>? Route(string from, string to)
    {
        if (from == to) return [];
        if (!_byId.ContainsKey(from) || !_byId.ContainsKey(to)) return null;
        var cameBy = new Dictionary<string, AtlasStep?>(StringComparer.Ordinal) { [from] = null };
        var queue = new Queue<string>();
        queue.Enqueue(from);
        while (queue.Count > 0)
        {
            var screen = _byId[queue.Dequeue()];
            foreach (var step in screen.Links.Concat(screen.Back is null ? [] : [screen.Back]))
            {
                if (cameBy.ContainsKey(step.To)) continue;
                cameBy[step.To] = step;
                if (step.To == to)
                {
                    var path = new List<AtlasStep>();
                    for (var s = step; s is not null; s = cameBy[s.From]) path.Add(s);
                    path.Reverse();
                    return path;
                }
                queue.Enqueue(step.To);
            }
        }
        return null;
    }

    /// <summary>
    /// 지도를 글로 적는다 (점검 · 시험용): 화면마다 한 줄(ATLAS · 보는 순서대로), 그리고 모든 화면 쌍의 길(ROUTE · 같은 화면은 「=」 · 길이 없으면 「-」).
    /// PowerShell 판에서 뽑은 것(tools/parity/dump-golden.ps1)과 글자까지 같은 꼴.
    /// </summary>
    public IReadOnlyList<string> Describe()
    {
        var lines = new List<string>();
        for (int i = 0; i < Screens.Count; i++)
        {
            var s = Screens[i];
            string need = string.Join(';', s.Need.Select(n => $"{n.File}@{n.X},{n.Y}:{n.Picture.Width}x{n.Picture.Height}"));
            string links = string.Join(';', s.Links.Select(l => $"{l.To}:{l.Tap!.Value.X},{l.Tap.Value.Y}"));
            lines.Add($"ATLAS {i} | {s.Id} | {s.Name} | zone={s.Zone} | zonename={s.ZoneName} | layer={(s.IsPopup ? "popup" : "screen")}"
                + $" | need={need} | back={s.Back} | links={links} | note={s.Note}");
        }
        foreach (var from in Screens)
            foreach (var to in Screens)
            {
                var route = Route(from.Id, to.Id);
                string text = route is null ? "-" : route.Count == 0 ? "=" : string.Join(';', route);
                lines.Add($"ROUTE {from.Id} {to.Id} {text}");
            }
        return lines;
    }
}
