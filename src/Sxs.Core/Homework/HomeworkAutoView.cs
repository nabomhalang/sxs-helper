using Sxs.Core.Run;

namespace Sxs.Core.Homework;

/// <summary>지난번 숙제 사기가 끝난 모습. 창이 들고 있는다 (던전을 켜면 손잡이 쪽 결과는 지워지므로).</summary>
/// <param name="LastLine">끝날 때 기록의 마지막 줄 (못 한 까닭이 거기 있다).</param>
public sealed record AutoLast(HomeworkRun? Run, string Problem, string LastLine, DateTime At);

/// <summary>카드 아래 숙제마다 한 줄: 이름 · 한 것.</summary>
public sealed record AutoResultLine(string Name, string Text, bool Warn);

/// <summary>
/// 일일 숙제 화면 오른쪽 「대신 사기」 카드에 보이는 것 전부. 창은 그대로 적기만 한다.
/// </summary>
/// <param name="State">off · none · ready · blocked · confirm · running · stopping · done · warn (시험 · 그림 이름)</param>
/// <param name="PrimaryStop">큰 단추가 「멈추기」 모양인가.</param>
/// <param name="ShowCancel">「취소」 단추를 보이나 (확인 중).</param>
/// <param name="ResultHead">아래 숙제별 줄의 머리 (「지난번 · 16:20」 · 없으면 빈칸).</param>
public sealed record AutoCardView(
    string State, ViewTone Tone, string Pill, string Title, string Sub,
    string Primary, bool PrimaryEnabled, bool PrimaryStop, bool ShowCancel,
    string ResultHead, IReadOnlyList<AutoResultLine> Results);

/// <summary>「대신 사기」 카드의 말.</summary>
public static class HomeworkAutoViews
{
    public const string Go = "오늘 숙제 하기";
    public const string Start = "사기 시작";
    public const string StopText = "멈추기";

    /// <summary>카드에 쓰는 숙제 이름: 「결투장 입장권 구매」 · 「길드 기부」 · 「철석 광굴」 (묶음 이름이 짧고 이름에 없으면 앞에 붙인다).</summary>
    public static string Label(HomeworkItem item)
    {
        string first = item.Group.Split(' ')[0];
        if (item.Name.StartsWith(first, StringComparison.Ordinal)) return item.Name;
        return item.Group.Length <= 4 ? item.Group + " " + item.Name : item.Name;
    }

    /// <param name="canRun">숙제 사기를 켤 수 있나 (손잡이가 돌리는 길을 넘겨받았나).</param>
    /// <param name="confirming">「오늘 숙제 하기」 를 눌러 확인을 기다리는 살 목록 (아니면 null).</param>
    /// <param name="last">지난번에 끝난 모습 (없으면 null).</param>
    /// <param name="fresh">지난번 결과를 제목에 보이나 (끝난 뒤 숙제를 고치면 false — 아래 숙제별 줄은 그대로).</param>
    /// <param name="today">오늘 한 숙제 기록 — 그 횟수까지 체크한 숙제는 살 목록에서 빠진다.</param>
    public static AutoCardView Build(HomeworkTable table, HomeworkSettings settings, MacroSnapshot snap, bool canRun,
        IReadOnlyList<BuyRequest>? confirming, AutoLast? last, bool fresh, HomeworkToday? today = null)
    {
        var s = HomeworkPlan.Normalize(table, settings);
        var requests = HomeworkPlan.AutoRequests(table, s, today);
        var results = Results(table, last);
        string head = results.Count > 0 ? $"지난번 · {last!.At:HH:mm}" : "";
        AutoCardView Card(string state, ViewTone tone, string pill, string title, string sub, string primary = Go, bool enabled = false, bool stop = false, bool cancel = false) =>
            new(state, tone, pill, title, sub, primary, enabled, stop, cancel, head, results);

        if (!canRun) return Card("off", ViewTone.Stop, "멈춰 있어요", "대신 사기를 쓸 수 없어요", "이 창에서는 숙제를 대신 살 수 없어요");
        if (snap.Running && snap.Kind == MacroKind.Homework)
        {
            if (snap.StopAsked) return Card("stopping", ViewTone.Warn, "멈추는 중", "멈추는 중이에요", "하던 걸음까지만 하고 멈춰요", StopText, stop: true);
            string line = snap.Lines.Count > 0 ? DungeonViews.Message(snap.Lines[^1]) : "준비하는 중이에요";
            return Card("running", ViewTone.Run, "사는 중", "숙제를 사는 중이에요", line, StopText, enabled: true, stop: true);
        }

        bool anyOn = s.AutoBuy!.Count > 0;
        bool allTicked = anyOn && requests.Count == 0 && HomeworkPlan.AutoRequests(table, s).Count > 0;
        string noneTitle = allTicked ? "켠 숙제를 오늘 다 했어요" : anyOn ? "살 숙제가 없어요" : "켠 숙제가 없어요";
        string noneSub = allTicked ? "체크를 풀거나 횟수를 올리면 다시 살 수 있어요"
            : anyOn ? "「자동으로 사기」 를 켠 숙제의 횟수가 0이에요" : "숙제 줄 아래 「자동으로 사기」 를 켜면 여기서 한 번에 사요";
        string readyTitle = $"오늘 할 것 {requests.Count}개 · 최대 {HomeworkPlan.Luna(Cost(table, s, requests))}";
        if (snap.Running)
            return Card("blocked", ViewTone.Stop, "멈춰 있어요", requests.Count > 0 ? readyTitle : noneTitle, "던전 매크로가 멈춘 뒤에 할 수 있어요");
        if (confirming is { Count: > 0 })
            return Card("confirm", ViewTone.Warn, "확인", "정말 살까요?",
                $"{List(table, confirming)} · 최대 {HomeworkPlan.Luna(Cost(table, s, confirming))} · 사는 동안 게임 화면을 건드리지 말아 주세요",
                Start, enabled: true, cancel: true);
        if (fresh && last is not null) return Finished(last, requests.Count > 0, Card);
        if (requests.Count == 0) return Card("none", ViewTone.Stop, "멈춰 있어요", noneTitle, noneSub);
        return Card("ready", ViewTone.Stop, "멈춰 있어요", readyTitle, List(table, requests) + " · 이미 산 만큼은 빼고 사요", enabled: true);
    }

    private delegate AutoCardView MakeCard(string state, ViewTone tone, string pill, string title, string sub, string primary = Go, bool enabled = false, bool stop = false, bool cancel = false);

    /// <summary>끝난 뒤 제목 · 설명 (다시 누를 수 있게 단추는 「오늘 숙제 하기」).</summary>
    private static AutoCardView Finished(AutoLast last, bool canGo, MakeCard card)
    {
        string why = DungeonViews.Message(last.LastLine);
        AutoCardView Warn(string title, string sub) => card("warn", ViewTone.Warn, "확인이 필요해요", title, sub, enabled: canGo);
        if (last.Problem.Length > 0 || last.Run is not { } run) return Warn("숙제 사기가 멈췄어요", last.Problem.Length > 0 ? last.Problem : why);
        switch (run.Result)
        {
            case HomeworkResult.Ran:
                var outcome = run.Outcome!;
                string spent = HomeworkPlan.Luna(outcome.Luna);
                if (outcome.Stop.Length > 0) return Warn(outcome.Luna > 0 ? $"멈췄어요 · {spent} 썼어요" : "멈췄어요", outcome.Stop);
                // 한 숙제라도 건너뛰었거나 멈췄으면 「다 샀어요」 가 아니다 (값이 표와 달라 그 숙제만 그만두고 다음으로 간 날)
                if (outcome.Items.Any(i => i.State is ItemState.Skipped or ItemState.Stopped))
                    return Warn(outcome.Luna > 0 ? $"일부만 샀어요 · {spent} 썼어요" : "산 것이 없어요", "못 한 숙제와 까닭은 아래에 있어요");
                string title = outcome.Items.Any(i => i.State == ItemState.Done) ? $"다 샀어요 · {spent} 썼어요"
                    : outcome.Items.All(i => i.State == ItemState.Already) ? "오늘 몫은 이미 다 했어요"
                    : "산 것이 없어요";
                return card("done", ViewTone.Stop, "끝났어요", title, "숙제마다 한 것은 아래에 있어요", enabled: canGo);
            case HomeworkResult.Looked:
                return card("done", ViewTone.Stop, "멈춰 있어요", "보기만 했어요", why, enabled: canGo);
            default:
                return Warn(run.Result switch
                {
                    HomeworkResult.Busy => "다른 매크로가 에뮬레이터를 쓰고 있어요",
                    HomeworkResult.NotReady => "에뮬레이터를 쓸 수 없어요",
                    HomeworkResult.NoCapture => "화면을 못 찍었어요",
                    HomeworkResult.WrongSize => "화면 크기가 900 x 1600 이 아니에요",
                    HomeworkResult.NoReader => "Windows 글자 읽기를 못 켰어요",
                    HomeworkResult.BadData => "숙제 자료가 서로 안 맞아요",
                    _ => "살 숙제가 없어요",
                }, why);
        }
    }

    private static int Cost(HomeworkTable table, HomeworkSettings s, IEnumerable<BuyRequest> requests) =>
        requests.Sum(r => table.Item(r.Item) is { } item ? HomeworkPlan.Cost(item, s.Options!.GetValueOrDefault(r.Item), r.Want) : 0);

    private static string List(HomeworkTable table, IEnumerable<BuyRequest> requests) =>
        string.Join(" · ", requests.Select(r => $"{(table.Item(r.Item) is { } item ? Label(item) : r.Item)} {r.Want}번째까지"));

    private static IReadOnlyList<AutoResultLine> Results(HomeworkTable table, AutoLast? last)
    {
        if (last?.Run?.Outcome is not { } outcome) return [];
        return outcome.Items.Select(i => new AutoResultLine(
            table.Item(i.Item) is { } item ? Label(item) : i.Item,
            i.State switch
            {
                ItemState.Done => $"{i.Bought}번 샀어요 · {HomeworkPlan.Luna(i.Luna)}",
                ItemState.Already => "이미 다 했어요",
                ItemState.Opened => "열어 보기만 했어요",
                ItemState.Skipped => i.Note.Length > 0 ? i.Note : "건너뛰었어요",
                _ => i.Bought > 0 ? $"{i.Bought}번 사고 멈췄어요 · {HomeworkPlan.Luna(i.Luna)}" : "멈췄어요",
            },
            i.State is ItemState.Skipped or ItemState.Stopped)).ToList();
    }
}
