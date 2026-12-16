namespace Sxs.Core.Chat;

/// <summary>Alt + Enter 를 누른 때 맨 앞에 있던 게임 창.</summary>
public readonly record struct BarGame(IntPtr Window, string EmulatorId);

/// <summary>
/// 한글 입력칸의 판단 (창 · 키보드와 상관없는 부분 · 맥 일꾼의 KoreanBarPlan 과 같은 값).
/// 게임 위에 뜬 작은 입력칸에 쓴 글을 클립보드로 옮겨 Ctrl+V 로 붙여 넣고, 발송 버튼은 엔터로 보내기와 같은 길(<see cref="SendGate"/>)로 누른다.
/// </summary>
public static class KoreanBarPlan
{
    /// <summary>입력칸 크기 (창 단위 · 화면 배율을 곱하기 전).</summary>
    public const int Width = 480;
    public const int Height = 52;

    /// <summary>입력칸이 닫히고 게임 창이 다시 키보드를 받아서, 에뮬레이터가 클립보드를 안드로이드로 옮길 시간 (ms).</summary>
    public const int FocusMs = 300;

    /// <summary>붙여 넣은 글이 게임 입력칸에 들어갈 시간 (ms).</summary>
    public const int PasteMs = 450;

    /// <summary>발송 버튼이 아직 다른 모습이면 조금 뒤 다시 본다 (ms · 모두 몇 번).</summary>
    public const int RetryMs = 350;
    public const int Tries = 3;

    /// <summary>보낼 글: 줄바꿈은 빈칸으로(게임 입력칸은 한 줄), 앞뒤 빈칸은 뗀다. 남는 게 없으면 null.</summary>
    public static string? Clean(string? text)
    {
        string line = (text ?? "").ReplaceLineEndings(" ").Trim();
        return line.Length == 0 ? null : line;
    }

    /// <summary>
    /// 입력칸 왼쪽 위 자리 (픽셀): 게임 창 아래에 자리가 있으면 바로 아래, 없으면(전체 화면 · 큰 창) 창 안 위쪽.
    /// 어느 쪽이든 쓸 수 있는 화면(작업 표시줄 뺀 곳) 밖으로는 안 나간다.
    /// </summary>
    /// <param name="scale">화면 배율 (100% = 1)</param>
    public static (int Left, int Top) Origin(WindowBox game, WindowBox work, double scale = 1)
    {
        int width = (int)Math.Round(Width * scale), height = (int)Math.Round(Height * scale), gap = (int)Math.Round(8 * scale);
        int top = game.Top + game.Height + gap;
        if (top + height > work.Top + work.Height - gap) top = game.Top + (int)Math.Max(44 * scale, game.Height * 0.08);
        int left = game.Left + (game.Width - width) / 2;
        return (
            Math.Max(work.Left + gap, Math.Min(left, work.Left + work.Width - gap - width)),
            Math.Max(work.Top + gap, Math.Min(top, work.Top + work.Height - gap - height)));
    }

    /// <summary>글이 게임에 들어갔다고 볼 수 있나 (아니면 다음에 열 때 쓰던 글을 되살린다).</summary>
    public static bool Landed(SendVerdict verdict) => verdict is SendVerdict.Press or SendVerdict.NoSpot or SendVerdict.Outdated;

    /// <summary>한글 입력칸으로 보낸 뒤 「최근」 줄에 보일 말 (해요체).</summary>
    public static string Note(SendVerdict verdict) => verdict switch
    {
        SendVerdict.Press => "한글 입력칸에서 보냈어요",
        SendVerdict.NoSpot => "붙여 넣었어요 · 발송 버튼을 지정하면 보내기까지 해요",
        SendVerdict.Outdated => "붙여 넣었어요 · 발송 버튼을 한 번 다시 지정해 주세요",
        SendVerdict.NoScreen => "붙여 넣었지만 게임 화면을 못 찾아서 발송은 안 눌렀어요",
        SendVerdict.Different => "붙여 넣었지만 발송 버튼이 안 보여서 안 눌렀어요",
        SendVerdict.NotFront => "게임 창이 앞에 없어서 안 넣었어요",
        SendVerdict.Elevated => "에뮬레이터가 관리자 권한으로 켜져 있어서 못 넣었어요 · 권한 없이 다시 켜 주세요",
        SendVerdict.Error => "붙여 넣거나 누르다가 오류가 났어요",
        _ => "",
    };
}
