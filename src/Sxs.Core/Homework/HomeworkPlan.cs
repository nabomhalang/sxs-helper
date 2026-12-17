using System.Globalization;

namespace Sxs.Core.Homework;

/// <summary>
/// 일일 숙제 화면에서 고른 것 (settings.json 의 homework). 횟수 · 등급이 비어 있으면(처음 · 옛 파일) 단계 기본값으로 채운다.
/// 단계는 저장해 두지만 다시 읽을 때 횟수에서 다시 맞춘다 (손으로 고쳐서 어느 단계와 같아졌으면 그 단계) — 옛 판과 같음.
/// </summary>
public sealed record HomeworkSettings
{
    /// <summary>고른 단계 id 또는 「직접」(<see cref="HomeworkTable.CustomTier"/>).</summary>
    public string Tier { get; init; } = "free";

    /// <summary>숙제 id → 오늘 할 횟수.</summary>
    public IReadOnlyDictionary<string, int>? Counts { get; init; }

    /// <summary>등급을 고르는 숙제 id → 고른 등급 id.</summary>
    public IReadOnlyDictionary<string, string>? Options { get; init; }

    /// <summary>길드에 들어가 있다 (끄면 길드 숙제를 뺀다).</summary>
    public bool Guild { get; init; } = true;

    /// <summary>
    /// 「대신 하기」 에서 고른 숙제 id (처음엔 비어 있음 = 다 안 고름 · 0.6 · 0.7 의 「자동으로 사기」 와 같은 칸). 실제 게임에서 확인한 흐름(verified)만 남는다.
    /// id 만 둔다 (「전체」 표시 없음) — 나중에 확인되는 숙제는 고르지 않은 채로 나타난다.
    /// </summary>
    public IReadOnlyList<string>? AutoBuy { get; init; }
}

/// <summary>
/// 일일 숙제 계산: 단계 고르기 · 횟수 · 등급 · 드는 루나. PowerShell 판 창(gui.ps1)의
/// Set-HwPreset · Set-HwCount · Set-HwOption · Sync-HwTier · Get-HwCost · Get-HwTotal 자리. 값은 다 새로 만들어 돌려준다.
/// </summary>
public static class HomeworkPlan
{
    /// <summary>
    /// 표에 맞춰 빈칸을 채운다: 저장된 단계(모르면 첫 단계)의 기본 횟수 · 등급 위에 저장된 값을 얹고 (표에 없는 숙제 id 는 버림),
    /// 횟수는 0 ~ 그 등급 값 사다리 길이로, 등급은 있는 것으로 맞춘 뒤 단계를 횟수에서 다시 정한다.
    /// </summary>
    public static HomeworkSettings Normalize(HomeworkTable table, HomeworkSettings? s)
    {
        s ??= new HomeworkSettings();
        string baseTier = table.Tier(s.Tier ?? "") is not null ? s.Tier! : table.Tiers[0].Id;
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in table.Paid)
        {
            if (item.Options.Count > 0)
            {
                string? saved = s.Options?.GetValueOrDefault(item.Id);
                string? preset = item.OptionPreset.GetValueOrDefault(baseTier);
                options[item.Id] = item.Option(saved ?? preset)!.Id;
            }
            int n = s.Counts is { } c && c.TryGetValue(item.Id, out var savedCount) ? savedCount : item.PresetFor(baseTier);
            counts[item.Id] = Clamp(item, options.GetValueOrDefault(item.Id), n);
        }
        var auto = table.Paid.Where(i => CanAutoBuy(i) && s.AutoBuy?.Contains(i.Id, StringComparer.Ordinal) == true).Select(i => i.Id).ToList();
        return new HomeworkSettings { Counts = counts, Options = options, Guild = s.Guild, Tier = Match(table, counts, options), AutoBuy = auto };
    }

    /// <summary>창의 「대신 하기」 에서 고를 수 있는 숙제: 대신 사는 흐름이 있고 실제 게임에서 끝까지 본 것(verified)이거나 시험 중(trial)인 것.</summary>
    public static bool CanAutoBuy(HomeworkItem item) => item.Buy is { Open: true };

    /// <summary>「대신 하기」 한 숙제 고르기 · 풀기 (고를 수 없는 숙제면 그대로).</summary>
    public static HomeworkSettings SetAutoBuy(HomeworkTable table, HomeworkSettings s, string itemId, bool on)
    {
        s = Normalize(table, s);
        if (table.Item(itemId) is not { } item || !CanAutoBuy(item)) return s;
        var ids = s.AutoBuy!.Where(id => id != itemId).ToList();
        if (on) ids.Add(itemId);
        return Normalize(table, s with { AutoBuy = ids });
    }

    /// <summary>
    /// 「전체 선택」: 켬 = 고를 수 있는 숙제(확인한 흐름) 전부 · 끔 = 다 풂. 오늘 못 하는 숙제(했어요 · 횟수 0 · 길드 없음)도 고른 채로 두지만
    /// 사는 목록(<see cref="AutoRequests"/>)에는 안 든다. 확인 전 숙제는 <see cref="Normalize"/> 가 다시 거른다.
    /// </summary>
    public static HomeworkSettings PickAll(HomeworkTable table, HomeworkSettings s, bool on)
    {
        s = Normalize(table, s);
        return Normalize(table, s with { AutoBuy = on ? table.Paid.Where(CanAutoBuy).Select(i => i.Id).ToList() : [] });
    }

    /// <summary>
    /// 「시작하기」 가 살 것: 고른 숙제 중 하는 숙제이고(길드) · 횟수가 1 이상인 것을 표 순서대로 (그날 그 횟수까지).
    /// <paramref name="today"/> 를 주면 오늘 그 횟수까지 했다고 체크한 숙제는 뺀다.
    /// </summary>
    public static IReadOnlyList<BuyRequest> AutoRequests(HomeworkTable table, HomeworkSettings s, HomeworkToday? today = null)
    {
        s = Normalize(table, s);
        return table.Paid.Where(i => s.AutoBuy!.Contains(i.Id, StringComparer.Ordinal) && IsOn(i, s) && s.Counts![i.Id] > 0)
            .Where(i => today is null || !HomeworkTodo.State(table, s, today, i.Id).Done)
            .Select(i => new BuyRequest(i.Id, s.Counts![i.Id])).ToList();
    }

    /// <summary>자동으로 사는 것을 처음부터 다 샀을 때의 루나 (이미 산 만큼은 빼고 사서 실제로는 이보다 적거나 같다).</summary>
    public static int AutoCost(HomeworkTable table, HomeworkSettings s)
    {
        s = Normalize(table, s);
        return AutoRequests(table, s).Sum(r => Cost(table.Item(r.Item)!, s.Options!.GetValueOrDefault(r.Item), r.Want));
    }

    /// <summary>단계를 누름: 그 단계의 기본 횟수 · 등급. 「직접」 이면 횟수는 그대로.</summary>
    public static HomeworkSettings ChooseTier(HomeworkTable table, HomeworkSettings s, string tierId)
    {
        s = Normalize(table, s);
        if (table.Tier(tierId) is null) return s with { Tier = HomeworkTable.CustomTier };
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var options = new Dictionary<string, string>(s.Options!, StringComparer.Ordinal);
        foreach (var item in table.Paid)
        {
            if (item.OptionPreset.TryGetValue(tierId, out var opt)) options[item.Id] = opt;
            counts[item.Id] = Clamp(item, options.GetValueOrDefault(item.Id), item.PresetFor(tierId));
        }
        return s with { Counts = counts, Options = options, Tier = tierId };
    }

    /// <summary>− · + (한 번 줄이기 · 늘리기): 0 ~ 하루 최대 안에서 · 단계는 다시 맞춘다.</summary>
    public static HomeworkSettings Step(HomeworkTable table, HomeworkSettings s, string itemId, int delta)
    {
        s = Normalize(table, s);
        if (table.Item(itemId) is not { } item) return s;
        var counts = new Dictionary<string, int>(s.Counts!, StringComparer.Ordinal) { [itemId] = Clamp(item, s.Options!.GetValueOrDefault(itemId), s.Counts![itemId] + delta) };
        return s with { Counts = counts, Tier = Match(table, counts, s.Options!) };
    }

    /// <summary>등급 고르기 (등급마다 최대 횟수가 다를 수 있어서 횟수를 다시 맞춘다).</summary>
    public static HomeworkSettings ChooseOption(HomeworkTable table, HomeworkSettings s, string itemId, string optionId)
    {
        s = Normalize(table, s);
        if (table.Item(itemId) is not { Options.Count: > 0 } item) return s;
        string id = item.Option(optionId)!.Id;
        var options = new Dictionary<string, string>(s.Options!, StringComparer.Ordinal) { [itemId] = id };
        var counts = new Dictionary<string, int>(s.Counts!, StringComparer.Ordinal) { [itemId] = Clamp(item, id, s.Counts![itemId]) };
        return s with { Counts = counts, Options = options, Tier = Match(table, counts, options) };
    }

    public static HomeworkSettings SetGuild(HomeworkTable table, HomeworkSettings s, bool guild) => Normalize(table, s) with { Guild = guild };

    /// <summary>n번 했을 때 드는 루나 (누를수록 비싸지는 값을 앞에서부터 더함).</summary>
    public static int Cost(HomeworkItem item, string? optionId, int n)
    {
        var prices = item.PricesFor(optionId);
        int sum = 0;
        for (int i = 0; i < Math.Min(n, prices.Count); i++) sum += prices[i];
        return sum;
    }

    /// <summary>이 숙제를 하나 (길드 숙제는 길드가 있을 때만).</summary>
    public static bool IsOn(HomeworkItem item, HomeworkSettings s) => !item.Guild || s.Guild;

    /// <summary>오늘 드는 루나 (켜진 숙제만).</summary>
    public static int Total(HomeworkTable table, HomeworkSettings s)
    {
        s = Normalize(table, s);
        return table.Paid.Where(i => IsOn(i, s)).Sum(i => Cost(i, s.Options!.GetValueOrDefault(i.Id), s.Counts![i.Id]));
    }

    /// <summary>
    /// 지금 횟수 · 등급이 어느 단계의 기본값과 똑같으면 그 단계, 아니면 「직접」.
    /// 등급은 그 숙제를 하는 단계에서만 따진다 (0번이면 어느 등급이든 같음).
    /// </summary>
    public static string Match(HomeworkTable table, IReadOnlyDictionary<string, int> counts, IReadOnlyDictionary<string, string> options)
    {
        foreach (var tier in table.Tiers)
        {
            bool same = table.Paid.All(item =>
            {
                int want = item.PresetFor(tier.Id);
                if (counts.GetValueOrDefault(item.Id) != want) return false;
                return item.Options.Count == 0 || want == 0 || item.Option(options.GetValueOrDefault(item.Id))!.Id == item.OptionPreset.GetValueOrDefault(tier.Id);
            });
            if (same) return tier.Id;
        }
        return HomeworkTable.CustomTier;
    }

    private static int Clamp(HomeworkItem item, string? optionId, int n) => Math.Clamp(n, 0, item.PricesFor(optionId).Count);

    internal static string Luna(int n) => n.ToString("N0", CultureInfo.InvariantCulture) + " 루나";
}
