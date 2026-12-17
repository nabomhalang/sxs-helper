using Sxs.Core.Homework;
using Sxs.Core.Run;
using Sxs.Core.Vision;

namespace Sxs.Tests;

/// <summary>
/// 가짜 상점: 지도 게임(<see cref="AtlasGame"/>) 위에 구매 · 기부 · 확인 창의 숫자와 단추를 흉내 낸다.
/// 숫자는 지어낸 것 (값 사다리만 숙제 표의 공개 값). 글자 읽기도 가짜 — 지금 창의 상태를 글로 돌려준다.
/// </summary>
internal sealed class ShopGame : IShopTextReader
{
    public static readonly HomeworkTable Table = HomeworkTable.Load(Paint.DataDir);
    public static readonly ShopLayouts Shop = ShopLayouts.Load(Paint.DataDir);

    private static readonly Dictionary<string, (string Item, string Screen)> Dialogs = new()
    {
        ["buy_iron"] = ("realm_iron", "realm_iron"),
        ["buy_gold"] = ("realm_gold", "realm_gold"),
        ["buy_monster"] = ("realm_monster", "realm_monster"),
        ["buy_sand"] = ("realm_sand", "realm_sand"),
        ["buy_arena"] = ("arena_ticket", "arena"),
        ["buy_dungeon"] = ("dungeon_extra", "dungeon_room"),
        ["guild_donate"] = ("guild_donate", "guild_hall"),
    };

    public AtlasGame Game { get; }

    /// <summary>숙제마다 오늘 산 수 (창의 n).</summary>
    public Dictionary<string, int> Done { get; } = [];

    /// <summary>구매 창의 수량.</summary>
    public int Qty { get; private set; } = 1;

    /// <summary>게임의 n번째 값 (기본 = 숙제 표).</summary>
    public Func<string, int, int> PriceOf { get; set; } = Ladder;

    /// <summary>숙제 표의 값 (표가 모르는 번째는 지어낸 값 — 다 산 뒤 다시 열면 창에 다음 값이 보이니까).</summary>
    public static int Ladder(string item, int i) => Table.Item(item)!.Prices is var p && i < p.Count ? p[i] : 999;

    public bool PlusBroken { get; set; }

    /// <summary>던전 화면의 「일일 보상 수령 횟수: n/2」 (산 만큼 늘어난다).</summary>
    public int Reward { get; set; } = 2;

    /// <summary>던전 구매 창의 막대가 처음 놓이는 수 (끝에 놓인 채 열리는 것으로 해 볼 때 2).</summary>
    public int SlideStart { get; set; } = 1;

    /// <summary>사도 던전 화면의 횟수가 안 늘게.</summary>
    public bool RewardStuck { get; set; }

    /// <summary>사는 단추를 눌렀을 때 실제로 늘어나는 수 (기본 = 수량).</summary>
    public int? BuyAdds { get; set; }

    public bool ConfirmShows { get; set; } = true;
    public int? ConfirmLuna { get; set; }

    /// <summary>숫자를 못 읽게.</summary>
    public bool Garble { get; set; }

    /// <summary>앞으로 이만큼은 못 읽게 (창이 뜨는 도중).</summary>
    public int GarbleReads { get; set; }

    /// <summary>기부한 뒤 이만큼 읽을 때까지는 옛 횟수가 보임 (숫자가 늦게 바뀜).</summary>
    public int DonateLag { get; set; }

    private int _stale;

    /// <summary>무료 기부를 누른 뒤 이만큼은 모르는 화면이 찍힘 (바뀌는 도중).</summary>
    public int BlinkAfterFree { get; set; }

    private int _blink;

    /// <summary>산 것: 숙제 · 수량 · 합계.</summary>
    public List<(string Item, int Qty, int Total)> Buys { get; } = [];

    public int Confirms { get; private set; }
    private int _pending;

    public ShopGame(string start)
    {
        Game = new AtlasGame(start);
        Game.Extra = Press;
        var paint = Game.Emu.BeforeCapture!;
        Game.Emu.BeforeCapture = n =>
        {
            if (_blink <= 0)
            {
                paint(n);
                return;
            }
            _blink--;
            var keep = Game.Current;
            Game.Current = null;
            paint(n);
            Game.Current = keep;
        };
    }

    private static bool Near(int x, int y, int px, int py, int r) => Math.Abs(x - px) <= r && Math.Abs(y - py) <= r;

    private int N(string item) => Done.GetValueOrDefault(item);

    private int Total(string item) => Enumerable.Range(N(item), Qty).Sum(i => PriceOf(item, i));

    private bool Press(int x, int y)
    {
        string? cur = Game.Current;
        if (cur == "dungeon_room" && Near(x, y, 644, 1291, 10))
        {
            // 오늘 살 수 있는 만큼 다 샀으면 눌러도 그대로 (가설 — 실제로 어떤지는 아직 못 봤다)
            if (Done.GetValueOrDefault("dungeon_extra") >= 2) return true;
            Qty = Math.Min(SlideStart, 2 - N("dungeon_extra"));
            Game.Current = "buy_dungeon";
            return true;
        }
        if (cur == "buy_dungeon")
        {
            if (Near(x, y, 746, 803, 10)) Qty = Math.Min(Qty + (PlusBroken ? 0 : 1), 2 - N("dungeon_extra"));
            else if (Near(x, y, 153, 803, 10)) Qty = Math.Max(Qty - 1, 1);
            else if (Near(x, y, 614, 930, 20))
            {
                Buys.Add(("dungeon_extra", Qty, Total("dungeon_extra")));
                Done["dungeon_extra"] = N("dungeon_extra") + Qty;
                if (!RewardStuck) Reward += Qty;
                Qty = 1;
                Game.Current = "dungeon_room";
            }
            else if (Near(x, y, 285, 930, 25))
            {
                Qty = 1;
                Game.Current = "dungeon_room";
            }
            else return false;
            return true;
        }
        if (cur is not null && Dialogs.TryGetValue(cur, out var d) && d.Item != "guild_donate")
        {
            if (Near(x, y, 670, 874, 10))
            {
                if (!PlusBroken) Qty++;
                return true;
            }
            if (Near(x, y, 612, 1042, 20))
            {
                Buys.Add((d.Item, Qty, Total(d.Item)));
                Done[d.Item] = N(d.Item) + (BuyAdds ?? Qty);
                Qty = 1;
                Game.Current = d.Screen;
                return true;
            }
            if (Near(x, y, 284, 1042, 25))
            {
                Qty = 1;
                Game.Current = d.Screen;
                return true;
            }
            return false;
        }
        if (cur == "guild_donate" && Near(x, y, 450, 1177, 20))
        {
            int price = PriceOf("guild_donate", N("guild_donate"));
            Buys.Add(("guild_donate", 1, price));
            if (price == 0 || !ConfirmShows)
            {
                Done["guild_donate"] = N("guild_donate") + 1;
                _stale = DonateLag;
                if (price == 0) _blink = BlinkAfterFree;
            }
            else
            {
                _pending = price;
                Game.Current = "donate_confirm";
            }
            return true;
        }
        if (cur == "donate_confirm" && Near(x, y, 615, 920, 20))
        {
            Confirms++;
            Done["guild_donate"] = N("guild_donate") + 1;
            _stale = DonateLag;
            Game.Current = "guild_donate";
            return true;
        }
        return false;
    }

    public string Problem => "";

    public IReadOnlyList<string> Read(Picture frame, ShopField field)
    {
        if (GarbleReads > 0)
        {
            GarbleReads--;
            return ["", "", ""];
        }
        string text = Text(field);
        return [text, text, text];
    }

    private string Text(ShopField field)
    {
        string? cur = Game.Current;
        if (Garble || cur is null) return "";
        if (cur == "donate_confirm")
            return Shop.Dialog("donate_confirm")!.Field(ShopDialog.Luna) == field ? $"{ConfirmLuna ?? _pending}루나" : ""; // 주황 글자만 읽힘 (뒤의 진한 글은 안 읽힘)
        if (cur == "dungeon_room") return Shop.Dialog("dungeon_room")!.Field(ShopDialog.Reward) == field ? $"보상 수령 횟수: {Reward}/2" : "";
        if (!Dialogs.TryGetValue(cur, out var d)) return "";
        var item = Table.Item(d.Item)!;
        var read = Shop.Dialog(item.Buy!.Read)!;
        if (read.Field(ShopDialog.Count) == field)
        {
            int shown = N(d.Item);
            if (d.Item == "guild_donate" && _stale > 0)
            {
                _stale--;
                shown--;
            }
            return d.Item == "guild_donate" ? $"매일 기부 횟수: {shown}/{item.Limit}" : $"오늘 한정 구매: {shown}/{item.Limit}";
        }
        if (d.Item == "guild_donate")
        {
            int price = N(d.Item) < item.Limit ? PriceOf(d.Item, N(d.Item)) : -1;
            if (read.Field(ShopDialog.Free) == field) return price == 0 ? "무료 기부" : "기부";
            if (read.Field(ShopDialog.Price) == field) return price > 0 ? $"{price}" : "";
            return "";
        }
        if (N(d.Item) >= item.Limit) return ""; // 하루 최대에 닿은 창의 값 칸은 어떻게 보일지 모름 → 못 읽는 것으로
        return read.Field(ShopDialog.Price) == field ? $"{Total(d.Item)}" : "";
    }

    public HomeworkBuyer Buyer(BuyMode mode = BuyMode.Buy, bool unverified = true, IHomeworkLedger? ledger = null, DateTime? now = null, List<string>? said = null, HomeworkTable? table = null)
    {
        var clock = new VirtualClock(now ?? new DateTime(2026, 12, 12, 9, 0, 0));
        var random = new SystemRandom(3);
        Ledger = ledger ?? new MemoryLedger();
        var nav = new Navigator(new NavigatorParts { Emulator = Game.Emu, Atlas = AtlasGame.Map, Clock = clock, Random = random, Say = l => said?.Add(l) });
        return new HomeworkBuyer(new BuyerParts
        {
            Navigator = nav,
            Table = table ?? Table,
            Shop = Shop,
            Reader = this,
            Ledger = Ledger,
            Clock = clock,
            Random = random,
            Say = l => said?.Add(l),
            Mode = mode,
            AllowUnverified = unverified,
        });
    }

    public IHomeworkLedger Ledger { get; private set; } = new MemoryLedger();
}

public class HomeworkBuyerTests
{
    private static readonly DateOnly Day = new(2026, 12, 12);

    private static ItemOutcome Single(BuyOutcome outcome) => Assert.Single(outcome.Items);

    [Fact]
    public void 진짜_자료끼리_맞는다()
    {
        Assert.Empty(HomeworkBuyer.Check(ShopGame.Table, AtlasGame.Map, ShopGame.Shop));
        // 대신 살 수 있는 숙제 일곱 · 실제 게임에서 끝까지 본 것은 아레나 티켓뿐 (12-11)
        var buyable = ShopGame.Table.Paid.Where(p => p.Buy is not null).ToList();
        Assert.Equal(["realm_iron", "realm_gold", "realm_monster", "realm_sand", "dungeon_extra", "arena_ticket", "guild_donate"], buyable.Select(p => p.Id));
        Assert.Equal(["arena_ticket"], buyable.Where(p => p.Buy!.Verified).Select(p => p.Id));
    }

    [Fact]
    public async Task 철석_네_번을_수량을_맞춰_한_번에_산다()
    {
        var shop = new ShopGame("home");
        var outcome = await shop.Buyer().RunAsync([new BuyRequest("realm_iron", 4)]);
        var item = Single(outcome);
        Assert.Equal(ItemState.Done, item.State);
        Assert.Equal((4, 320), (item.Bought, item.Luna));
        Assert.Equal([("realm_iron", 4, 320)], shop.Buys);
        Assert.Equal(4, shop.Done["realm_iron"]);
        Assert.Equal("realm_iron", shop.Game.Current); // 창은 닫고 끝남
        Assert.Equal(320, outcome.Luna);
        Assert.Equal("", outcome.Stop);
        var ledger = shop.Ledger.Read();
        Assert.Equal(new LedgerEntry(Day, ledger[0].At, "realm_iron", Ledger.Tap, 0, 4, 320), ledger[0]);
        Assert.Equal((Ledger.Check, 4), (ledger[1].Step, ledger[1].Done));
    }

    [Fact]
    public async Task 이미_다_산_날은_열어_보고_닫기만_한다()
    {
        var shop = new ShopGame("realm_iron");
        shop.Done["realm_iron"] = 4;
        var item = Single(await shop.Buyer().RunAsync([new BuyRequest("realm_iron", 4)]));
        Assert.Equal(ItemState.Already, item.State);
        Assert.Empty(shop.Buys);
        Assert.Empty(shop.Ledger.Read());
        Assert.Equal("realm_iron", shop.Game.Current);
    }

    [Fact]
    public async Task 손으로_일부_산_날은_모자란_만큼만_산다()
    {
        var shop = new ShopGame("realm_gold");
        shop.Done["realm_gold"] = 2;
        var item = Single(await shop.Buyer().RunAsync([new BuyRequest("realm_gold", 4)]));
        Assert.Equal(ItemState.Done, item.State);
        Assert.Equal([("realm_gold", 2, 200)], shop.Buys); // 3 · 4번째 = 100 + 100
    }

    [Fact]
    public async Task 값이_표와_다르면_사지_않고_창을_닫는다()
    {
        var shop = new ShopGame("realm_iron") { PriceOf = (item, i) => ShopGame.Ladder(item, i) + 10 };
        var item = Single(await shop.Buyer().RunAsync([new BuyRequest("realm_iron", 4)]));
        Assert.Equal(ItemState.Skipped, item.State);
        Assert.Contains("값이 표와 달라요", item.Note, StringComparison.Ordinal);
        Assert.Empty(shop.Buys);
        Assert.Equal("realm_iron", shop.Game.Current);
    }

    [Fact]
    public async Task 수량이_안_올라가서_합계가_다르면_사지_않는다()
    {
        var shop = new ShopGame("realm_iron") { PlusBroken = true };
        var item = Single(await shop.Buyer().RunAsync([new BuyRequest("realm_iron", 4)]));
        Assert.Equal(ItemState.Skipped, item.State);
        Assert.Contains("합계가 생각과 달라요", item.Note, StringComparison.Ordinal);
        Assert.Empty(shop.Buys);
        Assert.Empty(shop.Ledger.Read());
    }

    [Fact]
    public async Task 숫자를_못_읽으면_사지_않는다()
    {
        var shop = new ShopGame("realm_iron") { Garble = true };
        var item = Single(await shop.Buyer().RunAsync([new BuyRequest("realm_iron", 4)]));
        Assert.Equal(ItemState.Skipped, item.State);
        Assert.Contains("못 읽었어요", item.Note, StringComparison.Ordinal);
        Assert.Empty(shop.Buys);
        Assert.Equal("realm_iron", shop.Game.Current);
    }

    [Fact]
    public async Task 장부엔_샀는데_창이_적게_보이면_멈춘다()
    {
        var shop = new ShopGame("realm_iron");
        var ledger = new MemoryLedger();
        ledger.Append(new LedgerEntry(Day, new DateTime(2026, 12, 12, 8, 30, 0), "realm_iron", Ledger.Tap, 0, 4, 320));
        var outcome = await shop.Buyer(ledger: ledger).RunAsync([new BuyRequest("realm_iron", 4)]);
        Assert.Equal(ItemState.Stopped, Single(outcome).State);
        Assert.Contains("장부엔", outcome.Stop, StringComparison.Ordinal);
        Assert.Empty(shop.Buys);
        Assert.Equal("realm_iron", shop.Game.Current); // 창은 닫고 멈춤
    }

    [Fact]
    public async Task 어제_장부는_오늘_상한에_안_들어간다()
    {
        var shop = new ShopGame("realm_iron");
        var ledger = new MemoryLedger();
        ledger.Append(new LedgerEntry(Day.AddDays(-1), new DateTime(2026, 12, 11, 9, 0, 0), "realm_iron", Ledger.Tap, 0, 4, 320));
        var item = Single(await shop.Buyer(ledger: ledger).RunAsync([new BuyRequest("realm_iron", 4)]));
        Assert.Equal(ItemState.Done, item.State);
    }

    [Fact]
    public async Task 합계가_천을_넘으면_나눠_산다()
    {
        var shop = new ShopGame("realm_sand");
        var outcome = await shop.Buyer().RunAsync([new BuyRequest("realm_sand", 10)]);
        Assert.Equal(ItemState.Done, Single(outcome).State);
        // 60+60+100+100+150+150+200 = 820 (8번째까지면 1,020) · 나머지 200+250+300 = 750
        Assert.Equal([("realm_sand", 7, 820), ("realm_sand", 3, 750)], shop.Buys);
        Assert.Equal(1570, outcome.Luna);
        Assert.All(shop.Buys, b => Assert.True(b.Total <= HomeworkBuyer.MaxTotal));
    }

    [Fact]
    public async Task 산_뒤_횟수가_생각과_다르면_멈춘다()
    {
        var shop = new ShopGame("realm_iron") { BuyAdds = 1 };
        var outcome = await shop.Buyer().RunAsync([new BuyRequest("realm_iron", 4), new BuyRequest("realm_gold", 2)]);
        Assert.Equal(ItemState.Stopped, outcome.Items[0].State);
        Assert.Single(outcome.Items); // 다음 숙제는 안 함
        Assert.Contains("다시 열어 보니", outcome.Stop, StringComparison.Ordinal);
        Assert.Single(shop.Buys);
        Assert.Equal("realm_iron", shop.Game.Current);
    }

    [Fact]
    public async Task 확인_전_흐름은_창에서는_안_한다()
    {
        var shop = new ShopGame("home");
        var item = Single(await shop.Buyer(unverified: false, table: HomeworkTables.Locked).RunAsync([new BuyRequest("realm_iron", 4)]));
        Assert.Equal(ItemState.Skipped, item.State);
        Assert.Empty(shop.Game.Emu.Presses);
        Assert.Empty(shop.Game.Emu.Keys);
    }

    [Fact]
    public async Task 시험_중인_흐름은_창에서도_한다()
    {
        var shop = new ShopGame("home");
        Assert.All(ShopGame.Table.Paid.Where(i => i.Buy is not null), i => Assert.True(HomeworkPlan.CanAutoBuy(i), i.Id));
        var item = Single(await shop.Buyer(unverified: false).RunAsync([new BuyRequest("realm_gold", 2)]));
        Assert.Equal((ItemState.Done, 2, 120), (item.State, item.Bought, item.Luna));
    }

    [Fact]
    public async Task 열어_보기만_하면_수량과_구매는_안_누른다()
    {
        var shop = new ShopGame("home");
        shop.Done["realm_monster"] = 1;
        var item = Single(await shop.Buyer(BuyMode.Open).RunAsync([new BuyRequest("realm_monster", 4)]));
        Assert.Equal(ItemState.Opened, item.State);
        Assert.Contains("1/20 · 다음 값 60 · 살 것 3번 = 260", item.Note, StringComparison.Ordinal);
        Assert.Empty(shop.Buys);
        Assert.Equal(1, shop.Qty);
        Assert.DoesNotContain(shop.Game.Emu.Presses, p => Math.Abs(p.X - 670) <= 20 && Math.Abs(p.Y - 874) <= 20);
        Assert.Empty(shop.Ledger.Read());
        Assert.Equal("realm_monster", shop.Game.Current);
    }

    [Fact]
    public async Task 여덟_시_앞뒤에는_아무것도_안_한다()
    {
        var shop = new ShopGame("home");
        var outcome = await shop.Buyer(now: new DateTime(2026, 12, 12, 7, 59, 30)).RunAsync([new BuyRequest("realm_iron", 4)]);
        Assert.Contains("초기화", outcome.Stop, StringComparison.Ordinal);
        Assert.Empty(outcome.Items);
        Assert.Empty(shop.Game.Emu.Presses);
    }

    [Fact]
    public async Task 창_대신_모르는_화면이_뜨면_더_안_누르고_멈춘다()
    {
        var shop = new ShopGame("realm_iron");
        shop.Game.Instead["buy_iron"] = null;
        var outcome = await shop.Buyer().RunAsync([new BuyRequest("realm_iron", 4)]);
        Assert.Equal(ItemState.Stopped, Single(outcome).State);
        Assert.Contains("모르는 화면", outcome.Stop, StringComparison.Ordinal);
        Assert.Single(shop.Game.Emu.Presses); // 창 여는 「+」 하나뿐
        Assert.Empty(shop.Game.Emu.Keys);
    }

    [Fact]
    public async Task 아레나에_들어가자_방어_보상_창이_떠도_닫고_산다()
    {
        var shop = new ShopGame("contest");
        shop.Game.Instead["arena"] = "arena_reward";
        // 방어 보상 창은 뒤로 키로 닫힘 (지도대로) — 다시 들어가는 것이 아니라서 Instead 를 거치지 않게
        shop.Game.Emu.OnKey = key =>
        {
            if (shop.Game.Current == "arena_reward" && key == 4) shop.Game.Current = "arena";
        };
        var item = Single(await shop.Buyer().RunAsync([new BuyRequest("arena_ticket", 3)]));
        Assert.Equal(ItemState.Done, item.State);
        Assert.Equal([("arena_ticket", 3, 45)], shop.Buys);
        Assert.Contains(4, shop.Game.Emu.Keys);
    }

    [Fact]
    public async Task 길드_기부_세_번은_무료_20_50()
    {
        var shop = new ShopGame("guild");
        var outcome = await shop.Buyer().RunAsync([new BuyRequest("guild_donate", 3)]);
        var item = Single(outcome);
        Assert.Equal(ItemState.Done, item.State);
        Assert.Equal((3, 70), (item.Bought, item.Luna));
        Assert.Equal(2, shop.Confirms);
        Assert.Equal(3, shop.Done["guild_donate"]);
        Assert.Equal("guild_hall", shop.Game.Current);
        Assert.Equal([0, 20, 50], shop.Ledger.Read().Where(e => e.Step == Ledger.Tap).Select(e => e.Luna));
    }

    [Fact]
    public async Task 창이_뜨는_도중이라_몇_장_못_읽어도_산다()
    {
        var shop = new ShopGame("realm_iron") { GarbleReads = 3 };
        var item = Single(await shop.Buyer().RunAsync([new BuyRequest("realm_iron", 4)]));
        Assert.Equal(ItemState.Done, item.State);
        Assert.Equal([("realm_iron", 4, 320)], shop.Buys);
    }

    [Fact]
    public async Task 기부_횟수가_늦게_바뀌어도_기다렸다_이어_간다()
    {
        var shop = new ShopGame("guild_hall") { DonateLag = 4 };
        var item = Single(await shop.Buyer().RunAsync([new BuyRequest("guild_donate", 3)]));
        Assert.Equal(ItemState.Done, item.State);
        Assert.Equal(3, shop.Done["guild_donate"]);
        Assert.Equal([0, 20, 50], shop.Buys.Select(b => b.Total));
    }

    [Fact]
    public async Task 무료_기부_뒤_바뀌는_도중의_화면은_넘긴다()
    {
        var shop = new ShopGame("guild_hall") { BlinkAfterFree = 2 };
        var item = Single(await shop.Buyer().RunAsync([new BuyRequest("guild_donate", 2)]));
        Assert.Equal(ItemState.Done, item.State);
        Assert.Equal([0, 20], shop.Buys.Select(b => b.Total));
    }

    [Fact]
    public async Task 기부_다섯_번을_끝까지_하고_다음_숙제로_간다()
    {
        var shop = new ShopGame("guild_hall");
        var outcome = await shop.Buyer().RunAsync([new BuyRequest("guild_donate", 5), new BuyRequest("realm_iron", 1)]);
        Assert.Equal("", outcome.Stop);
        Assert.Equal((ItemState.Done, 5, 370), (outcome.Items[0].State, outcome.Items[0].Bought, outcome.Items[0].Luna));
        Assert.Equal(ItemState.Done, outcome.Items[1].State);
        Assert.Equal(5, shop.Done["guild_donate"]);
    }

    [Fact]
    public async Task 아레나_여덟_번을_한_번에_산다()
    {
        var shop = new ShopGame("arena");
        var item = Single(await shop.Buyer().RunAsync([new BuyRequest("arena_ticket", 8)]));
        Assert.Equal(ItemState.Done, item.State);
        Assert.Equal([("arena_ticket", 8, 355)], shop.Buys);
    }

    [Theory]
    [InlineData("guild_donate", "guild_hall", 5)]
    [InlineData("arena_ticket", "arena", 8)]
    public async Task 하루_최대까지_한_날은_값을_못_읽어도_이미_했다고_한다(string id, string screen, int max)
    {
        var shop = new ShopGame(screen);
        shop.Done[id] = max;
        var item = Single(await shop.Buyer().RunAsync([new BuyRequest(id, max)]));
        Assert.Equal(ItemState.Already, item.State);
        Assert.Empty(shop.Buys);
        Assert.Equal(screen, shop.Game.Current);
    }

    [Fact]
    public async Task 기부_확인_창의_값이_다르면_취소하고_멈춘다()
    {
        var shop = new ShopGame("guild_hall") { ConfirmLuna = 200 };
        var outcome = await shop.Buyer().RunAsync([new BuyRequest("guild_donate", 3)]);
        Assert.Equal(ItemState.Stopped, Single(outcome).State);
        Assert.Contains("확인 창의 값", outcome.Stop, StringComparison.Ordinal);
        Assert.Equal(0, shop.Confirms);
        Assert.Equal(1, shop.Done["guild_donate"]); // 무료 한 번만
        Assert.Equal("guild_donate", shop.Game.Current); // 확인 창은 취소로 닫음
    }

    [Fact]
    public async Task 기부_확인_창이_안_뜨면_쓴_것으로_적고_그만한다()
    {
        var shop = new ShopGame("guild_hall") { ConfirmShows = false };
        var item = Single(await shop.Buyer().RunAsync([new BuyRequest("guild_donate", 3)]));
        Assert.Equal(ItemState.Skipped, item.State);
        Assert.Contains("확인 창이 안 떠서", item.Note, StringComparison.Ordinal);
        Assert.Equal(2, shop.Done["guild_donate"]);
        Assert.Equal([0, 20], shop.Ledger.Read().Where(e => e.Step == Ledger.Tap).Select(e => e.Luna));
        Assert.Equal("guild_hall", shop.Game.Current);
    }

    /// <summary>막대가 1개에 놓인 채 열리든 끝(2개)에 놓인 채 열리든 값을 보고 맞춘다.</summary>
    [Theory]
    [InlineData(1, 2, 250)]
    [InlineData(2, 2, 250)]
    [InlineData(1, 1, 100)]
    [InlineData(2, 1, 100)]
    public async Task 던전_보상_횟수를_막대로_맞춰_산다(int start, int want, int total)
    {
        var shop = new ShopGame("note") { SlideStart = start };
        var result = await shop.Buyer().RunAsync([new BuyRequest("dungeon_extra", want)]);
        Assert.Equal("", result.Stop);
        Assert.Equal([("dungeon_extra", want, total)], shop.Buys);
        Assert.Equal((ItemState.Done, want, total), (result.Items[0].State, result.Items[0].Bought, result.Items[0].Luna));
        Assert.Equal("dungeon_room", shop.Game.Current);
        Assert.Equal(want, shop.Ledger.Bought(new DateOnly(2026, 12, 12), "dungeon_extra"));
    }

    [Fact]
    public async Task 던전_보상_횟수를_하나_산_날은_하나만_더_산다()
    {
        var shop = new ShopGame("home") { Reward = 3 };
        shop.Done["dungeon_extra"] = 1;
        var result = await shop.Buyer().RunAsync([new BuyRequest("dungeon_extra", 2)]);
        Assert.Equal([("dungeon_extra", 1, 150)], shop.Buys);
        Assert.Equal(ItemState.Done, result.Items[0].State);
    }

    [Fact]
    public async Task 던전_보상_횟수를_다_산_날은_창이_안_열려도_다음_숙제로_간다()
    {
        var shop = new ShopGame("note");
        shop.Done["dungeon_extra"] = 2;
        var result = await shop.Buyer().RunAsync([new BuyRequest("dungeon_extra", 2), new BuyRequest("arena_ticket", 1)]);
        Assert.Equal("", result.Stop);
        Assert.Equal([ItemState.Skipped, ItemState.Done], result.Items.Select(i => i.State));
        Assert.Equal([("arena_ticket", 1, 10)], shop.Buys);
    }

    [Fact]
    public async Task 던전_횟수_더하기_그림이_없으면_안_누른다()
    {
        var shop = new ShopGame("note");
        shop.Game.HideMarks = true;
        var result = await shop.Buyer().RunAsync([new BuyRequest("dungeon_extra", 2)]);
        Assert.Equal(ItemState.Skipped, result.Items[0].State);
        Assert.Contains("「+」 가 안 보여요", result.Items[0].Note);
        Assert.Equal("dungeon_room", shop.Game.Current);
        Assert.Empty(shop.Buys);
    }

    [Fact]
    public async Task 던전_수량이_안_맞춰지면_사지_않는다()
    {
        var shop = new ShopGame("note") { PlusBroken = true };
        var result = await shop.Buyer().RunAsync([new BuyRequest("dungeon_extra", 2)]);
        Assert.Equal(ItemState.Skipped, result.Items[0].State);
        Assert.Contains("합계가 생각과 달라요", result.Items[0].Note);
        Assert.Empty(shop.Buys);
    }

    [Fact]
    public async Task 던전_산_뒤_횟수가_안_늘면_멈춘다()
    {
        var shop = new ShopGame("note") { RewardStuck = true };
        var result = await shop.Buyer().RunAsync([new BuyRequest("dungeon_extra", 2), new BuyRequest("arena_ticket", 1)]);
        Assert.Contains("산 뒤 받을 횟수가 2", result.Stop);
        Assert.Single(result.Items);
        Assert.Equal([("dungeon_extra", 2, 250)], shop.Buys);
    }

    [Fact]
    public async Task 두_숙제를_차례로_한다()
    {
        var shop = new ShopGame("home");
        var outcome = await shop.Buyer().RunAsync([new BuyRequest("guild_donate", 2), new BuyRequest("realm_gold", 2)]);
        Assert.All(outcome.Items, i => Assert.Equal(ItemState.Done, i.State));
        Assert.Equal(20 + 120, outcome.Luna);
        Assert.Equal("realm_gold", shop.Game.Current);
    }

    [Fact]
    public async Task 장부를_못_읽으면_사지_않는다()
    {
        var shop = new ShopGame("realm_iron");
        var outcome = await shop.Buyer(ledger: new BrokenLedger()).RunAsync([new BuyRequest("realm_iron", 4)]);
        Assert.Contains("장부", outcome.Stop, StringComparison.Ordinal);
        Assert.Empty(shop.Game.Emu.Presses);
    }

    private sealed class BrokenLedger : IHomeworkLedger
    {
        public IReadOnlyList<LedgerEntry> Read() => throw new IOException("산 것 장부의 1번째 줄을 못 읽었어요");
        public void Append(LedgerEntry entry) => throw new IOException("못 씀");
    }
}

public class LedgerTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sxs-ledger-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData("2026-12-12 07:59:59", "2026-12-11")]
    [InlineData("2026-12-12 08:00:00", "2026-12-12")]
    [InlineData("2026-12-13 03:00:00", "2026-12-12")]
    public void 게임_날짜는_여덟_시에_바뀐다(string now, string day) =>
        Assert.Equal(DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture), Ledger.GameDay(DateTime.Parse(now, System.Globalization.CultureInfo.InvariantCulture), 8));

    [Theory]
    [InlineData("07:57:59", false)]
    [InlineData("07:58:00", true)]
    [InlineData("08:00:59", true)]
    [InlineData("08:01:00", false)]
    public void 초기화_앞뒤(string time, bool near) =>
        Assert.Equal(near, HomeworkBuyer.NearReset(DateTime.Parse("2026-12-12 " + time, System.Globalization.CultureInfo.InvariantCulture), 8));

    [Fact]
    public void 파일_장부는_덧붙이고_다시_읽는다()
    {
        var path = Path.Combine(_dir, "sub", "homework.jsonl");
        var ledger = new FileLedger(path);
        Assert.Empty(ledger.Read());
        var a = new LedgerEntry(new DateOnly(2026, 12, 12), new DateTime(2026, 12, 12, 8, 2, 0), "realm_iron", Ledger.Tap, 0, 4, 320);
        var b = new LedgerEntry(new DateOnly(2026, 12, 12), new DateTime(2026, 12, 12, 8, 2, 9), "realm_iron", Ledger.Check, 4, 0, 0);
        ledger.Append(a);
        ledger.Append(b);
        Assert.Equal([a, b], new FileLedger(path).Read());
        Assert.Equal(4, ledger.Bought(new DateOnly(2026, 12, 12), "realm_iron"));
        Assert.Equal(320, ledger.Spent(new DateOnly(2026, 12, 12), ["realm_iron", "realm_gold"]));
        Assert.Equal(0, ledger.Bought(new DateOnly(2026, 12, 13), "realm_iron"));
    }

    [Fact]
    public void 이상한_줄이_있으면_못_읽었다고_한다()
    {
        var path = Path.Combine(_dir, "homework.jsonl");
        File.WriteAllText(path, "{\"day\":\"2026-12-12\"\n이상한 줄\n");
        var e = Assert.Throws<IOException>(() => new FileLedger(path).Read());
        Assert.Contains("1번째 줄", e.Message, StringComparison.Ordinal);
    }
}
