using Sxs.Core.Vision;
using Tomlyn.Model;

namespace Sxs.Core.Screens;

/// <summary>
/// 화면 · 던전 자료 (data 폴더): screens.toml + dungeons/&lt;id&gt;/dungeon.toml + 기준 그림.
/// PowerShell 판의 screens/common.psd1 · dungeons/*/dungeon.psd1 · lib/screens.ps1 자리.
/// </summary>
public sealed class GameData
{
    private readonly Dictionary<string, Picture> _pictures = new(StringComparer.Ordinal);

    /// <summary>자료 폴더.</summary>
    public string Root { get; }

    public CommonDef Common { get; }

    /// <summary>던전들 (목록에 보이는 순서: order, 같으면 id).</summary>
    public IReadOnlyList<DungeonDef> Dungeons { get; }

    private GameData(string root, CommonDef common, IReadOnlyList<DungeonDef> dungeons)
    {
        Root = root;
        Common = common;
        Dungeons = dungeons;
    }

    public static GameData Load(string root)
    {
        var common = ReadCommon(TomlNode.Read(Path.Combine(root, "screens.toml"), "screens.toml"));
        var dungeons = new List<DungeonDef>();
        var dir = Path.Combine(root, "dungeons");
        if (Directory.Exists(dir))
            foreach (var folder in Directory.GetDirectories(dir).OrderBy(d => d, StringComparer.Ordinal))
            {
                var file = Path.Combine(folder, "dungeon.toml");
                if (!File.Exists(file)) continue;
                string id = Path.GetFileName(folder);
                dungeons.Add(ReadDungeon(TomlNode.Read(file, $"dungeons/{id}/dungeon.toml"), id, folder));
            }
        return new GameData(root, common, dungeons.OrderBy(d => d.Order).ThenBy(d => d.Id, StringComparer.Ordinal).ToList());
    }

    /// <summary>
    /// 고른 (던전, 난이도)로 화면 표를 만든다. options = 켠 옵션들 — opt 가 적힌 화면 줄은 그 옵션이 켜져 있을 때만 들어간다
    /// ("claim" = 결과에서 보상 받기 · "skip" = 그 옵션을 끔 — 보상을 안 받고 나감). 옵션을 안 주면 그 줄들이 없는 표.
    /// </summary>
    public ScreenTable Table(string dungeonId, string difficultyId = "hard", IEnumerable<string>? options = null) =>
        ScreenTable.Build(this, dungeonId, difficultyId, options?.ToHashSet(StringComparer.Ordinal) ?? []);

    /// <summary>기준 그림을 읽는다 (같은 파일은 한 번만). shown = 오류에 적을 이름.</summary>
    internal Picture Picture(string path, string shown)
    {
        if (_pictures.TryGetValue(path, out var picture)) return picture;
        if (!File.Exists(path)) throw new GameDataException($"기준 그림이 없어요: {shown}");
        try
        {
            return _pictures[path] = Vision.Picture.Load(path);
        }
        catch (InvalidDataException e)
        {
            throw new GameDataException($"기준 그림을 못 읽었어요: {shown}", e);
        }
    }

    private static CommonDef ReadCommon(TomlNode node)
    {
        var list = node.NeedNumbers("list_area", 2);
        var ds = node.Table("dungeon_screen", "dungeon_screen") ?? throw new GameDataException("screens.toml 에 [dungeon_screen] 이 없어요.");
        var title = ds.NeedNumbers("title_at", 2);
        var refs = new Dictionary<string, RefDef>(StringComparer.Ordinal);
        var refsNode = node.Table("refs", "refs") ?? throw new GameDataException("screens.toml 에 [refs] 가 없어요.");
        foreach (var key in refsNode.Keys)
        {
            var one = refsNode.Table(key, $"refs.{key}") ?? throw new GameDataException($"screens.toml 의 refs.{key} 가 비었어요.");
            var at = one.NeedNumbers("at", 2);
            refs[key] = new RefDef(one.Text("file"), at[0], at[1]);
        }
        return new CommonDef(list[0], list[1], title[0], title[1], ds.NeedBox("prev"), ds.NeedBox("next"), refs, ReadScreens(node));
    }

    private static DungeonDef ReadDungeon(TomlNode node, string id, string folder)
    {
        CardDef? card = null;
        if (node.Table("card", "card") is { } c)
        {
            var at = c.NeedNumbers("at", 2);
            card = new CardDef(c.Text("file"), at[0], at[1], c.NeedBox("tap"));
        }
        var difficulties = node.Tables("difficulties", (t, i) => $"난이도 {i + 1}번째")
            .Select(d => new DifficultyDef(d.Text("id"), d.Text("name"), d.Text("title"), d.NeedBox("tab"), d.Flag("letters"))).ToList();
        return new DungeonDef(id, folder, node.Text("name"), node.Number("order"), node.Texts("modes"), card, difficulties, ReadScreens(node));
    }

    private static List<ScreenDef> ReadScreens(TomlNode node)
    {
        var screens = new List<ScreenDef>();
        foreach (var s in node.Tables("screens", (t, i) => t.TryGetValue("name", out var n) && n is string name ? $"화면 '{name}'" : $"화면 {i + 1}번째"))
        {
            var kind = TapKind.None;
            Box? tap = null;
            if (s.IsText("tap"))
            {
                kind = s.Text("tap") switch
                {
                    "card" => TapKind.Card,
                    "card_other" => TapKind.CardOther,
                    var other => throw new GameDataException($"{s.Where} 의 tap = \"{other}\" 를 모르겠어요 (되는 것: 칸 [x0, y0, x1, y1] · \"card\" · \"card_other\")."),
                };
            }
            else if (s.BoxOr("tap") is { } box)
            {
                kind = TapKind.Box;
                tap = box;
            }
            string action = s.Text("do");
            if (!ScreenTable.Dos.Contains(action))
                throw new GameDataException($"{s.Where} 의 do = \"{action}\" 를 모르겠어요 (되는 것: {string.Join(" · ", ScreenTable.Dos)}).");
            screens.Add(new ScreenDef(s.Text("name"), s.Texts("need"), action, kind, tap, s.BoxOr("claim"), s.BoxOr("decline"),
                s.NumberOr("after", 0), s.Flag("rest"), s.Flag("dawdle"), s.Flag("partner"), s.TextOr("opt", ""), s.TextOr("say", "")));
        }
        return screens;
    }
}
