using System.Globalization;
using Sxs.Core.Maps;
using Sxs.Core.Run;

namespace Sxs.Core.Gather;

/// <summary>지난번 자동 채집이 끝난 모습 (창이 들고 있는다 — 던전을 켜면 손잡이 쪽은 지워지므로).</summary>
public sealed record GatherLast(GatherRun? Run, string Problem, DateTime At)
{
    /// <summary>여러 나라를 이어서 돈 판이었으면 그 결과.</summary>
    public GatherTripRun? Trip { get; init; }
}

/// <summary>채집 지도 옆 「자동 채집」 카드에 보이는 것 전부.</summary>
/// <param name="State">off · stopping · running · blocked · confirm · none · done · ready (시험 · 창이 단추를 가를 때).</param>
/// <param name="PrimaryStop">큰 단추가 「멈추기」 인가.</param>
public sealed record GatherCard(string State, ViewTone Tone, string Pill, string Title, string Sub, string Primary, bool PrimaryStop, bool PrimaryEnabled, bool ShowCancel);

/// <summary>「자동 채집」 카드의 글과 셈. 창(윈도우 · 맥)은 이것을 칸에 적기만 한다.</summary>
public static class GatherAutoViews
{
    public const string Go = "시작하기", ConfirmText = "채집 시작", StopText = "멈추기";

    /// <summary>
    /// 창에서 대신 캐는 재료: **알아보고 믿고 누를 수 있는 것** —
    /// 파란 빛이 도는 영웅 등급 (두두베리 · 갑각밤 · 꽃잎어) · 보랏빛이 도는 가장 귀한 등급 (오아시스의 별 · 새알 — 받은 화면으로만 맞춘 것 · 문어는 빛이 흐려서 그림으로 본다) ·
    /// 그림을 실제 화면에 대 본 재료 (<see cref="NodeSprite.Verified"/> — 감자 · 가시열매 · 아쿠아 댄서).
    /// 흰 빛만으로는 벼 · 석상 같은 다른 것에도 걸려서 안 누른다. 정제 광석 · 보석 광산 · 화면에서 아직 못 본 나라의 희귀 재료는 못 한다.
    /// </summary>
    /// <param name="item">지도 자료의 재료 이름 (영어).</param>
    public static bool Can(GatherKind kind, string item) => NodeFinder.Trusted(kind) || NodeSprite.Knows(item);

    /// <summary>이 나라의 식재료 중 지금 대신 캐는 것의 이름 (「감자 · 두두베리」). 없으면 빈칸.</summary>
    public static string Now(GatherKingdom kingdom) => Names(kingdom, l => Can(l.Kind, l.Name));

    /// <summary>이 나라의 식재료 중 아직 대신 못 캐는 것의 이름 (「새알」). 없으면 빈칸.</summary>
    public static string Later(GatherKingdom kingdom) => Names(kingdom, l => (l.Kind is GatherKind.Rare or GatherKind.Epic or GatherKind.Legendary) && !Can(l.Kind, l.Name));

    private static string Names(GatherKingdom kingdom, Func<GatherLayer, bool> which) =>
        string.Join(" · ", kingdom.Layers.Where(which).Select(l => GatherNames.Item(l.Name)).Distinct(StringComparer.Ordinal));

    /// <summary>지도에 지금 보이는 자리 중 대신 캘 자리: 켜 둔 식재료 · 고른 구역(-1 = 전체).</summary>
    public static IReadOnlyList<GatherTarget> Spots(GatherKingdom kingdom, Func<GatherKind, bool> on, int area) =>
        [.. GatherRunner.Targets(kingdom, on, area).Where(s => Can(s.Kind, s.Item))];

    /// <summary>등급마다 하루에 캘 수 있는 수 (지도 자료의 하루 한도 — 오늘 이미 캔 수는 모르므로, 한도가 차면 게임의 알림을 보고 멈춘다).</summary>
    public static IReadOnlyDictionary<GatherKind, int> Room(GatherKingdom kingdom, IReadOnlyList<GatherTarget> spots) =>
        kingdom.Layers.Where(l => spots.Any(s => s.Kind == l.Kind)).GroupBy(l => l.Kind).ToDictionary(g => g.Key, g => g.Max(l => l.Daily));

    /// <summary>「감자 36곳 · 두두베리 24곳」 (자리가 많은 재료부터).</summary>
    public static string Count(IReadOnlyList<GatherTarget> spots) =>
        string.Join(" · ", spots.GroupBy(s => s.Item).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{GatherNames.Item(g.Key)} {g.Count()}곳"));

    /// <summary>「감자 8개 · 두두베리 2개」 — 캔 것이 없으면 빈칸.</summary>
    public static string Got(GatherResult result) =>
        string.Join(" · ", result.Got.GroupBy(g => g.Item).OrderByDescending(g => g.Sum(x => x.Count)).Select(g => $"{g.Key} {g.Sum(x => x.Count)}개"));

    /// <summary>「들른 자리 5곳 · 빈 자리 2곳」 (+ 캤는지 못 읽은 자리가 있으면 그것도).</summary>
    public static string Seen(GatherResult result) =>
        $"들른 자리 {result.Visited}곳 · 빈 자리 {result.Empty}곳" + (result.Unread > 0 ? $" · 캤는지 못 읽은 자리 {result.Unread}곳" : "");

    /// <summary>기록의 마지막 한 줄.</summary>
    public static string EndLine(GatherResult result)
    {
        string got = Got(result) is { Length: > 0 } text ? $"캔 것: {text}" : result.Unread > 0 ? "캔 것을 읽지 못했어요" : "캔 것이 없어요";
        string head = result.End switch
        {
            GatherEnd.Done => result.Why.Length > 0 ? "끝났어요" : "다 돌았어요",
            GatherEnd.LookOnly => "보기만 했어요",
            GatherEnd.Stopped => "멈췄어요",
            _ => "중간에 멈췄어요",
        };
        return $"{head} — {(result.End == GatherEnd.LookOnly ? result.Why : $"{got} · {Seen(result)}{(result.Why.Length > 0 && result.End != GatherEnd.Stopped ? " · " + result.Why : "")}")}";
    }

    /// <summary>이어서 돈 나라들에서 캔 것을 다 합친 것 「문어 2개 · 새알 1개」 — 없으면 빈칸.</summary>
    public static string Got(GatherTripRun run) =>
        string.Join(" · ", run.Legs.SelectMany(l => l.Runs).SelectMany(r => r.Result?.Got ?? []).GroupBy(g => g.Item).OrderByDescending(g => g.Sum(x => x.Count)).Select(g => $"{g.Key} {g.Sum(x => x.Count)}개"));

    /// <summary>나라마다 들른 자리 「숲 15/15곳 · 바위 9/17곳 · 안개 못 감」 (+ 캤는지 못 읽은 자리).</summary>
    public static string Seen(GatherTripRun run)
    {
        int unread = run.Legs.SelectMany(l => l.Runs).Sum(r => r.Result?.Unread ?? 0);
        return string.Join(" · ", run.Legs.Select(l => $"{GatherNames.Kingdom(l.Kingdom).Short} " + (l.Runs.Any(r => r.Result is not null) ? $"{l.Runs.Sum(r => r.Result?.Visited ?? 0)}/{l.Spots}곳" : "못 감")))
            + (unread > 0 ? $" · 캤는지 못 읽은 자리 {unread}곳" : "");
    }

    /// <summary>두고 온 나라마다 까닭 「바위의 나라: 중간에 멈췄어요 — …」.</summary>
    private static List<string> Held(GatherTripRun run) => [.. run.Legs.Where(l => l.Note.Length > 0).Select(l => $"{GatherNames.Kingdom(l.Kingdom).Full}: {l.Note}")];

    /// <summary>이어서 돈 판의 마지막 한 줄.</summary>
    public static string EndLine(GatherTripRun run)
    {
        string got = Got(run) is { Length: > 0 } text ? $"캔 것: {text}" : "캔 것을 못 봤어요";
        return run.End switch
        {
            TripEnd.LookOnly => $"보기만 했어요 — {run.Why}",
            TripEnd.Done when Held(run) is { Count: > 0 } held => $"끝났어요 — {got} · {Seen(run)} · {string.Join(" · ", held)}",
            TripEnd.Done => $"고른 나라를 다 돌았어요 — {got} · {Seen(run)}",
            TripEnd.Stopped => $"멈췄어요 — {got} · {Seen(run)}",
            _ => $"중간에 멈췄어요 — {got} · {Seen(run)}",
        };
    }

    /// <param name="kingdom">지도에서 고른 나라 (지도를 아직 못 받았으면 null).</param>
    /// <param name="spots"><see cref="Spots"/> 가 준 것.</param>
    /// <param name="area">고른 구역의 이름 (전체면 빈칸).</param>
    /// <param name="canRun">이 창이 자동 채집을 돌릴 수 있나.</param>
    /// <param name="confirming">「시작하기」 를 한 번 눌러 묻는 중인가.</param>
    /// <param name="fresh">지난번 결과를 아직 보여 줄 때인가 (끝난 뒤로 고른 것을 안 바꿨다).</param>
    /// <param name="now">지금 (남은 시간을 셀 때 · 기본은 진짜 지금).</param>
    public static GatherCard Build(GatherKingdom? kingdom, IReadOnlyList<GatherTarget> spots, string area, MacroSnapshot snap, bool canRun, bool confirming, GatherLast? last, bool fresh, DateTime? now = null)
    {
        if (!canRun) return Card("off", ViewTone.Stop, Idle, "자동 채집을 쓸 수 없어요", "이 창에서는 재료를 대신 캘 수 없어요");
        if (Digging(snap, now ?? DateTime.Now) is { } digging) return digging;

        string name = kingdom is null ? "" : GatherNames.Kingdom(kingdom).Full;
        string where = area.Length > 0 ? area : name;
        string readyTitle = spots.Count > 0 ? $"{where} · {spots.Count}곳을 돌아요" : "캘 자리가 없어요";
        if (snap.Running) return Blocked(readyTitle, snap);
        string can = kingdom is null ? "" : Now(kingdom), later = kingdom is null ? "" : Later(kingdom);
        string notYet = later.Length > 0 ? $"{later} · 광석 · 보석" : "광석 · 보석";
        if (kingdom is null || spots.Count == 0)
            return Card("none", ViewTone.Stop, Idle, readyTitle,
                kingdom is { Origin: null } ? "이 나라는 지도 자료에 좌표 기준이 없어서 아직 못 해요"
                : can.Length == 0 ? $"이 나라에는 지금 대신 캘 수 있는 재료가 없어요 (아직 안 캐는 것: {notYet})"
                : $"지금은 {can}만 캐요 — 아래 재료에서 켜 주세요 (아직 안 캐는 것: {notYet})");
        if (confirming)
            return Card("confirm", ViewTone.Warn, "확인", "정말 시작할까요?",
                $"게임에서 {name}의 「맵 탐색」 화면을 띄워 두세요. 캐는 동안에는 게임을 만지지 말아 주세요", ConfirmText, enabled: true, cancel: true);
        if (fresh && last is not null) return Done(last);
        return Card("ready", ViewTone.Stop, Idle, readyTitle, $"{Count(spots)} — 지도에 켜 둔 자리만 돌아요 (아직 안 캐는 것: {notYet})", enabled: true);
    }

    /// <summary>「이어서 돌기」 의 카드 (여러 나라를 한 번에).</summary>
    /// <param name="stops"><see cref="GatherRoutes.Stops"/> 가 준 것.</param>
    public static GatherCard BuildRoute(IReadOnlyList<GatherStop> stops, MacroSnapshot snap, bool canRun, bool confirming, GatherLast? last, bool fresh, DateTime? now = null)
    {
        if (!canRun) return Card("off", ViewTone.Stop, Idle, "자동 채집을 쓸 수 없어요", "이 창에서는 재료를 대신 캘 수 없어요");
        if (Digging(snap, now ?? DateTime.Now) is { } digging) return digging;
        var spots = stops.SelectMany(s => s.Spots).ToList();
        string title = stops.Count switch
        {
            0 => "캘 재료를 골라 주세요",
            1 => $"{GatherNames.Kingdom(stops[0].Kingdom).Full} · {spots.Count}곳을 돌아요",
            _ => $"{(stops.Count < Numbers.Length ? Numbers[stops.Count] : stops.Count.ToString(CultureInfo.InvariantCulture))} 나라 · {spots.Count}곳을 이어서 돌아요",
        };
        if (snap.Running) return Blocked(title, snap);
        if (stops.Count == 0) return Card("none", ViewTone.Stop, Idle, title, "위에서 재료를 하나 이상 켜면 시작할 수 있어요");
        if (confirming)
            return Card("confirm", ViewTone.Warn, "확인", "정말 시작할까요?",
                "게임에서 「맵 탐색」 화면을 띄워 두세요. " + (stops.Count > 1 ? "지금 있는 나라부터 돌고, 다음 나라로는 차원문의 「전송」 을 눌러 옮겨요. " : "다른 나라에 있으면 차원문의 「전송」 을 눌러 옮겨요. ")
                + "도는 동안에는 게임을 만지지 말아 주세요", ConfirmText, enabled: true, cancel: true);
        if (fresh && last is not null) return Done(last);
        return Card("ready", ViewTone.Stop, Idle, title, $"{GatherRoutes.Minutes(spots.Count)}분쯤 걸려요 (나라 옮기는 시간은 빼고) — {string.Join(" · ", stops.Select(s => Count(s.Spots)))}", enabled: true);
    }

    /// <summary>몇 번째 나라인지 「바위의 나라 · 2 / 3」 (카드 · 작은 창이 같이 쓴다 · 한 나라만 돌면 null).</summary>
    public static string? Where(GatherTripStep? step) => step is null ? null : $"{GatherNames.Kingdom(step.Kingdom).Full} · {step.Index} / {step.Count}";

    /// <summary>손으로 나라를 옮기기를 기다리는 중이면 그 글 (카드 · 작은 창이 같이 쓴다). 아니면 null.</summary>
    public static (string Title, string Sub)? Waiting(GatherTripStep? step, DateTime now)
    {
        if (step is not { WaitUntil: { } until }) return null;
        int left = Math.Max(0, (int)Math.Ceiling((until - now).TotalSeconds));
        return ($"{GatherNames.Kingdom(step.Kingdom).Full}로 옮겨 주세요", $"옮기면 저절로 이어서 해요 · {(left >= 60 ? $"{left / 60}분 {left % 60}초" : $"{left}초")} 남음");
    }

    // ───── 두 카드가 같이 쓰는 것 ─────

    private const string Idle = "멈춰 있어요", Check = "확인이 필요해요";
    private static readonly string[] Numbers = ["", "한", "두", "세", "네", "다섯", "여섯", "일곱"];

    private static GatherCard Card(string state, ViewTone tone, string pill, string title, string sub, string primary = Go, bool enabled = false, bool stop = false, bool cancel = false) =>
        new(state, tone, pill, title, sub, primary, stop, enabled, cancel);

    private static GatherCard Blocked(string title, MacroSnapshot snap) =>
        Card("blocked", ViewTone.Stop, Idle, title, snap.Kind == MacroKind.Homework ? "숙제 사기가 끝난 뒤에 할 수 있어요" : "던전 매크로가 멈춘 뒤에 할 수 있어요");

    /// <summary>자동 채집이 도는 중이면 그 모습 (어느 쪽을 골라 두었든 같다).</summary>
    private static GatherCard? Digging(MacroSnapshot snap, DateTime now)
    {
        if (!snap.Running || snap.Kind != MacroKind.Gather) return null;
        if (snap.StopAsked) return Card("stopping", ViewTone.Warn, "멈추는 중", "멈추는 중이에요", "하던 걸음까지만 하고 멈춰요", StopText, stop: true);
        if (Waiting(snap.Step, now) is var (title, sub)) return Card("running", ViewTone.Warn, "기다리는 중", title, sub, StopText, enabled: true, stop: true);
        string line = snap.Lines.Count > 0 ? DungeonViews.Message(snap.Lines[^1]) : "";
        return Card("running", ViewTone.Run, "캐는 중", Where(snap.Step) ?? "재료를 캐는 중이에요",
            line.Length > 0 ? line : "게임을 만지지 말고 기다려 주세요", StopText, enabled: true, stop: true);
    }

    private static GatherCard Done(GatherLast last)
    {
        if (last.Problem.Length > 0) return Card("done", ViewTone.Warn, Check, "자동 채집이 멈췄어요", last.Problem, enabled: true);
        if (last.Trip is { } trip) return DoneTrip(trip);
        if (last.Run is not { } run) return Card("done", ViewTone.Stop, Idle, "끝났어요", "", enabled: true);
        if (run.Result is not { } result) return Card("done", ViewTone.Warn, Check, "시작하지 못했어요", run.Why, enabled: true);
        string got = Got(result);
        string seen = Seen(result);
        return result.End switch
        {
            GatherEnd.Done => Card("done", ViewTone.Stop, "끝났어요", got.Length > 0 ? $"{got} 캤어요" : Nothing(result.Unread), result.Why.Length > 0 ? $"{seen} · {result.Why}" : seen, enabled: true),
            GatherEnd.LookOnly => Card("done", ViewTone.Stop, Idle, "보기만 했어요", result.Why, enabled: true),
            GatherEnd.Stopped => Card("done", ViewTone.Stop, Idle, got.Length > 0 ? $"멈췄어요 · {got}" : "멈췄어요", seen, enabled: true),
            _ => Card("done", ViewTone.Warn, Check, got.Length > 0 ? $"중간에 멈췄어요 · {got}" : "중간에 멈췄어요", result.Why.Length > 0 ? result.Why : seen, enabled: true),
        };
    }

    private static GatherCard DoneTrip(GatherTripRun trip)
    {
        string got = Got(trip), seen = Seen(trip);
        switch (trip.End)
        {
            case TripEnd.NotStarted: return Card("done", ViewTone.Warn, Check, "시작하지 못했어요", trip.Why, enabled: true);
            case TripEnd.LookOnly: return Card("done", ViewTone.Stop, Idle, "보기만 했어요", trip.Why, enabled: true);
            case TripEnd.Stopped: return Card("done", ViewTone.Stop, Idle, got.Length > 0 ? $"멈췄어요 · {got}" : "멈췄어요", seen, enabled: true);
            case TripEnd.Lost:
                string missed = string.Join(" · ", trip.Legs.Where(l => l.Runs.All(r => r.Result is null)).Select(l => GatherNames.Kingdom(l.Kingdom).Short));
                return Card("done", ViewTone.Warn, Check, got.Length > 0 ? $"중간에 멈췄어요 · {got}" : "중간에 멈췄어요",
                    missed.Length > 0 ? $"{Korean.Josa(missed, "은", "는")} 못 갔어요 — {trip.Why}" : trip.Why, enabled: true);
            default:
                var left = Held(trip);
                // 다 돌았어도 한 등급을 일찍 그만했으면 (하루 한도 · 두 번 이어서 못 캠) 그 까닭
                var early = trip.Legs.Where(l => l.Note.Length == 0 && l.Runs.Count > 0 && l.Runs[^1].Result is { End: GatherEnd.Done, Why.Length: > 0 }).Select(l => $"{GatherNames.Kingdom(l.Kingdom).Full}: {l.Runs[^1].Result!.Why}");
                return Card("done", left.Count > 0 ? ViewTone.Warn : ViewTone.Stop, left.Count > 0 ? Check : "끝났어요",
                    got.Length > 0 ? $"{got} 캤어요" : Nothing(trip.Legs.SelectMany(l => l.Runs).Sum(r => r.Result?.Unread ?? 0)), string.Join(" · ", [seen, .. left, .. early]), enabled: true);
        }
    }

    private static string Nothing(int unread) => unread > 0 ? "캔 것을 읽지 못했어요" : "캔 것이 없어요";
}
