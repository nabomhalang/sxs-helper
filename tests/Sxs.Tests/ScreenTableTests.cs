using Sxs.Core.Screens;
using Sxs.Core.Vision;

namespace Sxs.Tests;

/// <summary>진짜 화면 자료(data/)로 만든 화면 표. 화면은 빈 바탕에 기준 그림 조각을 붙여 흉내 낸다.</summary>
public class ScreenTableTests
{
    private static readonly GameData Data = GameData.Load(Paint.DataDir);

    private static Picture Screen(ScreenTable table, params string[] refs)
    {
        var frame = Paint.Blank();
        foreach (var name in refs) frame = frame.With(table.Templates[name], table.Pos[name].X, table.Pos[name].Y);
        return frame;
    }

    private static Picture Title(ScreenTable table, string dungeon, string difficulty) =>
        Paint.Blank().With(table.Combos.Single(c => c.Dungeon == dungeon && c.Difficulty == difficulty).Title, table.TitleAt.X, table.TitleAt.Y);

    public static TheoryData<string, string, string> AllTables()
    {
        var all = new TheoryData<string, string, string>();
        foreach (var line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "screen-tables.txt")))
            if (line.StartsWith("TABLE ", StringComparison.Ordinal))
            {
                var id = line[6..].TrimEnd('\r').Split('/');
                all.Add(id[0], id[1], id[2]);
            }
        return all;
    }

    [Theory]
    [MemberData(nameof(AllTables))]
    public void 화면_표가_PowerShell_판과_글자까지_같다(string dungeon, string difficulty, string option)
    {
        var want = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "screen-tables.txt"))
            .Select(l => l.TrimEnd('\r'))
            .SkipWhile(l => l != $"TABLE {dungeon}/{difficulty}/{option}").Skip(1)
            .TakeWhile(l => !l.StartsWith("TABLE ", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(want);
        var table = Data.Table(dungeon, difficulty, option == "-" ? [] : [option]);
        Assert.Equal(want, table.Describe());
    }

    [Fact]
    public void 고정_자료에_던전_난이도_옵션이_다_있다()
    {
        Assert.Equal(Data.Dungeons.Sum(d => d.Difficulties.Count) * 2, AllTables().Count);
    }

    /// <summary>
    /// 탭은 둘일 때(일반 · 어려움), 셋일 때(악몽까지), 넷일 때(지옥까지) 자리가 다르다 — 그 던전에 나올 수 있는 배치 어디서 눌러도 다른 난이도를 누르지 않아야 한다.
    /// 지옥이 있는 던전은 늘 넷이다 (잠겨 있어도 탭은 보인다 · 12-23 황천각).
    /// </summary>
    [Fact]
    public void 난이도_탭은_탭이_몇이든_그_난이도다()
    {
        foreach (var dungeon in Data.Dungeons)
        {
            bool four = dungeon.Difficulties.Any(d => d.Id == "hell");
            foreach (var level in dungeon.Difficulties)
            {
                var spots = (four, level.Id) switch
                {
                    (true, "normal") => new[] { (196, 358) },
                    (true, "hard") => [(364, 530)],
                    (true, "nightmare") => [(536, 702)],
                    (true, "hell") => [(710, 874)],
                    (_, "normal") => [(190, 532), (196, 422)],
                    (_, "hard") => [(532, 877), (422, 648)],
                    _ => [(648, 874)],
                };
                Assert.All(spots, s => Assert.True(level.Tab.X0 > s.Item1 && level.Tab.X1 < s.Item2, $"{dungeon.Name} {level.Id} {level.Tab}"));
            }
        }
    }

    [Fact]
    public void 황천각은_다섯째_던전이고_난이도가_넷이다()
    {
        var dungeon = Data.Dungeons[^1];
        Assert.Equal(("hwangcheongak", "황천각", 5), (dungeon.Id, dungeon.Name, dungeon.Order));
        Assert.Equal(["일반", "어려움", "악몽", "지옥"], dungeon.Difficulties.Select(d => d.Name));
    }

    /// <summary>넷째 단계는 조건을 채우기 전에도 탭이 보인다 — 매칭 단추 대신 「활성화 조건 미달성」 이 있는 화면.</summary>
    [Fact]
    public void 잠긴_난이도_화면을_알아보고_누를_칸은_없다()
    {
        var table = Data.Table("hwangcheongak", "hell");
        var found = table.Find(Screen(table, "title", "locked_label"));
        Assert.NotNull(found);
        Assert.Equal(("locked", "locked"), (found.Value.Row.Name, found.Value.Row.Do));
        Assert.Null(table.TapBox(found.Value));
        Assert.Equal("ready", table.Find(Screen(table, "title", "match_btn"))!.Value.Row.Name);
    }

    [Fact]
    public void 아무것도_없는_화면은_모르는_화면이다()
    {
        var table = Data.Table("haesingung");
        Assert.Null(table.Find(Paint.Blank()));
        Assert.Null(table.FindCombo(Paint.Blank()));
    }

    [Theory]
    [InlineData("result_btn", "result", "-")]           // 「보상 수령 횟수 소진」
    [InlineData("result_btn", "result", "claim")]
    [InlineData("done_btn", "result_done", "claim")]    // 「획득 완료」 — 보상을 받은 뒤
    public void 결과_화면은_뒤로_가기를_누른다(string button, string name, string option)
    {
        var table = Data.Table("haesingung", "hard", option == "-" ? [] : [option]);
        var found = table.Find(Screen(table, button, "back_btn"));
        Assert.NotNull(found);
        Assert.Equal(name, found.Value.Row.Name);
        Assert.Equal("result", found.Value.Row.Do);
        Assert.Equal("28,1492,150,1552", table.TapBox(found.Value).ToString());
    }

    [Fact]
    public void 보상을_받은_뒤의_결과_화면도_옵션을_켰을_때만_안다()
    {
        // 「획득 완료」 는 「보상 수령」 을 눌러야 나오는 화면 — 옵션이 꺼져 있으면 옵션이 생기기 전과 똑같이 모르는 화면이다
        var off = Data.Table("haesingung");
        Assert.Null(off.Find(Screen(off, "done_btn", "back_btn")));
    }

    [Fact]
    public void 보상_수령이_남은_결과_화면은_옵션을_끄면_받지_않고_나간다()
    {
        var skip = Data.Table("haesingung", "hard", ["skip"]);
        var found = skip.Find(Screen(skip, "claim_btn", "back_btn"));
        Assert.NotNull(found);
        Assert.Equal("result_skip", found.Value.Row.Name);
        Assert.Equal("result", found.Value.Row.Do);
        Assert.Equal("28,1492,150,1552", skip.TapBox(found.Value).ToString());     // 왼쪽 아래 「나가기」 — 「보상 수령」 은 안 누른다
        Assert.Null(found.Value.Row.Claim);
        // 「보상 수령 횟수 소진」 · 「획득 완료」 는 그대로
        Assert.Equal("result", skip.Find(Screen(skip, "result_btn", "back_btn"))!.Value.Row.Name);
        Assert.DoesNotContain(skip.Rows, r => r.Name is "result_claim" or "result_done");
    }

    [Fact]
    public void 보상_수령이_남은_결과_화면은_옵션을_켰을_때만_안다()
    {
        var off = Data.Table("haesingung");
        var on = Data.Table("haesingung", "hard", ["claim"]);
        var screen = Screen(off, "claim_btn", "back_btn");

        // 옵션을 하나도 안 주면(켰는데 확인 창을 못 읽을 때) 모르는 화면 — 아무것도 누르지 않는다
        Assert.Null(off.Find(screen));
        Assert.DoesNotContain(on.Rows, r => r.Name == "result_skip");

        var found = on.Find(screen);
        Assert.NotNull(found);
        Assert.Equal("result_claim", found.Value.Row.Name);
        Assert.Equal("claim", found.Value.Row.Do);
        Assert.Equal("500,1502,820,1550", found.Value.Row.Claim.ToString());
        // 누를 칸은 claim 에만 있다: 다른 길로 흘러가도 누를 칸이 없게
        Assert.Null(found.Value.Row.Tap);
        Assert.Null(on.TapBox(found.Value));
    }

    [Fact]
    public void 뒤로_가기_없이_단추만_보이면_결과_화면이_아니다()
    {
        var table = Data.Table("haesingung", "hard", ["claim"]);
        Assert.Null(table.Find(Screen(table, "result_btn")));
        Assert.Null(table.Find(Screen(table, "claim_btn")));
    }

    [Fact]
    public void 매칭_수락_창은_파트너가_끼면_자리가_다르다()
    {
        var table = Data.Table("haesingung");
        var plain = table.Find(Screen(table, "accept_btn", "decline_btn"));
        var partner = table.Find(Screen(table, "accept_btn_p", "decline_btn_p"));
        Assert.Equal(("accept", false), (plain!.Value.Row.Name, plain.Value.Row.Partner));
        Assert.Equal(("accept_partner", true), (partner!.Value.Row.Name, partner.Value.Row.Partner));
        Assert.NotEqual(plain.Value.Row.Tap, partner.Value.Row.Tap);
        Assert.NotNull(plain.Value.Row.Decline);
    }

    [Theory]
    [InlineData(0, "160,690,740,930")]
    [InlineData(-40, "160,650,740,890")]
    [InlineData(300, "160,990,740,1230")]
    [InlineData(-560, "160,170,740,370")]       // 목록 위로 잘림
    [InlineData(600, "160,1290,740,1440")]      // 목록 아래로 잘림
    public void 목록이_밀려_있으면_누를_칸도_같이_옮기고_목록_안으로_자른다(int dy, string tapBox)
    {
        var table = Data.Table("haesingung");
        var (x, y) = table.Pos["list_card"];
        var screen = Screen(table, "title").With(table.Templates["list_card"], x, y + dy);
        var found = table.Find(screen);
        Assert.NotNull(found);
        Assert.Equal("list", found.Value.Row.Name);
        Assert.Equal(dy, found.Value.Dy);
        Assert.Equal(tapBox, table.TapBox(found.Value).ToString());
    }

    [Fact]
    public void 목록_밖으로_밀린_카드는_못_본_것이다()
    {
        var table = Data.Table("haesingung");
        var (x, _) = table.Pos["list_card"];
        // 목록이 보이는 높이는 170 ~ 1440. 그 위(제목 띠 자리)에 비친 카드 이름은 세지 않는다
        Assert.Null(table.Find(Screen(table, "title").With(table.Templates["list_card"], x, 100)));
    }

    [Fact]
    public void 고른_던전_카드가_안_보이면_가까운_던전_카드로_들어간다()
    {
        var table = Data.Table("yggdrasil");
        string near = "list_card_gisinsan", far = "list_card_haesingung";
        var both = Screen(table, "title").With(table.Templates[near], table.Pos[near].X, 400).With(table.Templates[far], table.Pos[far].X, 800);
        var found = table.Find(both);
        Assert.Equal(("list_via", "gisinsan"), (found!.Value.Row.Name, found.Value.Row.Via));

        var onlyFar = Screen(table, "title").With(table.Templates[far], table.Pos[far].X, 800);
        found = table.Find(onlyFar);
        Assert.Equal(("list_via", "haesingung"), (found!.Value.Row.Name, found.Value.Row.Via));
        Assert.Equal(800 - table.Pos[far].Y, found.Value.Dy);

        // 고른 던전 카드가 보이면 그쪽이 먼저
        var mine = both.With(table.Templates["list_card"], table.Pos["list_card"].X, 1100);
        Assert.Equal("list", table.Find(mine)!.Value.Row.Name);
    }

    [Fact]
    public void 던전_화면_제목으로_어느_던전_어느_난이도인지_안다()
    {
        var table = Data.Table("yggdrasil");
        foreach (var combo in table.Combos)
        {
            var seen = table.FindCombo(Title(table, combo.Dungeon, combo.Difficulty));
            Assert.Equal((combo.Dungeon, combo.Difficulty), (seen!.Dungeon, seen.Difficulty));
        }
    }

    /// <summary>같은 던전의 악몽 · 지옥은 두 글자만 달라서 띠끼리 차이가 작다(7.4) — 화면이 조금 흐려 둘 다 한계 안에 들어도 가까운 쪽이어야 한다.</summary>
    [Fact]
    public void 비슷한_제목_둘이_다_맞으면_더_가까운_쪽이다()
    {
        var table = Data.Table("hwangcheongak", "hell");
        var hell = Title(table, "hwangcheongak", "hell");
        var nightmare = Title(table, "hwangcheongak", "nightmare");
        var rgb = new byte[hell.Rgb.Length];
        for (int i = 0; i < rgb.Length; i++) rgb[i] = (byte)((hell.Rgb[i] * 7 + nightmare.Rgb[i] * 3) / 10);
        var blurred = new Picture(hell.Width, hell.Height, rgb);
        Assert.All(table.Combos.Where(c => c.Dungeon == "hwangcheongak" && c.Difficulty is "nightmare" or "hell"),
            c => Assert.True(Matcher.Diff(blurred, c.Title, table.TitleAt.X, table.TitleAt.Y) <= ScreenTable.Threshold));
        Assert.Equal("황천각 · 지옥", table.FindCombo(blurred)?.Shown);
    }

    /// <summary>수신전 · 황천각의 일반 · 어려움처럼 글자를 떼어 만든 제목은 배경이 진짜와 다르다 — 배경이 바뀌어도 알아보고, 다른 제목과는 안 헷갈린다.</summary>
    [Fact]
    public void 글자만_보는_제목은_배경이_달라도_알아보고_다른_제목과_안_헷갈린다()
    {
        var table = Data.Table("suzinjeon", "normal");
        var made = table.Combos.Where(c => c.Letters is not null).ToList();
        Assert.Equal(["suzinjeon:normal", "suzinjeon:hard", "hwangcheongak:normal", "hwangcheongak:hard"], made.Select(c => $"{c.Dungeon}:{c.Difficulty}"));
        foreach (var combo in made)
        {
            var seen = table.FindCombo(Paint.Blank().With(OtherBack(combo.Title), table.TitleAt.X, table.TitleAt.Y));
            Assert.Equal(combo.Shown, seen?.Shown);
        }
        foreach (var combo in table.Combos)
        {
            // 어느 제목이든 글자로 재면 자기 자신만 가깝고 나머지는 기준보다 한참 멀다
            var letters = new TitleLetters(combo.Title);
            foreach (var other in table.Combos)
            {
                double worst = letters.Worst(Title(table, other.Dungeon, other.Difficulty), table.TitleAt.X, table.TitleAt.Y);
                if (other == combo) Assert.Equal(0, worst);
                // 가장 가까운 짝 = 황천각 일반 ↔ 악몽 69.9 (배경까지 같다). 떼어 만든 제목이 진짜 화면에서는 37 아래였다
                else Assert.True(worst > TitleLetters.Threshold + 12, $"{combo.Shown} ↔ {other.Shown} = {worst:0.0}");
            }
        }
        // 하얀 화면 · 빈 화면 · 화면 밖
        foreach (byte c in new byte[] { 255, 228, 128, 60, 20 }) Assert.Null(table.FindCombo(Paint.Blank(900, 1600, c, c, c)));
        Assert.Equal(Matcher.OutOfBounds, made[0].Letters!.Worst(Paint.Blank(600, 200), table.TitleAt.X, table.TitleAt.Y));
    }

    /// <summary>글자 둘레 다섯 점까지만 남기고 배경을 딴 무늬로 바꾼 제목.</summary>
    private static Picture OtherBack(Picture title)
    {
        var rgb = (byte[])title.Rgb.Clone();
        bool Inside(int x, int y)
        {
            int i = (y * title.Width + x) * 3;
            return Math.Min(title.Rgb[i], Math.Min(title.Rgb[i + 1], title.Rgb[i + 2])) > 205;
        }
        for (int y = 0; y < title.Height; y++)
            for (int x = 0; x < title.Width; x++)
            {
                bool near = false;
                for (int j = Math.Max(0, y - 5); j <= Math.Min(title.Height - 1, y + 5) && !near; j++)
                    for (int i = Math.Max(0, x - 5); i <= Math.Min(title.Width - 1, x + 5) && !near; i++) near = Inside(i, j);
                if (near) continue;
                int at = (y * title.Width + x) * 3;
                (rgb[at], rgb[at + 1], rgb[at + 2]) = ((byte)(40 + x * 7 % 150), (byte)(30 + y * 11 % 120), 60);
            }
        return new Picture(title.Width, title.Height, rgb);
    }

    [Fact]
    public void 던전_화면에서_고른_곳까지_한_걸음씩_간다()
    {
        var table = Data.Table("gisinsan", "hard");
        Combo At(string dungeon, string difficulty) => table.Combos.Single(c => c.Dungeon == dungeon && c.Difficulty == difficulty);

        Assert.Equal(StepKind.Match, table.NextStep(At("gisinsan", "hard")).Kind);

        var tab = table.NextStep(At("gisinsan", "normal"));
        Assert.Equal((StepKind.Tab, table.Target.Tab), (tab.Kind, tab.Box!.Value));

        // 목록 순서가 뒤인 던전에 있으면 왼쪽, 앞이면 오른쪽
        Assert.Equal((StepKind.Prev, (Box?)table.Prev), (table.NextStep(At("haesingung", "hard")).Kind, table.NextStep(At("haesingung", "hard")).Box));
        Assert.Equal((StepKind.Next, (Box?)table.Next), (table.NextStep(At("yggdrasil", "normal")).Kind, table.NextStep(At("yggdrasil", "normal")).Box));

        // 모르는 제목 (새 던전일 수 있음) → 오른쪽으로 넘겨 본다
        Assert.Equal(StepKind.Next, table.NextStep(null).Kind);
        Assert.True(table.IsTarget(At("gisinsan", "hard")));
        Assert.False(table.IsTarget(At("gisinsan", "normal")));
        Assert.False(table.IsTarget(null));
    }

    [Fact]
    public void 기록에_남는_말에_던전_이름이_들어간다()
    {
        var table = Data.Table("yggdrasil");
        Assert.Contains(table.Rows, r => r.Name == "list" && r.Say == "목록 → 이그드라실");
        Assert.Contains(table.Rows, r => r.Via == "gisinsan" && r.Say.StartsWith("목록 → 기신산", StringComparison.Ordinal));
        Assert.DoesNotContain(table.Rows, r => r.Say.Contains('{'));
    }
}

/// <summary>자료 파일이 잘못됐을 때: 어느 파일의 무엇이 문제인지 사람이 읽을 말로 알려 준다.</summary>
public sealed class GameDataErrorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sxs-data-" + Guid.NewGuid().ToString("N"));

    private const string Common = """
        list_area = [170, 1440]

        [dungeon_screen]
        title_at = [160, 215]
        prev = [20, 585, 70, 655]
        next = [830, 585, 882, 655]

        [refs]
        title = { file = "title.png", at = [40, 40] }

        [[screens]]
        name = "list"
        need = ["title", "list_card"]
        do = "must"
        tap = "card"
        say = "목록 → {dungeon}"
        """;

    private const string Dungeon = """
        name = "시험 던전"
        order = 1
        modes = ["solo"]

        [card]
        file = "card.png"
        at = [300, 305]
        tap = [160, 250, 740, 490]

        [[difficulties]]
        id = "hard"
        name = "어려움"
        title = "title_hard.png"
        tab = [555, 1492, 855, 1555]
        """;

    public GameDataErrorTests()
    {
        Write("screens.toml", Common);
        Write("dungeons/test/dungeon.toml", Dungeon);
        Picture("ref/title.png");
        Picture("dungeons/test/ref/card.png");
        Picture("dungeons/test/ref/title_hard.png");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string At(string rel) => Path.Combine(_dir, rel.Replace('/', Path.DirectorySeparatorChar));

    private void Write(string rel, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(rel))!);
        File.WriteAllText(At(rel), text);
    }

    private void Picture(string rel)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(rel))!);
        File.WriteAllBytes(At(rel), Paint.Png(Paint.Noise(20, 10, seed: rel.Length)));
    }

    private string Error(Action act) => Assert.Throws<GameDataException>(act).Message;

    [Fact]
    public void 멀쩡한_자료는_읽힌다()
    {
        var table = GameData.Load(_dir).Table("test");
        var row = Assert.Single(table.Rows);
        Assert.Equal(("list", "list_card", "목록 → 시험 던전"), (row.Name, row.TapRef, row.Say));
        Assert.Equal("160,250,740,490", row.Tap.ToString());
        Assert.Equal((170, 1430), table.Scan["list_card"]);
    }

    [Fact]
    public void 화면_정의_파일이_없으면_알려_준다()
    {
        File.Delete(At("screens.toml"));
        Assert.Contains("screens.toml", Error(() => GameData.Load(_dir)));
    }

    [Fact]
    public void 문법이_틀리면_어느_파일인지_알려_준다()
    {
        Write("dungeons/test/dungeon.toml", "name = \"시험\norder = = 1");
        Assert.Contains("dungeons/test/dungeon.toml", Error(() => GameData.Load(_dir)));
    }

    [Fact]
    public void 모르는_do_는_되는_것을_알려_준다()
    {
        Write("screens.toml", Common.Replace("do = \"must\"", "do = \"jump\""));
        string message = Error(() => GameData.Load(_dir));
        Assert.Contains("'list'", message);
        Assert.Contains("jump", message);
        Assert.Contains("lobby_vote", message);
    }

    [Fact]
    public void 모르는_tap_말은_되는_것을_알려_준다()
    {
        Write("screens.toml", Common.Replace("tap = \"card\"", "tap = \"somewhere\""));
        Assert.Contains("card_other", Error(() => GameData.Load(_dir)));
    }

    [Fact]
    public void 칸의_숫자_개수가_틀리면_알려_준다()
    {
        Write("screens.toml", Common.Replace("prev = [20, 585, 70, 655]", "prev = [20, 585, 70]"));
        Assert.Contains("prev", Error(() => GameData.Load(_dir)));
    }

    [Fact]
    public void 꼭_있어야_하는_값이_없으면_알려_준다()
    {
        Write("dungeons/test/dungeon.toml", Dungeon.Replace("order = 1", ""));
        string message = Error(() => GameData.Load(_dir));
        Assert.Contains("dungeons/test/dungeon.toml", message);
        Assert.Contains("order", message);
    }

    [Fact]
    public void 없는_기준_그림_이름을_쓰면_알려_준다()
    {
        Write("screens.toml", Common.Replace("need = [\"title\", \"list_card\"]", "need = [\"title\", \"nothing\"]"));
        string message = Error(() => GameData.Load(_dir).Table("test"));
        Assert.Contains("'list'", message);
        Assert.Contains("'nothing'", message);
    }

    [Fact]
    public void 기준_그림_파일이_없으면_알려_준다()
    {
        File.Delete(At("ref/title.png"));
        Assert.Contains("ref/title.png", Error(() => GameData.Load(_dir).Table("test")));
    }

    [Fact]
    public void 기준_그림이_깨졌으면_알려_준다()
    {
        File.WriteAllBytes(At("dungeons/test/ref/card.png"), [1, 2, 3]);
        Assert.Contains("dungeons/test/ref/card.png", Error(() => GameData.Load(_dir).Table("test")));
    }

    [Fact]
    public void 없는_던전이나_난이도를_고르면_있는_것을_알려_준다()
    {
        var data = GameData.Load(_dir);
        Assert.Contains("test", Error(() => data.Table("nowhere")));
        Assert.Contains("hard", Error(() => data.Table("test", "normal")));
    }

    [Fact]
    public void 카드가_없는_던전은_고를_수_없다()
    {
        Write("dungeons/test/dungeon.toml", Dungeon.Replace("[card]\n", "[other]\n").Replace("[card]\r\n", "[other]\r\n"));
        Assert.Contains("[card]", Error(() => GameData.Load(_dir).Table("test")));
    }
}
