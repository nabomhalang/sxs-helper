using System.Text.Json;
using Sxs.Core;
using Sxs.Core.Accounts;
using Sxs.Core.Calc;
using Sxs.Core.Homework;

namespace Sxs.Tests;

/// <summary>계정 등록: 목록 · 바꾸기 · 이름 · 지우기 · 계정마다 따로 두는 파일. 이름 · 날짜는 다 지어낸 것.</summary>
public sealed class AccountTests : IDisposable
{
    private static readonly HomeworkTable Table = HomeworkTable.Load(Paint.DataDir);
    private static readonly DateOnly Today = new(2026, 12, 20);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sxs-accounts-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    /// <summary>계정을 모르던 판의 설정 (목록 없음).</summary>
    private static AppSettings Old() => new()
    {
        Dungeon = new DungeonSettings { DungeonId = "first", DifficultyId = "hard", MaxHours = 4, CollectUnknown = true },
        Homework = HomeworkPlan.ChooseTier(Table, new HomeworkSettings(), "light"),
        Calc = new CalcSettings { Open = "2026-10-05", Level = "120", Tab = "server" },
    };

    private static AppSettings Two(out string second)
    {
        var added = AccountBook.Add(AccountBook.Rename(Old(), AccountBook.FirstId, "본캐").Settings, "부캐");
        second = added.Id;
        return added.Settings;
    }

    // ---------- 옛 파일

    [Fact]
    public void 옛_설정은_기본_계정_하나가_된다()
    {
        var s = AccountBook.Normalize(Old());
        var only = Assert.Single(s.Accounts!);
        Assert.Equal((AccountBook.FirstId, AccountBook.FirstName), (only.Id, only.Name));
        Assert.Equal(AccountBook.FirstId, s.AccountId);
        // 지금 계정의 설정은 맨 위 칸 그대로 (줄에는 안 담는다)
        Assert.Equal(("first", "120"), (s.Dungeon.DungeonId, s.Calc.Level));
        Assert.Null(only.Calc);
        Assert.False(AccountBook.Many(s));
        // 한 번 맞춘 것은 다시 맞춰도 그대로 (같은 값)
        Assert.Same(s, AccountBook.Normalize(s));
    }

    [Fact]
    public void 파일로_읽어도_기본_계정이_생기고_다시_적으면_목록이_남는다()
    {
        string file = Path.Combine(_dir, "settings.json");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(file, """{ "schema": 1, "calc": { "open": "2026-10-05" } }""");
        var store = new SettingsStore(file);
        var s = store.Load();
        Assert.Equal(AccountBook.FirstName, AccountBook.Current(s).Name);

        var added = AccountBook.Add(s, "부캐");
        store.Save(AccountBook.Switch(added.Settings, added.Id));
        var back = new SettingsStore(file).Load();
        Assert.Equal(["기본 계정", "부캐"], back.Accounts!.Select(a => a.Name));
        Assert.Equal("부캐", AccountBook.Current(back).Name);
        Assert.Equal("", back.Calc.Open);
        Assert.Equal("2026-10-05", AccountBook.Of(back, AccountBook.FirstId)!.Value.Calc.Open);
    }

    [Fact]
    public void 손으로_망가뜨린_목록도_쓸_수_있게_맞춘다()
    {
        var s = AccountBook.Normalize(Old() with
        {
            AccountId = "없는것",
            Accounts =
            [
                new Account { Id = "../밖", Name = "밖으로" },        // 폴더 이름이 되므로 이상한 id 는 버린다
                new Account { Id = "a2", Name = "   " },
                new Account { Id = "a2", Name = "겹침" },
                new Account { Id = "a3", Name = "  셋째   계정  ", Calc = new CalcSettings { Level = "30" } },
            ],
        });
        Assert.Equal([("a2", "계정 1"), ("a3", "셋째 계정")], s.Accounts!.Select(a => (a.Id, a.Name)));
        Assert.Equal("a2", s.AccountId);
        Assert.Equal("30", AccountBook.Of(s, "a3")!.Value.Calc.Level);
        Assert.Null(AccountBook.Of(s, "../밖"));
    }

    [Theory]
    [InlineData("main", true)]
    [InlineData("a12", true)]
    [InlineData("", false)]
    [InlineData("A2", false)]
    [InlineData("a 2", false)]
    [InlineData("..", false)]
    [InlineData("a/b", false)]
    [InlineData("abcdefghijklmnopq", false)]
    public void 계정_id_는_영어_소문자와_숫자만(string id, bool ok) => Assert.Equal(ok, AccountBook.ValidId(id));

    // ---------- 더하기 · 바꾸기

    [Fact]
    public void 새_계정은_숙제와_계산기를_처음_값에서_시작한다()
    {
        var s = Two(out string second);
        Assert.Equal("a2", second);
        Assert.Equal("본캐", AccountBook.Current(s).Name);         // 더하기만으로는 안 바뀐다
        var (dungeon, homework, calc) = AccountBook.Of(s, second)!.Value;
        Assert.Equal(("", ""), (calc.Open, calc.Level));
        Assert.Equal("free", HomeworkPlan.Normalize(Table, homework).Tier);
        // 던전에서 고른 것(시간 제한 같은 버릇)은 지금 계정 것을 베낀다
        Assert.Equal(("first", 4), (dungeon.DungeonId, dungeon.MaxHours));
    }

    [Fact]
    public void 계정을_바꾸면_설정이_통째로_바뀌고_돌아오면_그대로다()
    {
        var s = Two(out string second);
        var alt = AccountBook.Switch(s, second);
        Assert.Equal("부캐", AccountBook.Current(alt).Name);
        Assert.Equal("", alt.Calc.Open);
        Assert.Equal("free", HomeworkPlan.Normalize(Table, alt.Homework).Tier);

        // 부캐에서 고친 것
        alt = alt with
        {
            Calc = alt.Calc with { Open = "2026-11-20", Level = "45" },
            Homework = HomeworkPlan.SetGuild(Table, alt.Homework, false),
            Dungeon = alt.Dungeon with { DifficultyId = "normal", CollectUnknown = false },
        };
        var main = AccountBook.Switch(alt, AccountBook.FirstId);
        Assert.Equal(("2026-10-05", "120", "server"), (main.Calc.Open, main.Calc.Level, main.Calc.Tab));
        Assert.Equal("light", HomeworkPlan.Normalize(Table, main.Homework).Tier);
        Assert.True(main.Homework.Guild);
        Assert.Equal("hard", main.Dungeon.DifficultyId);
        // 「모르는 화면 모으기」 는 계정이 아니라 이 PC 의 설정이라 방금 끈 그대로 따라온다
        Assert.False(main.Dungeon.CollectUnknown);

        var again = AccountBook.Switch(main, second);
        Assert.Equal(("2026-11-20", "45"), (again.Calc.Open, again.Calc.Level));
        Assert.False(again.Homework.Guild);
        Assert.Equal("normal", again.Dungeon.DifficultyId);
        // 쉬는 계정 줄에만 설정이 담긴다
        Assert.Null(again.Accounts!.First(a => a.Id == second).Calc);
        Assert.Equal("120", again.Accounts!.First(a => a.Id == AccountBook.FirstId).Calc!.Level);
    }

    [Fact]
    public void 모르는_계정이나_지금_계정으로는_아무것도_안_바뀐다()
    {
        var s = Two(out _);
        Assert.Same(s, AccountBook.Switch(s, "a9"));
        Assert.Same(s, AccountBook.Switch(s, AccountBook.FirstId));
    }

    [Fact]
    public void 바꾼_설정은_파일을_거쳐도_그대로다()
    {
        var s = AccountBook.Switch(Two(out string second), second);
        string file = Path.Combine(_dir, "settings.json");
        new SettingsStore(file).Save(s);
        var back = new SettingsStore(file).Load();
        var main = AccountBook.Switch(back, AccountBook.FirstId);
        Assert.Equal("2026-10-05", main.Calc.Open);
        // 횟수 · 등급 사전까지 (파일을 거치면 사전은 새로 만들어지므로 값으로 본다)
        var before = HomeworkPlan.Normalize(Table, Old().Homework);
        var after = HomeworkPlan.Normalize(Table, main.Homework);
        Assert.Equal(before.Tier, after.Tier);
        Assert.Equal(before.Counts!.OrderBy(p => p.Key), after.Counts!.OrderBy(p => p.Key));
        // 옛 판이 읽는 칸(맨 위)은 지금 계정의 것
        using var json = JsonDocument.Parse(File.ReadAllText(file));
        Assert.Equal("", json.RootElement.GetProperty("calc").GetProperty("open").GetString());
        Assert.Equal(second, json.RootElement.GetProperty("accountId").GetString());
    }

    [Fact]
    public void 이름을_안_주면_계정_n_이고_여덟_개까지만_둔다()
    {
        var s = Old();
        for (int n = 2; n <= AccountBook.MaxAccounts; n++)
        {
            var added = AccountBook.Add(s);
            Assert.True(added.Ok, added.Problem);
            Assert.Equal($"계정 {n}", AccountBook.All(added.Settings)[^1].Name);
            s = added.Settings;
        }
        var full = AccountBook.Add(s);
        Assert.False(full.Ok);
        Assert.Contains("8개까지", full.Problem, StringComparison.Ordinal);
        Assert.Same(AccountBook.Normalize(s), AccountBook.Normalize(full.Settings));
    }

    [Fact]
    public void 지운_번호를_건너뛰지_않고_겹치지_않는_이름과_id_를_준다()
    {
        var s = Two(out string second);                                       // 본캐 · 부캐(a2)
        s = AccountBook.Add(s).Settings;                                       // 계정 3 (a3)
        s = AccountBook.Remove(s, second).Settings;                            // 본캐 · 계정 3
        var added = AccountBook.Add(s);
        Assert.Equal("a2", added.Id);                                          // 빈 id 를 다시 쓴다 (그래서 부른 쪽이 그 폴더를 비운다)
        Assert.Equal(["본캐", "계정 3", "계정 4"], AccountBook.All(added.Settings).Select(a => a.Name));
    }

    // ---------- 이름

    [Theory]
    [InlineData("", "이름을 적어 주세요")]
    [InlineData("   ", "이름을 적어 주세요")]
    [InlineData("부캐", "같은 이름의 계정이 있어요")]
    [InlineData("일이삼사오육칠팔구십일이삼사오육칠", "이름은 16자까지예요")]
    public void 못_쓰는_이름은_까닭을_말하고_안_바꾼다(string name, string problem)
    {
        var s = Two(out _);
        var change = AccountBook.Rename(s, AccountBook.FirstId, name);
        Assert.Equal(problem, change.Problem);
        Assert.Equal("본캐", AccountBook.Current(change.Settings).Name);
        Assert.Equal(problem, AccountBook.NameProblem(s, name, AccountBook.FirstId));
    }

    [Fact]
    public void 자기_이름과_같거나_대소문자만_다른_것은_괜찮고_앞뒤_빈칸은_뗀다()
    {
        var s = AccountBook.Rename(Two(out string second), second, "Alt").Settings;
        Assert.True(AccountBook.Rename(s, second, "  alt ").Ok);
        Assert.Equal("alt", AccountBook.All(AccountBook.Rename(s, second, "  alt ").Settings)[1].Name);
        Assert.Equal("같은 이름의 계정이 있어요", AccountBook.Rename(s, AccountBook.FirstId, "ALT").Problem);
        Assert.Equal("그 계정을 찾지 못했어요", AccountBook.Rename(s, "a9", "새").Problem);
    }

    // ---------- 지우기

    [Fact]
    public void 하나_남은_계정은_못_지운다()
    {
        var change = AccountBook.Remove(Old(), AccountBook.FirstId);
        Assert.Equal("계정이 하나뿐이라 지울 수 없어요", change.Problem);
        Assert.Single(AccountBook.All(change.Settings));
    }

    [Fact]
    public void 지금_계정을_지우면_앞_계정으로_바뀐다()
    {
        var s = AccountBook.Switch(Two(out string second), second);
        s = s with { Calc = s.Calc with { Level = "45" } };
        var gone = AccountBook.Remove(s, second);
        Assert.True(gone.Ok);
        Assert.Equal(["본캐"], AccountBook.All(gone.Settings).Select(a => a.Name));
        Assert.Equal(AccountBook.FirstId, gone.Settings.AccountId);
        Assert.Equal("120", gone.Settings.Calc.Level);       // 본캐의 것이 돌아온다 (부캐의 45 는 사라짐)
    }

    [Fact]
    public void 첫_계정을_지우면_뒤_계정으로_바뀌고_쉬는_계정을_지우면_지금은_그대로다()
    {
        var s = Two(out string second);
        var first = AccountBook.Remove(s, AccountBook.FirstId);
        Assert.Equal((second, "부캐"), (first.Settings.AccountId!, AccountBook.Current(first.Settings).Name));
        Assert.Equal("", first.Settings.Calc.Open);

        var other = AccountBook.Remove(s, second);
        Assert.Equal(AccountBook.FirstId, other.Settings.AccountId);
        Assert.Equal("2026-10-05", other.Settings.Calc.Open);
    }

    // ---------- 파일

    [Fact]
    public void 첫_계정의_기록은_옛_자리에_두고_나머지는_계정_폴더에_둔다()
    {
        Assert.Equal(Path.Combine(_dir, "homework-today.json"), AccountFiles.Today(_dir, AccountBook.FirstId));
        Assert.Equal(Path.Combine(_dir, "homework.jsonl"), AccountFiles.Ledger(_dir, AccountBook.FirstId));
        Assert.Equal(Path.Combine(_dir, "accounts", "a2", "homework-today.json"), AccountFiles.Today(_dir, "a2"));
        Assert.Equal(Path.Combine(_dir, "accounts", "a2", "homework.jsonl"), AccountFiles.Ledger(_dir, "a2"));
        // 이상한 id 로는 자료 폴더 밖으로 못 나간다
        Assert.Equal(_dir, AccountFiles.Dir(_dir, "../../밖"));
        Assert.False(AccountFiles.Forget(_dir, "../../밖"));
    }

    [Fact]
    public void 한_계정에서_산_것은_다른_계정의_장부에_안_보인다()
    {
        var day = new DateOnly(2026, 12, 20);
        var at = new DateTime(2026, 12, 20, 9, 0, 0);
        var main = new FileLedger(AccountFiles.Ledger(_dir, AccountBook.FirstId));
        var alt = new FileLedger(AccountFiles.Ledger(_dir, "a2"));
        main.Append(new LedgerEntry(day, at, "arena_ticket", Ledger.Tap, 0, 3, 150));
        Assert.Equal(3, main.Bought(day, "arena_ticket"));
        Assert.Equal(0, alt.Bought(day, "arena_ticket"));
        alt.Append(new LedgerEntry(day, at, "arena_ticket", Ledger.Tap, 0, 1, 50));
        Assert.Equal((3, 1), (main.Bought(day, "arena_ticket"), alt.Bought(day, "arena_ticket")));
    }

    [Fact]
    public void 계정을_지우면_그_계정의_기록만_지운다()
    {
        var now = new DateTime(2026, 12, 20, 9, 0, 0);
        foreach (string id in new[] { AccountBook.FirstId, "a2", "a3" })
        {
            HomeworkTodo.Save(AccountFiles.Today(_dir, id), new HomeworkToday(Ledger.GameDay(now, 8), [new HomeworkTick("arena_ticket", now, 1, false)]));
            new FileLedger(AccountFiles.Ledger(_dir, id)).Append(new LedgerEntry(Ledger.GameDay(now, 8), now, "arena_ticket", Ledger.Tap, 0, 1, 50));
        }
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "{}");

        Assert.True(AccountFiles.Forget(_dir, "a2"));
        Assert.False(Directory.Exists(Path.Combine(_dir, "accounts", "a2")));
        Assert.True(File.Exists(AccountFiles.Today(_dir, "a3")));
        Assert.True(File.Exists(AccountFiles.Ledger(_dir, AccountBook.FirstId)));

        // 첫 계정은 두 파일만 (자료 폴더의 다른 것은 그대로)
        Assert.True(AccountFiles.Forget(_dir, AccountBook.FirstId));
        Assert.False(File.Exists(AccountFiles.Today(_dir, AccountBook.FirstId)));
        Assert.False(File.Exists(AccountFiles.Ledger(_dir, AccountBook.FirstId)));
        Assert.True(File.Exists(Path.Combine(_dir, "settings.json")));
        Assert.True(File.Exists(AccountFiles.Ledger(_dir, "a3")));
        // 없는 것을 지워도 괜찮다
        Assert.True(AccountFiles.Forget(_dir, "a7"));
    }

    // ---------- 창에 보이는 글

    [Fact]
    public void 계정_줄은_열린_날과_며칠째와_단계를_적는다()
    {
        var s = AccountBook.Switch(Two(out string second), second);
        s = s with { Calc = s.Calc with { Open = "11-20" } };
        var view = AccountViews.Build(s, Table, Today, running: false);
        Assert.Equal("2개", view.Count);
        Assert.Equal([("본캐", "10/5 열림 · 77일째 · 소과금", false, "본"), ("부캐", "11/20 열림 · 31일째 · 무과금", true, "부")],
            view.Rows.Select(r => (r.Name, r.Sub, r.Current, r.Initial)));
        Assert.Equal("부캐", view.Current.Name);
        Assert.Equal("free", view.Tier);
        Assert.True(view is { Many: true, CanAdd: true, CanRemove: true, Locked: false });
    }

    [Theory]
    [InlineData("", "서버가 열린 날 없음 · 무과금")]
    [InlineData("모름", "서버가 열린 날 없음 · 무과금")]
    [InlineData("2026-12-20", "12/20 열림 · 1일째 · 무과금")]
    [InlineData("2026-12-25", "12/25 열림 · 무과금")]            // 아직 안 열린 서버
    [InlineData("2023-01-01", "1/1 열림 · 1,450일째 · 무과금")]
    public void 열린_날을_못_읽으면_없다고_적는다(string open, string sub) =>
        Assert.Equal(sub, AccountViews.Sub(new CalcSettings { Open = open }, new HomeworkSettings(), Table, Today));

    [Fact]
    public void 횟수를_손으로_고친_계정은_직접_고름이라고_적는다()
    {
        var item = Table.Paid.First(i => i.Options.Count == 0 && i.Prices.Count > 1);
        var custom = HomeworkPlan.Step(Table, new HomeworkSettings(), item.Id, 1);
        Assert.Equal(HomeworkTable.CustomTier, HomeworkPlan.Normalize(Table, custom).Tier);
        Assert.EndsWith("직접 고름", AccountViews.Sub(new CalcSettings(), custom, Table, Today), StringComparison.Ordinal);
        var view = AccountViews.Build(new AppSettings { Homework = custom }, Table, Today, running: false);
        Assert.Equal(HomeworkTable.CustomTier, view.Tier);
        Assert.Contains("직접", view.TierSub, StringComparison.Ordinal);
        // 숙제 표를 못 읽었으면 단계는 안 적는다
        Assert.Equal("서버가 열린 날 없음", AccountViews.Sub(new CalcSettings(), custom, null, Today));
    }

    [Fact]
    public void 매크로가_도는_동안에는_바꾸기도_더하기도_지우기도_막는다()
    {
        var view = AccountViews.Build(Two(out _), Table, Today, running: true);
        Assert.True(view is { Locked: true, CanAdd: false, CanRemove: false });
        Assert.Equal(AccountViews.LockTip, view.AddTip);
    }

    [Fact]
    public void 계정이_하나면_지울_수_없고_이름표도_안_붙인다()
    {
        var one = AccountViews.Build(Old(), Table, Today, running: false);
        Assert.True(one is { Many: false, CanAdd: true, CanRemove: false });
        Assert.Equal("", AccountViews.Tag(Old()));
        Assert.Equal("일일 던전", AccountViews.Tagged(Old(), "일일 던전"));

        var s = Two(out _);
        Assert.Equal("본캐 · 일일 던전", AccountViews.Tagged(s, "일일 던전"));
        Assert.Equal("본캐", AccountViews.Tagged(s, ""));
    }

    [Theory]
    [InlineData("본캐", "본")]
    [InlineData("  alt", "A")]
    [InlineData("🙂웃음", "🙂")]
    [InlineData("", "?")]
    public void 아이콘만_보일_때는_이름의_첫_글자(string name, string initial) => Assert.Equal(initial, AccountViews.Initial(name));
}
