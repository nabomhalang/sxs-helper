using Sxs.Core.Run;
using Sxs.Core.Screens;
using Sxs.Core.Vision;

namespace Sxs.Core.Homework;

/// <summary>대신 사기를 어디까지 하나.</summary>
public enum BuyMode
{
    /// <summary>찾아가서 창을 열고 숫자를 읽은 뒤 닫기만 (사는 단추 · 수량 「+」 · 확인은 안 누름).</summary>
    Open,

    /// <summary>실제로 산다.</summary>
    Buy,
}

/// <summary>숙제 하나를 그날 몇 번까지 (창에서 고른 횟수).</summary>
public sealed record BuyRequest(string Item, int Want);

public enum ItemState
{
    /// <summary>고른 횟수까지 샀다.</summary>
    Done,

    /// <summary>창을 보니 이미 고른 횟수만큼 했다 (산 것 없음).</summary>
    Already,

    /// <summary>열어 보기만 했다.</summary>
    Opened,

    /// <summary>창의 숫자가 생각과 달라서 그 숙제는 그만했다 (창은 닫음).</summary>
    Skipped,

    /// <summary>여기서 전부 멈췄다.</summary>
    Stopped,
}

/// <param name="Bought">이번에 산 수 · Luna = 이번에 쓴 루나.</param>
/// <param name="Note">사람이 읽을 한 줄 (무엇을 봤고 왜 그랬는지).</param>
public sealed record ItemOutcome(string Item, ItemState State, int Bought, int Luna, string Note);

/// <param name="Stop">전부 멈춘 까닭 (끝까지 했으면 빈칸).</param>
public sealed record BuyOutcome(IReadOnlyList<ItemOutcome> Items, int Luna, string Stop);

public sealed record BuyerParts
{
    public required Navigator Navigator { get; init; }
    public required HomeworkTable Table { get; init; }
    public required ShopLayouts Shop { get; init; }
    public required IShopTextReader Reader { get; init; }
    public required IHomeworkLedger Ledger { get; init; }
    public required IClock Clock { get; init; }
    public required IRandom Random { get; init; }
    public required Action<string> Say { get; init; }
    public Func<bool> StopRequested { get; init; } = () => false;
    public BuyMode Mode { get; init; } = BuyMode.Open;

    /// <summary>실제 게임에서 아직 끝까지 안 봤고 시험 중도 아닌 흐름도 할지. **창(앱)은 늘 false** — 만드는 사람 도구에서 자기야가 볼 때만.</summary>
    public bool AllowUnverified { get; init; }
}

/// <summary>
/// 일일 숙제 대신 사기. 숙제마다: 지도로 그 화면까지 가서 → 창을 열고 → 「n/N」 과 값을 두 번 찍어 읽고 → 고른 횟수 − n 만큼만 산다.
/// 안전 규칙 (docs: 일일 숙제 계획 V5d):
/// <list type="bullet">
/// <item>숫자를 못 읽거나 두 번 읽은 것이 다르면 안 산다 (창을 닫음). 하루 최대(N) · 다음 값이 표와 다르면 안 산다.</item>
/// <item>수량을 맞춘 뒤 **합계 = 값 사다리 그 구간 합** 일 때만 누른다. 합계는 세 자리까지만 (값 칸을 세 자리로 재 둠) — 넘으면 나눠 산다.</item>
/// <item>장부(두 번째 상한): 이 앱이 오늘 산 수가 창의 n 보다 많으면 멈춘다 (n 을 잘못 읽었을 수 있음). 장부는 **누르기 직전**에 적는다.</item>
/// <item>한 번 실행의 루나 상한 = 고른 숙제들의 그날 값 합 − 오늘 이미 쓴 것.</item>
/// <item>누르기 직전에 한 번 더 그 창인지 본다 (제목 조각 — 재료 비경 네 곳은 숫자가 같아서 제목만이 가른다).</item>
/// <item>산 뒤에는 창을 다시 열어 n 이 산 만큼 늘었는지 본다. 아니면 멈춘다.</item>
/// <item>모르는 화면 · 생각과 다른 창이면 아무것도 안 누르고 멈춘다. 08시 초기화 앞뒤에는 안 한다.</item>
/// </list>
/// </summary>
public sealed class HomeworkBuyer(BuyerParts parts)
{
    /// <summary>한 번에 누르는 합계의 끝 (구매 창 값 칸을 세 자리로 재 뒀다 — data/shop.toml).</summary>
    public const int MaxTotal = 999;

    /// <summary>08시 초기화 앞 · 뒤로 안 하는 시간.</summary>
    public static readonly TimeSpan BeforeReset = TimeSpan.FromMinutes(2), AfterReset = TimeSpan.FromMinutes(1);

    private readonly BuyerParts _p = parts;
    private Navigator Nav => _p.Navigator;
    private Atlas Map => _p.Navigator.Atlas;

    private DateOnly _day;
    private int _cap, _spent;
    private int _bought, _luna;

    /// <summary>여기서 전부 멈춤 (Message = 까닭).</summary>
    private sealed class StopRun(string why) : Exception(why);

    /// <summary>08시 초기화 앞뒤(07:58 ~ 08:01)인가.</summary>
    public static bool NearReset(DateTime now, int resetHour)
    {
        var reset = TimeSpan.FromHours(resetHour);
        var t = now.TimeOfDay;
        return t >= reset - BeforeReset && t < reset + AfterReset;
    }

    /// <summary>그 숙제를 그날 n번째부터 count 번 사는 값 (모르는 번째는 빼고).</summary>
    public static int Cost(IReadOnlyList<int> ladder, int from, int count) => ladder.Skip(from).Take(count).Sum();

    /// <summary>자료끼리 맞는지 (숙제 흐름의 화면 · 창이 지도에 있고 길이 이어지는지 · 읽을 칸이 shop.toml 에 있는지). 틀리면 까닭들.</summary>
    public static IReadOnlyList<string> Check(HomeworkTable table, Atlas atlas, ShopLayouts shop)
    {
        var problems = new List<string>();
        foreach (var item in table.Paid)
        {
            if (item.Buy is not { } b) continue;
            string at = $"숙제 {item.Id}";
            if (atlas.Get(b.Screen) is not { } screen) problems.Add($"{at}: 화면 {b.Screen} 이 지도에 없어요");
            else if (screen.Links.All(l => l.To != b.Dialog)) problems.Add($"{at}: 지도의 {b.Screen} 에서 {b.Dialog} 로 가는 길이 없어요");
            if (atlas.Get(b.Dialog) is not { } dialog) problems.Add($"{at}: 창 {b.Dialog} 이 지도에 없어요");
            else if (!dialog.IsPopup || dialog.Back is null) problems.Add($"{at}: 창 {b.Dialog} 은 닫는 법이 있는 팝업이어야 해요");
            else if (dialog.Back.To != b.Screen) problems.Add($"{at}: 창 {b.Dialog} 을 닫으면 {b.Screen} 으로 가야 해요");
            if (shop.Dialog(b.Read) is not { } read) problems.Add($"{at}: shop.toml 에 {b.Read} 가 없어요");
            else if (read.Field(ShopDialog.Count) is null || (read.Field(ShopDialog.Price) is null && read.Field(ShopDialog.Free) is null))
                problems.Add($"{at}: shop.toml 의 {b.Read} 에 count 와 price 가 있어야 해요");
            if (b.Kind == BuyKind.Slide && shop.Dialog(b.Room!)?.Field(ShopDialog.Reward) is null) problems.Add($"{at}: shop.toml 의 {b.Room} 에 reward 가 있어야 해요");
            if (b.Kind == BuyKind.Donate)
            {
                if (atlas.Get(b.Confirm!) is not { IsPopup: true, Back: { } cb }) problems.Add($"{at}: 확인 창 {b.Confirm} 이 지도에 닫는 법이 있는 팝업으로 없어요");
                else if (cb.To != b.Dialog) problems.Add($"{at}: 확인 창 {b.Confirm} 을 닫으면 {b.Dialog} 로 가야 해요");
                if (shop.Dialog(b.ConfirmRead!)?.Field(ShopDialog.Luna) is null) problems.Add($"{at}: shop.toml 의 {b.ConfirmRead} 에 luna 가 있어야 해요");
            }
        }
        return problems;
    }

    public async Task<BuyOutcome> RunAsync(IReadOnlyList<BuyRequest> requests, CancellationToken ct = default)
    {
        var outcomes = new List<ItemOutcome>();
        var now = _p.Clock.Now;
        if (NearReset(now, _p.Table.ResetHour))
            return Stopped(outcomes, $"{_p.Table.ResetHour:00}시 초기화 앞뒤({(TimeSpan.FromHours(_p.Table.ResetHour) - BeforeReset):hh\\:mm} ~ {(TimeSpan.FromHours(_p.Table.ResetHour) + AfterReset):hh\\:mm})에는 안 해요");
        if (Check(_p.Table, Map, _p.Shop) is { Count: > 0 } problems) return Stopped(outcomes, "자료가 서로 안 맞아요: " + problems[0]);
        _day = Ledger.GameDay(now, _p.Table.ResetHour);
        _spent = 0;

        // 루나 상한 = 이번에 실제로 할 숙제들의 그날 값 합 − 오늘 이 앱이 그 숙제들에 이미 쓴 것
        var runnable = requests.Where(r => WhyNot(r) is null).ToList();
        try
        {
            _cap = runnable.Sum(r => Cost(_p.Table.Item(r.Item)!.Prices, 0, r.Want)) - _p.Ledger.Spent(_day, runnable.Select(r => r.Item));
        }
        catch (IOException e)
        {
            return Stopped(outcomes, e.Message + " — 사지 않아요");
        }

        foreach (var request in requests)
        {
            if (WhyNot(request) is { } skip)
            {
                outcomes.Add(new ItemOutcome(request.Item, ItemState.Skipped, 0, 0, skip));
                continue;
            }
            var item = _p.Table.Item(request.Item)!;
            var buy = item.Buy!;

            _bought = 0;
            _luna = 0;
            _p.Say($"{item.Name} — 오늘 {request.Want}번까지");
            try
            {
                var outcome = buy.Kind switch
                {
                    BuyKind.Donate => await DonateAsync(item, buy, request.Want, ct),
                    BuyKind.Slide => await SlideAsync(item, buy, request.Want, ct),
                    _ => await BuyAsync(item, buy, request.Want, ct),
                };
                _p.Say($"  → {outcome.Note}");
                outcomes.Add(outcome);
            }
            catch (StopRun stop)
            {
                outcomes.Add(new ItemOutcome(item.Id, ItemState.Stopped, _bought, _luna, stop.Message));
                return Stopped(outcomes, stop.Message);
            }
            catch (IOException e)
            {
                string why = e.Message + " — 멈춰요";
                outcomes.Add(new ItemOutcome(item.Id, ItemState.Stopped, _bought, _luna, why));
                return Stopped(outcomes, why);
            }
        }
        return new BuyOutcome(outcomes, _spent, "");
    }

    /// <summary>이 숙제를 이번에 안 하는 까닭 (할 거면 null). 아무것도 누르기 전에 정한다.</summary>
    private string? WhyNot(BuyRequest request)
    {
        if (_p.Table.Item(request.Item) is not { } item) return "숙제 표에 없는 숙제예요";
        if (item.Buy is not { } buy) return "대신 살 수 없는 숙제예요";
        if (!buy.Open && !_p.AllowUnverified) return "실제 게임에서 아직 확인하지 않은 흐름이라 안 해요";
        if (request.Want <= 0 || request.Want > item.Prices.Count) return $"고른 횟수({request.Want})가 1 ~ {item.Prices.Count} 가 아니에요";
        return null;
    }

    /// <summary>「n/N」 만 보면 되는 읽기 (이미 다 했는지 · 산 뒤 늘었는지). 하루 최대에 닿은 창은 값이 어떻게 보일지 몰라서 값을 안 기다린다.</summary>
    private static bool CountRead(ShopRead r) => r.Count is not null;

    private BuyOutcome Stopped(List<ItemOutcome> outcomes, string why)
    {
        _p.Say($"멈춰요: {why}");
        return new BuyOutcome(outcomes, _spent, why);
    }

    // ── 재료 비경 · 아레나 티켓: 수량을 맞추고 합계 단추 한 번 ──

    private async Task<ItemOutcome> BuyAsync(HomeworkItem item, HomeworkBuy buy, int want, CancellationToken ct)
    {
        var shop = _p.Shop.Dialog(buy.Read)!;
        var ladder = item.Prices;
        await OpenAsync(buy, ct);
        while (true)
        {
            await StopIfAskedAsync(buy, ct);
            var r = await ReadAsync(buy.Dialog, shop, ct, CountRead);
            if (r?.Count is not { } count) return await SkipAsync(item, buy, "창의 「n/N」 을 못 읽었어요", ct);
            if (count.Limit != item.Limit) return await SkipAsync(item, buy, $"창의 하루 최대({count.Limit})가 표({item.Limit})와 달라요", ct);
            int n = count.Done, need = want - n;
            if (need <= 0) return await FinishAsync(item, buy, count, ct);
            await CheckLedgerAsync(item, buy, n, ct);
            if (n >= ladder.Count) return await SkipAsync(item, buy, $"{n + 1}번째 값을 몰라요 ({count})", ct);
            if (r.Price is null) r = await ReadAsync(buy.Dialog, shop, ct);
            if (r?.Count != count || r.Price is not { } price) return await SkipAsync(item, buy, $"창의 값을 못 읽었어요 ({count})", ct);
            if (price != ladder[n]) return await SkipAsync(item, buy, $"값이 표와 달라요 ({count} · 창 {price} · 표 {ladder[n]})", ct);
            if (_p.Mode == BuyMode.Open)
            {
                await CloseAsync(buy.Dialog, ct);
                return new ItemOutcome(item.Id, ItemState.Opened, 0, 0, $"{count} · 다음 값 {price} · 살 것 {need}번 = {Cost(ladder, n, need)} 루나 (열어 보기만 했어요)");
            }

            // 이번에 살 수: 남은 것 · 값을 아는 데까지 · 합계 세 자리까지 · 루나 상한까지
            int k = 0, total = 0;
            while (k < need && n + k < ladder.Count && total + ladder[n + k] <= MaxTotal && _spent + total + ladder[n + k] <= _cap)
                total += ladder[n + k++];
            if (k == 0) return await SkipAsync(item, buy, $"이번 실행의 루나 상한({_cap})에 닿았어요", ct);

            for (int i = 1; i < k; i++)
            {
                await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 300, 650)), ct);
                await Nav.TapAsync(buy.Plus!.Value.X, buy.Plus.Value.Y, 6, 6, ct);
            }
            if (k > 1)
            {
                _p.Say($"  수량 「+」 {k - 1}번");
                await Pause(600, ct);
            }
            var check = await ReadAsync(buy.Dialog, shop, ct);
            if (check?.Count != count || check.Price != total)
                return await SkipAsync(item, buy, $"수량을 맞춘 뒤 합계가 생각과 달라요 (창 {check?.Price?.ToString() ?? "?"} · 생각 {k}번 = {total})", ct);

            await TapBuyAsync(item, buy, buy.Button, 12, 8, n, k, total, $"구매 {k}번 · {total} 루나", ct);

            // 창이 닫히고 그 화면으로 (산 뒤 받은 것을 알리는 띠는 누르기를 막지 않는다)
            var after = await Nav.WaitAsync(8000, buy.Dialog, ct);
            if (after.Screen?.Id != buy.Screen) throw new StopRun(Unexpected("산 뒤", after.Screen, buy.Screen));
            await Pause(700, ct);
            await OpenAsync(buy, ct);
            var again = await ReadAsync(buy.Dialog, shop, ct, CountRead);
            int? seen = again?.Count?.Done;
            _p.Ledger.Append(new LedgerEntry(_day, _p.Clock.Now, item.Id, Ledger.Check, seen ?? -1, 0, 0));
            if (seen != n + k)
            {
                await CloseAsync(buy.Dialog, ct);
                throw new StopRun($"산 뒤 다시 열어 보니 횟수가 {seen?.ToString() ?? "?"} 이에요 (생각 {n + k}) — 멈춰요");
            }
        }
    }

    // ── 일일 던전 보상 횟수: 수량 막대를 맞추고 단추 한 번 · 산 뒤에는 던전 화면의 횟수로 확인 ──

    private async Task<ItemOutcome> SlideAsync(HomeworkItem item, HomeworkBuy buy, int want, CancellationToken ct)
    {
        var shop = _p.Shop.Dialog(buy.Read)!;
        var room = _p.Shop.Dialog(buy.Room!)!;
        var ladder = item.Prices;
        ItemOutcome NotOpened(string why) => new(item.Id, ItemState.Skipped, 0, 0, why + " — 그 숙제는 그만했어요");

        await ReachAsync(buy, ct);
        // 여는 단추(⊕)는 늘 있지 않다: 받을 횟수를 다 쓴 날에는 안 보인다
        if (!await MarkShownAsync(buy, ct)) return NotOpened("던전 화면에 횟수 「+」 가 안 보여요 (오늘 받을 횟수를 이미 다 썼을 때 그래요)");
        if ((await ReadAsync(buy.Screen, room, ct, r => r.Reward is not null))?.Reward is not { } before) return NotOpened("던전 화면의 「일일 보상 수령 횟수」 를 못 읽었어요");
        if (!await TryOpenAsync(buy, ct)) return NotOpened("「+」 를 눌러도 구매 창이 안 열려요 (오늘 살 수 있는 만큼 이미 샀을 수 있어요)");

        await StopIfAskedAsync(buy, ct);
        var r = await ReadAsync(buy.Dialog, shop, ct, CountRead);
        if (r?.Count is not { } count) return await SkipAsync(item, buy, "창의 「n/N」 을 못 읽었어요", ct);
        if (count.Limit != item.Limit) return await SkipAsync(item, buy, $"창의 하루 최대({count.Limit})가 표({item.Limit})와 달라요", ct);
        int n = count.Done, k = want - n;
        if (k <= 0) return await FinishAsync(item, buy, count, ct);
        await CheckLedgerAsync(item, buy, n, ct);
        if (r.Price is null) r = await ReadAsync(buy.Dialog, shop, ct);
        if (r?.Count != count || r.Price is not { } price) return await SkipAsync(item, buy, $"창의 값을 못 읽었어요 ({count})", ct);
        // 막대가 몇 개에 놓인 채로 열리는지는 값으로 안다 (값 사다리의 합은 개수마다 다르다)
        int at = Enumerable.Range(1, ladder.Count - n).FirstOrDefault(q => Cost(ladder, n, q) == price);
        if (at == 0) return await SkipAsync(item, buy, $"값이 표와 달라요 ({count} · 창 {price} · 표 {ladder[n]}부터)", ct);
        int total = Cost(ladder, n, k);
        if (_p.Mode == BuyMode.Open)
        {
            await CloseAsync(buy.Dialog, ct);
            return new ItemOutcome(item.Id, ItemState.Opened, 0, 0, $"{count} · 창 값 {price} · 살 것 {k}번 = {total} 루나 (열어 보기만 했어요)");
        }
        if (total > MaxTotal || _spent + total > _cap) return await SkipAsync(item, buy, $"이번 실행의 루나 상한({_cap})에 닿았어요", ct);

        var (x, y) = (k > at ? buy.Plus : buy.Minus)!.Value;
        for (int i = 0; i < Math.Abs(k - at); i++)
        {
            await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 300, 650)), ct);
            await Nav.TapAsync(x, y, 6, 6, ct);
        }
        if (k != at)
        {
            _p.Say($"  수량 「{(k > at ? "+" : "−")}」 {Math.Abs(k - at)}번");
            await Pause(600, ct);
        }
        var check = await ReadAsync(buy.Dialog, shop, ct);
        if (check?.Count != count || check.Price != total)
            return await SkipAsync(item, buy, $"수량을 맞춘 뒤 합계가 생각과 달라요 (창 {check?.Price?.ToString() ?? "?"} · 생각 {k}번 = {total})", ct);

        await TapBuyAsync(item, buy, buy.Button, 12, 8, n, k, total, $"구매 {k}번 · {total} 루나", ct);
        var after = await Nav.WaitAsync(8000, buy.Dialog, ct);
        if (after.Screen?.Id != buy.Screen) throw new StopRun(Unexpected("산 뒤", after.Screen, buy.Screen));

        int? seen = null;
        for (int i = 0; i < 3 && seen != before + k; i++)
        {
            await Pause(700, ct);
            seen = (await ReadAsync(buy.Screen, room, ct, r => r.Reward is not null))?.Reward;
        }
        bool ok = seen == before + k;
        _p.Ledger.Append(new LedgerEntry(_day, _p.Clock.Now, item.Id, Ledger.Check, ok ? n + k : -1, 0, 0));
        if (!ok) throw new StopRun($"산 뒤 받을 횟수가 {seen?.ToString() ?? "?"} 이에요 (생각 {before + k}) — 멈춰요");
        return new ItemOutcome(item.Id, ItemState.Done, _bought, _luna, $"{_bought}번 · {_luna} 루나 샀어요 (받을 횟수 {before} → {seen})");
    }

    /// <summary>여는 단추 그림이 보이나 (지도의 marks · 없는 길이면 늘 보이는 것으로). 바뀌는 도중일 수 있어 몇 번 본다.</summary>
    private async Task<bool> MarkShownAsync(HomeworkBuy buy, CancellationToken ct)
    {
        if (Map.Get(buy.Screen)!.Marks.GetValueOrDefault(buy.Dialog) is not { } mark) return true;
        for (int i = 0; i < 3; i++)
        {
            if (i > 0) await Pause(600, ct);
            var look = await Nav.LookAsync(ct);
            if (look.Screen?.Id == buy.Screen && Matcher.Diff(look.Frame!, mark.Picture, mark.X, mark.Y) <= Atlas.Threshold) return true;
        }
        return false;
    }

    // ── 길드 기부: 한 번씩 · 루나가 드는 번째엔 확인 창 ──

    private async Task<ItemOutcome> DonateAsync(HomeworkItem item, HomeworkBuy buy, int want, CancellationToken ct)
    {
        var shop = _p.Shop.Dialog(buy.Read)!;
        var confirmShop = _p.Shop.Dialog(buy.ConfirmRead!)!;
        var ladder = item.Prices;
        await OpenAsync(buy, ct);
        while (true)
        {
            await StopIfAskedAsync(buy, ct);
            var r = await ReadAsync(buy.Dialog, shop, ct, CountRead);
            if (r?.Count is not { } count) return await SkipAsync(item, buy, "창의 「n/N」 을 못 읽었어요", ct);
            if (count.Limit != item.Limit) return await SkipAsync(item, buy, $"창의 하루 최대({count.Limit})가 표({item.Limit})와 달라요", ct);
            int n = count.Done, need = want - n;
            if (need <= 0) return await FinishAsync(item, buy, count, ct);
            await CheckLedgerAsync(item, buy, n, ct);
            if (n >= ladder.Count) return await SkipAsync(item, buy, $"{n + 1}번째 값을 몰라요 ({count})", ct);
            if (r.Price is null) r = await ReadAsync(buy.Dialog, shop, ct);
            if (r?.Count != count || r.Price is not { } price) return await SkipAsync(item, buy, $"단추 값을 못 읽었어요 ({count})", ct);
            if (price != ladder[n]) return await SkipAsync(item, buy, $"단추 값이 표와 달라요 ({count} · 창 {Shown(price)} · 표 {Shown(ladder[n])})", ct);
            if (_p.Mode == BuyMode.Open)
            {
                await CloseAsync(buy.Dialog, ct);
                return new ItemOutcome(item.Id, ItemState.Opened, 0, 0, $"{count} · 다음 {Shown(price)} · 할 것 {need}번 = {Cost(ladder, n, need)} 루나 (열어 보기만 했어요)");
            }
            if (_spent + price > _cap) return await SkipAsync(item, buy, $"이번 실행의 루나 상한({_cap})에 닿았어요", ct);

            await TapBuyAsync(item, buy, buy.Button, 12, 8, n, 1, price, price == 0 ? "무료 기부" : $"기부 {price}", ct);

            if (price == 0)
            {
                await Pause(900, ct);
                var look = await Nav.WaitAsync(3000, null, ct); // 바뀌는 도중의 한 장은 넘기고 아는 화면이 나올 때까지
                if (look.Screen?.Id == buy.Confirm)
                {
                    await CloseAsync(buy.Confirm!, ct);
                    throw new StopRun("무료 기부인데 확인 창이 떴어요 — 취소하고 멈춰요");
                }
                if (look.Screen?.Id != buy.Dialog) throw new StopRun(Unexpected("무료 기부 뒤", look.Screen, buy.Dialog));
            }
            else
            {
                var look = await Nav.WaitAsync(4000, buy.Dialog, ct);
                if (look.Screen?.Id == buy.Dialog)
                {
                    // 확인 창 없이 지나갔다 — 「이번 접속 중에 그만보기」 가 켜져 있으면 누르자마자 쓴다 (장부엔 이미 적음)
                    var seenNow = await ReadChangedAsync(buy.Dialog, shop, n, ct);
                    _p.Ledger.Append(new LedgerEntry(_day, _p.Clock.Now, item.Id, Ledger.Check, seenNow?.Count?.Done ?? -1, 0, 0));
                    await CloseAsync(buy.Dialog, ct);
                    return new ItemOutcome(item.Id, ItemState.Skipped, _bought, _luna,
                        $"확인 창이 안 떠서 그만했어요 (게임의 「이번 접속 중에 그만보기」 가 켜져 있으면 확인 없이 바로 써요 · 쓴 것으로 적었어요)");
                }
                if (look.Screen?.Id != buy.Confirm) throw new StopRun(Unexpected($"기부 {price} 뒤", look.Screen, buy.Confirm!));
                var c = await ReadAsync(buy.Confirm!, confirmShop, ct, r => r.Luna is not null);
                if (c?.Luna != price)
                {
                    await CloseAsync(buy.Confirm!, ct);
                    throw new StopRun($"확인 창의 값이 생각과 달라요 (창 {c?.Luna?.ToString() ?? "?"} · 생각 {price}) — 취소하고 멈춰요");
                }
                await Pause(700, ct);
                if ((await Nav.LookAsync(ct)).Screen?.Id != buy.Confirm) throw new StopRun("「확인」 누르기 직전에 확인 창이 바뀌었어요 — 멈춰요");
                _p.Say($"  확인 {price} 루나 누름 ({await Nav.TapAsync(buy.ConfirmOk!.Value.X, buy.ConfirmOk.Value.Y, 12, 8, ct)})");
                var back = await Nav.WaitAsync(5000, buy.Confirm, ct);
                if (back.Screen?.Id != buy.Dialog) throw new StopRun(Unexpected("확인 뒤", back.Screen, buy.Dialog));
            }

            await Pause(600, ct);
            var again = await ReadChangedAsync(buy.Dialog, shop, n, ct);
            int? seen = again?.Count?.Done;
            _p.Ledger.Append(new LedgerEntry(_day, _p.Clock.Now, item.Id, Ledger.Check, seen ?? -1, 0, 0));
            if (seen != n + 1)
            {
                await CloseAsync(buy.Dialog, ct);
                throw new StopRun($"기부 뒤 횟수가 {seen?.ToString() ?? "?"} 이에요 (생각 {n + 1}) — 멈춰요");
            }
        }
    }

    // ── 공통 ──

    private static string Shown(int price) => price == 0 ? "무료" : $"{price}";

    /// <summary>
    /// 사는 단추 누르기: 08시 앞뒤 · 날짜가 바뀌었으면 멈춤 → 그 창인지 한 번 더 → **장부 먼저** → 누름.
    /// </summary>
    private async Task TapBuyAsync(HomeworkItem item, HomeworkBuy buy, (int X, int Y) at, int halfW, int halfH, int done, int count, int luna, string what, CancellationToken ct)
    {
        await Pause(700, ct);
        var now = _p.Clock.Now;
        if (NearReset(now, _p.Table.ResetHour) || Ledger.GameDay(now, _p.Table.ResetHour) != _day)
        {
            await CloseAsync(buy.Dialog, ct);
            throw new StopRun($"{_p.Table.ResetHour:00}시 초기화 때가 됐어요 — 창을 닫고 멈춰요");
        }
        if ((await Nav.LookAsync(ct)).Screen?.Id != buy.Dialog) throw new StopRun($"누르기 직전에 {Map.Get(buy.Dialog)!.Name} 창이 아니에요 — 안 누르고 멈춰요");
        _p.Ledger.Append(new LedgerEntry(_day, now, item.Id, Ledger.Tap, done, count, luna));
        _spent += luna;
        _bought += count;
        _luna += luna;
        _p.Say($"  {what} 누름 ({await Nav.TapAsync(at.X, at.Y, halfW, halfH, ct)})");
    }

    /// <summary>장부: 이 앱이 오늘 산 수가 창의 n 보다 많으면 n 을 잘못 읽었을 수 있다 → 창을 닫고 멈춤.</summary>
    private async Task CheckLedgerAsync(HomeworkItem item, HomeworkBuy buy, int n, CancellationToken ct)
    {
        int mine = _p.Ledger.Bought(_day, item.Id);
        if (mine <= n) return;
        await CloseAsync(buy.Dialog, ct);
        throw new StopRun($"장부엔 오늘 {item.Name}을(를) {mine}번 샀다고 적혀 있는데 창은 {n}번이에요 — 숫자를 잘못 읽었을 수 있어서 창을 닫고 멈춰요");
    }

    private async Task<ItemOutcome> FinishAsync(HomeworkItem item, HomeworkBuy buy, ShopCount count, CancellationToken ct)
    {
        await CloseAsync(buy.Dialog, ct);
        return _bought > 0
            ? new ItemOutcome(item.Id, ItemState.Done, _bought, _luna, $"{_bought}번 · {_luna} 루나 샀어요 ({count})")
            : new ItemOutcome(item.Id, ItemState.Already, 0, 0, $"이미 했어요 ({count})");
    }

    private async Task<ItemOutcome> SkipAsync(HomeworkItem item, HomeworkBuy buy, string why, CancellationToken ct)
    {
        await CloseAsync(buy.Dialog, ct);
        return new ItemOutcome(item.Id, ItemState.Skipped, _bought, _luna, why + " — 그 숙제는 그만했어요");
    }

    private async Task StopIfAskedAsync(HomeworkBuy buy, CancellationToken ct)
    {
        if (!_p.StopRequested()) return;
        await CloseAsync(buy.Dialog, ct);
        throw new StopRun("멈춰 달라는 요청이 와서 창을 닫고 멈춰요");
    }

    /// <summary>그 화면까지 가서(가만히 있는지 두 번 봄) 창을 여는 자리를 누르고, 그 창이 뜰 때까지 기다린다.</summary>
    private async Task OpenAsync(HomeworkBuy buy, CancellationToken ct)
    {
        await ReachAsync(buy, ct);
        if (!await TryOpenAsync(buy, ct)) throw new StopRun($"눌러도 {Map.Get(buy.Dialog)!.Name} 창이 안 열렸어요 — 멈춰요");
    }

    /// <summary>그 화면까지 가서 가만히 있는지 두 번 본다.</summary>
    private async Task ReachAsync(HomeworkBuy buy, CancellationToken ct)
    {
        var screen = Map.Get(buy.Screen)!;
        for (int attempt = 0; ; attempt++)
        {
            var go = await Nav.GoAsync(buy.Screen, ct);
            if (!go.Ok) throw new StopRun($"{screen.Name}까지 못 갔어요: {go.Why}");
            var a = await Nav.LookAsync(ct);
            await Pause(500, ct);
            var b = await Nav.LookAsync(ct);
            if (a.Screen?.Id == buy.Screen && b.Screen?.Id == buy.Screen) break;
            if (attempt >= 1) throw new StopRun($"{screen.Name} 화면이 가만히 있지 않아요 — 멈춰요");
        }
    }

    /// <summary>창을 여는 자리를 누른다. 눌러도 그 화면 그대로면 false · 다른 화면이 나오면 멈춘다.</summary>
    private async Task<bool> TryOpenAsync(HomeworkBuy buy, CancellationToken ct)
    {
        var screen = Map.Get(buy.Screen)!;
        var dialog = Map.Get(buy.Dialog)!;
        var open = screen.Links.First(l => l.To == buy.Dialog).Tap!.Value;
        await Pause(700, ct);
        if ((await Nav.LookAsync(ct)).Screen?.Id != buy.Screen) throw new StopRun($"창을 열기 직전에 {screen.Name} 화면이 아니에요 — 멈춰요");
        _p.Say($"  {dialog.Name} 창 열기 ({await Nav.TapAsync(open.X, open.Y, 6, 6, ct)})");
        var look = await Nav.WaitAsync(6000, buy.Screen, ct);
        if (look.Screen?.Id == buy.Dialog) return true;
        if (look.Screen?.Id == buy.Screen) return false;
        throw new StopRun(Unexpected("창을 연 뒤", look.Screen, buy.Dialog));
    }

    /// <summary>창 닫기 (지도의 나가는 법). 그 창이 안 보이면 아무것도 안 누르고 멈춘다.</summary>
    private async Task CloseAsync(string dialogId, CancellationToken ct)
    {
        var dialog = Map.Get(dialogId)!;
        if ((await Nav.LookAsync(ct)).Screen?.Id != dialogId) throw new StopRun($"닫으려던 {dialog.Name} 창이 안 보여요 — 안 누르고 멈춰요");
        _p.Say($"  {dialog.Name} 창 닫기 ({await Nav.StepAsync(dialog.Back!, ct)})");
        var look = await Nav.WaitAsync(6000, dialogId, ct);
        if (look.Screen?.Id != dialog.Back!.To) throw new StopRun(Unexpected("창을 닫은 뒤", look.Screen, dialog.Back.To));
    }

    /// <summary>한 번 읽기에 찍는 끝 (창이 뜨는 도중이면 몇 장 더 본다 · 약 3초).</summary>
    public const int ReadShots = 6;

    /// <summary>
    /// 이어 찍은 두 장이 다 그 창이고 읽은 값이 같으며 칸이 다 읽혔을 때만 그 값 (창이 뜨는 도중이면 몇 장 더 봄).
    /// 그 창이 아닌 화면이 한 장이라도 나오거나 끝까지 안 맞으면 null.
    /// </summary>
    private async Task<ShopRead?> ReadAsync(string dialogId, ShopDialog shop, CancellationToken ct, Func<ShopRead, bool>? ready = null)
    {
        ready ??= r => r.Count is not null && r.Price is not null;
        ShopRead? last = null;
        for (int i = 0; i < ReadShots; i++)
        {
            if (i > 0) await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 300, 600)), ct);
            var look = await Nav.LookAsync(ct);
            if (look.Screen?.Id != dialogId || look.Frame is null) return null;
            var read = ShopReading.Read(look.Frame, shop, _p.Reader);
            if (last is not null && read == last && ready(read)) return read;
            last = read;
        }
        return null;
    }

    /// <summary>누른 뒤 「n/N」 의 n 이 바뀔 때까지 몇 번 읽는다 (숫자가 늦게 바뀌는 창). 끝까지 그대로면 마지막에 읽은 것.</summary>
    private async Task<ShopRead?> ReadChangedAsync(string dialogId, ShopDialog shop, int before, CancellationToken ct)
    {
        ShopRead? read = null;
        for (int i = 0; i < 3; i++)
        {
            if (i > 0) await Pause(700, ct);
            read = await ReadAsync(dialogId, shop, ct, CountRead);
            if (read?.Count is { } c && c.Done != before) return read;
        }
        return read;
    }

    private string Unexpected(string when, AtlasScreen? seen, string expected) =>
        seen is null
            ? $"{when} 모르는 화면이 나왔어요 — 아무것도 안 누르고 멈춰요"
            : $"{when} {Map.Get(expected)!.Name} 대신 {seen.Name} 화면이 나왔어요 — 멈춰요";

    private Task Pause(double median, CancellationToken ct) =>
        _p.Clock.Delay(Human.ToInt(Human.LogNormal(_p.Random, median, 0.3, median * 0.5, median * 2.5)), ct);
}
