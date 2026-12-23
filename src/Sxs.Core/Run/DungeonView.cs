using System.Globalization;

namespace Sxs.Core.Run;

/// <summary>상태 알약의 점 색: 도는 중 = 초록 · 쉬는 중 = 파랑 · 멈춤 = 회색 · 확인 필요 = 주황.</summary>
public enum ViewTone
{
    Run,
    Break,
    Stop,
    Warn,
}

/// <summary>던전 화면 위쪽 띠에 보이는 것 전부.</summary>
public sealed record DungeonView(
    ViewTone Tone, string Pill, string Title, string Sub, string Cycles, string Elapsed, string BreakLabel, string BreakValue);

/// <summary>
/// 매크로의 지금 모습 → 창에 보일 말. PowerShell 판 창(gui.ps1)의 $StateText · Show-Status · Stop-Macro · On-Exited 를 옮긴 것.
/// 창은 여기서 받은 말을 그대로 적기만 한다.
/// </summary>
public static class DungeonViews
{
    public const string ReadyTitle = "준비됐어요";
    public const string EndedTitle = "멈췄어요";
    public const string ReadySub = "게임을 저택 · 노트 · 일일 던전 화면 중 아무 데나 두고 시작하기를 눌러 주세요";

    /// <summary>매크로가 알리는 상태 이름 → (제목, 설명).</summary>
    public static readonly IReadOnlyDictionary<string, (string Title, string Sub)> States = new Dictionary<string, (string, string)>(StringComparer.Ordinal)
    {
        ["starting"] = ("시작하는 중이에요", "화면을 처음 확인하고 있어요"),
        ["list"] = ("던전 목록", "고른 던전을 누르는 중이에요"),
        ["list_via"] = ("던전 목록", "고른 던전 카드가 안 보여서 옆 던전으로 들어가 화살표로 넘겨요"),
        ["ready"] = ("던전 화면", "고른 곳이면 매칭을, 아니면 탭 · 화살표로 찾아가요"),
        ["locked"] = ("잠긴 난이도", "아직 못 여는 난이도 화면이라 고른 곳으로 넘기는 중이에요"),
        ["matching"] = ("매칭 기다리는 중", "같이 갈 사람을 찾고 있어요"),
        ["accept"] = ("매칭 성공", "수락을 누르는 중이에요"),
        ["accept_partner"] = ("매칭 성공 (파트너)", "파트너가 낀 매칭이에요 · 수락을 누르는 중이에요"),
        ["prep"] = ("전투 준비", "준비를 누르는 중이에요"),
        ["lobby"] = ("로비 맵", "다음 맵에 투표하는 중이에요"),
        ["result"] = ("결과 화면", "나가기를 누르는 중이에요"),
        ["result_claim"] = ("결과 화면", "보상 수령을 누르는 중이에요"),
        ["result_skip"] = ("결과 화면", "보상은 안 받고 나가는 중이에요"),
        ["claim_confirm"] = ("보상 수령 확인 창", "확인을 누르는 중이에요"),
        ["leave_confirm"] = ("나가기 확인 창", "보상은 안 받고 나가는 중이에요"),
        ["result_done"] = ("결과 화면", "보상을 받았어요 · 나가기를 누르는 중이에요"),
        ["unknown"] = ("전투 중", "전투나 로딩 화면이라 기다리고 있어요"),
        ["break"] = ("쉬는 중", "사람처럼 잠깐 쉬고 있어요"),
        ["home"] = ("저택", "노트로 가는 중이에요"),
        ["note"] = ("노트 메뉴", "일일 던전으로 가는 중이에요"),
        ["stopped"] = ("멈추는 중이에요", "마무리하고 있어요"),
    };

    /// <summary>지난 시간: 0:00:00 꼴 (시간은 자릿수 제한 없음).</summary>
    public static string Span(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return string.Create(CultureInfo.InvariantCulture, $"{(int)Math.Floor(t.TotalHours)}:{t.Minutes:D2}:{t.Seconds:D2}");
    }

    /// <summary>남은 쉬는 시간: 00:00 꼴 (분은 자릿수 제한 없음).</summary>
    public static string Short(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return string.Create(CultureInfo.InvariantCulture, $"{(int)Math.Floor(t.TotalMinutes):D2}:{t.Seconds:D2}");
    }

    /// <summary>기록 한 줄(「MM-dd HH:mm:ss  말」)에서 말만. 그 꼴이 아니면 줄 그대로.</summary>
    public static string Message(string line) => HasTime(line) ? line[16..].Trim() : line.Trim();

    /// <summary>기록 한 줄에서 시각(HH:mm:ss)만. 그 꼴이 아니면 빈칸.</summary>
    public static string Time(string line) => HasTime(line) ? line.Substring(6, 8) : "";

    /// <summary>기록 한 줄이 덧붙임 줄인가 (말이 두 칸 들여 써져 있다 — 누른 자리 따위).</summary>
    public static bool IsDetail(string line) => HasTime(line) && line.Length > 18 && line[16] == ' ' && line[17] == ' ';

    private static bool HasTime(string line) =>
        line.Length >= 16 && line[2] == '-' && line[5] == ' ' && line[8] == ':' && line[11] == ':' && line[14] == ' ' && line[15] == ' '
        && char.IsAsciiDigit(line[0]) && char.IsAsciiDigit(line[6]);

    /// <param name="emulatorName">에뮬레이터 이름 (안내 글에 쓴다).</param>
    /// <param name="dungeonName">고른 던전 이름 (목록 화면 설명에 쓴다 · 모르면 빈칸).</param>
    /// <param name="atlasName">화면 지도의 화면 id → 이름 (모르면 null).</param>
    public static DungeonView Of(MacroSnapshot s, DateTime now, string emulatorName, string dungeonName, Func<string, string?> atlasName)
    {
        var status = s.Status;
        string cycles = (status?.Cycles ?? s.Outcome?.Cycles ?? 0).ToString(CultureInfo.InvariantCulture);
        string last = s.Lines.Count > 0 ? Message(s.Lines[^1]) : "";

        if (!s.Running)
        {
            string elapsed = status is null ? "0:00:00" : Span(status.Updated - status.Started);
            DungeonView Ended(ViewTone tone, string pill, string title, string sub) => new(tone, pill, title, sub, cycles, elapsed, "다음 쉬는 시간", "-");

            if (s.Runs == 0) return Ended(ViewTone.Stop, "멈춰 있어요", ReadyTitle, ReadySub);
            if (s.Problem.Length > 0) return Ended(ViewTone.Warn, "확인이 필요해요", "매크로가 멈췄어요", s.Problem);
            return s.Outcome?.Result switch
            {
                LiveResult.Busy => Ended(ViewTone.Warn, "다른 매크로가 돌고 있어요", "다른 매크로가 돌고 있어요", "그게 멈춘 뒤에 다시 시작해 주세요"),
                LiveResult.NotReady => Ended(ViewTone.Warn, "확인이 필요해요", "시작하지 못했어요",
                    s.Outcome.Checks.Count > 0 ? s.Outcome.Checks[^1] : Korean.Josa(emulatorName, "을", "를") + " 쓸 수 없어요"),
                LiveResult.NoCapture => Ended(ViewTone.Warn, "확인이 필요해요", "화면을 못 찍었어요", Korean.Josa(emulatorName, "을", "를") + " 껐다 켜 보세요"),
                LiveResult.WrongSize => Ended(ViewTone.Warn, "확인이 필요해요", "화면 크기가 달라요", last),
                _ => Ended(ViewTone.Stop, "멈춰 있어요", EndedTitle, last),
            };
        }

        string state = status?.State ?? "starting";
        var (title, sub) = States.TryGetValue(state, out var known) ? known : (state, "");
        // 던전 흐름 밖인데 화면 지도에 있는 화면 (공지 창 · 퀘스트 …) — 「전투 중」 대신 그 이름
        if (state == "unknown" && !string.IsNullOrEmpty(status?.Screen) && atlasName(status.Screen) is { } named)
        {
            title = "지금 화면: " + named;
            sub = "던전 매크로가 쓰는 화면이 아니라 기다려요";
        }
        if (state == "list" && dungeonName.Length > 0) sub = Korean.Josa(dungeonName, "을", "를") + " 누르는 중이에요";

        string running = status is null ? "0:00:00" : Span(now - status.Started);
        if (state == "break" && status?.BreakUntil is { } until)
            return new DungeonView(ViewTone.Break, "쉬는 중이에요", title, sub, cycles, running, "쉬는 시간 남음", Short(until - now));

        string next = "-";
        if (status is not null)
        {
            int left = status.NextBreak - status.Cycles;
            next = !status.Breaks ? "안 쉬어요" : left <= 0 ? "곧" : $"{left}바퀴 뒤";
        }
        return s.StopAsked
            ? new DungeonView(ViewTone.Warn, "멈추는 중이에요", title, "지금 하던 동작만 끝내고 멈춰요", cycles, running, "다음 쉬는 시간", next)
            : new DungeonView(ViewTone.Run, "도는 중이에요", title, sub, cycles, running, "다음 쉬는 시간", next);
    }
}
