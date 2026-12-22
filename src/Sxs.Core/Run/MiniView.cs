using Sxs.Core.Gather;

namespace Sxs.Core.Run;

/// <summary>작은 창(최소화했을 때 맨 위에 뜨는 것)에 보이는 것 전부.</summary>
/// <param name="Homework">아이콘: 숙제 · 자동 채집(달력) · 아니면 던전(문).</param>
/// <param name="Stop">단추가 「멈추기」 인가 (아니면 「시작하기」).</param>
/// <param name="CanPress">단추를 누를 수 있나.</param>
public sealed record MiniView(ViewTone Tone, bool Homework, string Title, string Sub, bool Stop, bool CanPress)
{
    public string Action => Stop ? "멈추기" : "던전 시작하기";
}

public static class MiniViews
{
    /// <param name="view">던전 화면 위쪽 띠에 지금 보이는 것 (알림까지 얹은 것).</param>
    /// <param name="picked">고른 던전 (「해신궁 유적 · 어려움」).</param>
    /// <param name="ready">시작할 수 있나.</param>
    /// <param name="now">지금 (남은 시간을 셀 때 · 기본은 진짜 지금).</param>
    public static MiniView Of(MacroSnapshot s, DungeonView view, string picked, bool ready, DateTime? now = null)
    {
        string last = s.Lines.Count > 0 ? DungeonViews.Message(s.Lines[^1]) : "";
        bool homework = s.Kind != MacroKind.Dungeon;
        bool gather = s.Kind == MacroKind.Gather;
        string count = $"{view.Cycles}바퀴 · {view.Elapsed}";

        if (s.Running)
        {
            if (s.StopAsked) return new(ViewTone.Warn, homework, "멈추는 중이에요", "지금 하던 동작만 끝내고 멈춰요", true, false);
            if (gather && GatherAutoViews.Waiting(s.Step, now ?? DateTime.Now) is var (title, sub)) return new(ViewTone.Warn, true, title, sub, true, true);
            if (homework) return new(ViewTone.Run, true, gather ? GatherAutoViews.Where(s.Step) ?? "재료 캐는 중이에요" : "숙제 사는 중이에요", last, true, true);
            return view.Tone == ViewTone.Break
                ? new(ViewTone.Break, false, "쉬는 중이에요", $"{view.BreakValue} 뒤에 이어서 해요 · {view.Cycles}바퀴", true, true)
                : new(view.Tone, false, view.Title, count, true, true);
        }
        if (view.Title != DungeonViews.ReadyTitle)
            return new(view.Tone, false, view.Title, view is { Tone: ViewTone.Stop, Title: DungeonViews.EndedTitle } ? count : view.Sub, false, ready);
        return homework && s.Runs > 0
            ? new(ViewTone.Stop, true, gather ? "자동 채집이 끝났어요" : "숙제 사기가 끝났어요", last, false, ready)
            : new(ViewTone.Stop, false, "멈춰 있어요", picked, false, ready);
    }
}
