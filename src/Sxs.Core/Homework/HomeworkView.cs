using System.Globalization;

namespace Sxs.Core.Homework;

/// <summary>숙제 한 줄: 이름 / 설명 · 「확인 전」 · 등급 · 드는 루나 · − n +.</summary>
/// <param name="Cost">「안 해요」 · 「무료」 · 「N 루나」 (길드가 없어 빠진 줄은 빈칸).</param>
/// <param name="PlusTip">+ 에 올리면 보이는 말 (다음 번 값 · 하루 최대).</param>
/// <param name="CanAuto">「대신 하기」 에서 고를 수 있나 (실제 게임에서 끝까지 본 흐름만).</param>
/// <param name="Auto">「대신 하기」 에서 골랐나.</param>
/// <param name="Todo">오늘 할 숙제인가 (체크할 수 있음 · 횟수 0 · 길드 없음이면 false).</param>
/// <param name="Done">오늘 고른 횟수까지 했다고 체크됨.</param>
/// <param name="DoneText">설명 자리에 대신 보일 말 (「했어요 · 16:20」 · 체크가 없으면 빈칸).</param>
public sealed record HomeworkRowView(
    string Id, string Name, string Sub, string Unsure, IReadOnlyList<HomeworkOption> Options, string OptionId,
    int Count, string Cost, bool On, bool CanMinus, bool CanPlus, string PlusTip, bool CanAuto, bool Auto,
    bool Todo = false, bool Done = false, string DoneText = "");

/// <summary>묶음 하나 (재료 비경 · 일일 던전 · 결투장 · 길드): 제목 · 오른쪽 합계 · 줄들.</summary>
/// <param name="GuildSwitchBefore">「길드에 들어가 있어요」 스위치 줄을 이 숙제 줄 앞에 (없으면 빈칸).</param>
public sealed record HomeworkGroupView(string Name, string Side, IReadOnlyList<HomeworkRowView> Rows, string GuildSwitchBefore);

/// <summary>오른쪽 「오늘 드는 루나」 아래 묶음별 한 줄.</summary>
public sealed record HomeworkBreakView(string Name, string Text);

public sealed record HomeworkFreeView(string Name, string Sub, bool On, string Id = "", bool Todo = false, bool Done = false, string DoneText = "");

/// <summary>일일 숙제 화면 전부. 창은 이것을 그대로 적기만 한다.</summary>
/// <param name="Progress">오늘 한 숙제 (할 일 기록을 안 주면 null).</param>
/// <param name="Left">「남은 루나 N」 줄 (할 일 기록을 안 주면 빈칸).</param>
public sealed record HomeworkView(
    string TierId, string TierSub, string Total, string Month, string HeaderSub,
    IReadOnlyList<HomeworkGroupView> Groups, IReadOnlyList<HomeworkBreakView> Breakdown, IReadOnlyList<HomeworkFreeView> Free,
    TodoProgress? Progress = null, string Left = "");

/// <summary>일일 숙제 화면에 보일 말 (PowerShell 판 Update-Homework 자리).</summary>
public static class HomeworkViews
{
    public const string CustomName = "직접 고름";
    public const string CustomSub = "직접 고른 횟수예요 · 단계를 누르면 그 단계의 기본 횟수로 돌아가요";
    public const string NoGuild = "길드 없음";
    public const string FreeGroup = "루나 안 드는 숙제";

    /// <param name="today">오늘 한 숙제 기록. 주면 줄마다 체크 · 진행(제목 줄 「오늘 N/M 했어요」 · 묶음별 「n/m · 값」)까지 적는다.</param>
    public static HomeworkView Build(HomeworkTable table, HomeworkSettings settings, HomeworkToday? today = null)
    {
        var s = HomeworkPlan.Normalize(table, settings);
        string tierId = settings.Tier == HomeworkTable.CustomTier ? HomeworkTable.CustomTier : s.Tier;
        var tier = table.Tier(tierId);

        var groups = new List<HomeworkGroupView>();
        var breakdown = new List<HomeworkBreakView>();
        string firstGuild = table.Paid.FirstOrDefault(i => i.Guild)?.Id ?? "";
        foreach (var group in table.Paid.GroupBy(i => i.Group, StringComparer.Ordinal))
        {
            var rows = group.Select(item => Row(table, item, s, today)).ToList();
            bool anyOn = group.Any(i => HomeworkPlan.IsOn(i, s));
            int sum = group.Where(i => HomeworkPlan.IsOn(i, s)).Sum(i => HomeworkPlan.Cost(i, s.Options!.GetValueOrDefault(i.Id), s.Counts![i.Id]));
            string text = anyOn ? HomeworkPlan.Luna(sum) : NoGuild;
            // 재료 비경처럼 여러 줄인 묶음은 「4/2/4/4」 꼴도 같이
            string side = rows.Count > 2 ? string.Join("/", rows.Select(r => r.Count)) + " · " + text : text;
            groups.Add(new HomeworkGroupView(group.Key, side, rows, group.Any(i => i.Id == firstGuild) ? firstGuild : ""));
            breakdown.Add(new HomeworkBreakView(group.Key.EndsWith(" 추가 구매", StringComparison.Ordinal) ? group.Key[..^" 추가 구매".Length] : group.Key,
                today is not null && rows.Any(r => r.Todo) ? $"{rows.Count(r => r.Done)}/{rows.Count(r => r.Todo)} · {text}" : text));
        }

        var free = table.Free.Select(f =>
        {
            bool on = !f.Guild || s.Guild;
            if (today is null) return new HomeworkFreeView(f.Name, f.Sub, on, f.Id);
            var state = HomeworkTodo.State(table, s, today, f.Id);
            return new HomeworkFreeView(f.Name, f.Sub, on, f.Id, state.IsTodo, state.Done, HomeworkTodo.Text(state));
        }).ToList();
        if (today is not null && free.Count > 0)
            breakdown.Add(new HomeworkBreakView(FreeGroup, $"{free.Count(f => f.Done)}/{free.Count(f => f.Todo)}"));

        int total = HomeworkPlan.Total(table, s);
        string tierName = tier?.Name ?? CustomName;
        string header = $"{tierName} · 하루 {HomeworkPlan.Luna(total)}";
        TodoProgress? progress = today is null ? null : HomeworkTodo.Progress(table, s, today);
        if (progress is { Total: > 0 } p) header = (p.AllDone ? "오늘 숙제를 다 했어요" : $"오늘 {p.Done}/{p.Total} 했어요") + " · " + header;
        return new HomeworkView(
            tierId,
            tier is not null ? $"{tier.Name} — {tier.Sub}" : CustomSub,
            total.ToString("N0", CultureInfo.InvariantCulture),
            $"한 달(30일)이면 약 {HomeworkPlan.Luna(total * 30)}",
            header,
            groups,
            breakdown,
            free,
            progress,
            progress is null ? "" : progress.AllDone || progress.LeftLuna == 0 ? $"하루 {HomeworkPlan.Luna(total)} · 남은 루나 없음" : $"하루 {HomeworkPlan.Luna(total)} · 남은 것 {HomeworkPlan.Luna(progress.LeftLuna)}");
    }

    private static HomeworkRowView Row(HomeworkTable table, HomeworkItem item, HomeworkSettings s, HomeworkToday? today)
    {
        string? optionId = s.Options!.GetValueOrDefault(item.Id);
        var prices = item.PricesFor(optionId);
        int n = s.Counts![item.Id];
        bool on = HomeworkPlan.IsOn(item, s);
        int cost = HomeworkPlan.Cost(item, optionId, n);
        string costText = !on ? "" : n == 0 ? "안 해요" : cost == 0 ? "무료" : HomeworkPlan.Luna(cost);
        string tip = !on ? "한 번 늘리기"
            : n < prices.Count ? (prices[n] == 0 ? "다음 번은 무료예요" : $"다음 번은 {HomeworkPlan.Luna(prices[n])}예요")
            : item.Limit > prices.Count ? $"값을 아는 건 {prices.Count}번까지예요 · 게임에서는 하루 {item.Limit}번까지"
            : $"하루에 {prices.Count}번까지예요";
        bool canAuto = HomeworkPlan.CanAutoBuy(item);
        var state = today is null ? default : HomeworkTodo.State(table, s, today, item.Id);
        return new HomeworkRowView(item.Id, item.Name, item.Sub, item.Unsure, item.Options, optionId ?? "", n, costText, on, on && n > 0, on && n < prices.Count, tip,
            canAuto, canAuto && s.AutoBuy!.Contains(item.Id, StringComparer.Ordinal), state.IsTodo, state.Done, HomeworkTodo.Text(state));
    }
}
