using Sxs.Core.Emulators;
using Sxs.Core.Screens;

namespace Sxs.Core.Run;

/// <summary>「지금 화면 확인」 의 답: 창에 보일 제목 · 설명과, 점검에서 본 것 (사람이 읽을 줄들).</summary>
public sealed record ScreenCheckResult(ProbeResult Result, string Title, string Sub, IReadOnlyList<string> Lines)
{
    /// <summary>던전 화면 표에서 찾은 화면 이름 (home · note · list …). 없으면 빈칸.</summary>
    public string State { get; init; } = "";

    /// <summary>화면 지도에서 찾은 화면 id. 없으면 빈칸.</summary>
    public string ScreenId { get; init; } = "";

    /// <summary>제대로 찍었는데 표 · 지도 어디에도 없는 화면.</summary>
    public bool Unknown { get; init; }
}

/// <summary>
/// 「지금 화면 확인」: 읽기만 하는 점검(<see cref="EmulatorProbe"/>)을 하고 찍힌 화면에 이름을 붙인다. **누르지 않는다.**
/// PowerShell 판 macro.ps1 -Probe 와 창의 On-ProbeDone 자리.
/// </summary>
public static class ScreenCheck
{
    public static async Task<ScreenCheckResult> RunAsync(
        IEmulator emulator, Func<IDisposable?> takeLock, ScreenTable? table, Atlas? atlas, CancellationToken ct = default)
    {
        var report = await EmulatorProbe.RunAsync(emulator, takeLock, null, ct).ConfigureAwait(false);
        string name = emulator.Name;
        ScreenCheckResult Say(string title, string sub) => new(report.Result, title, sub, report.Lines);

        switch (report.Result)
        {
            case ProbeResult.Busy:
                return Say("다른 매크로가 돌고 있어요", "그게 멈춘 뒤에 다시 확인해 주세요");
            case ProbeResult.NotReady:
                return Say("에뮬레이터에 연결하지 못했어요", report.Lines.Count > 0 ? report.Lines[^1] : "");
            case ProbeResult.NoCapture:
                return Say("화면을 못 찍었어요", Korean.Josa(name, "을", "를") + " 껐다 켜 보세요");
        }

        var frame = report.Shot!.Picture!;
        if (frame.Width != EmulatorProbe.ExpectedWidth || frame.Height != EmulatorProbe.ExpectedHeight)
            return Say($"화면 크기가 {frame.Width} x {frame.Height} 이에요",
                $"게임 화면이 {EmulatorProbe.ExpectedWidth} x {EmulatorProbe.ExpectedHeight} 세로로 찍히게 {name} 해상도를 바꿔 주세요");

        if (table?.Find(frame) is { } found)
        {
            string state = found.Row.Name;
            string title = DungeonViews.States.TryGetValue(state, out var known) ? known.Title : state;
            if (table.FindCombo(frame) is { } combo) title += " · " + combo.Shown;
            return Say("지금 화면: " + title, "이 화면에서 시작하면 돼요") with { State = state };
        }
        if (atlas?.Find(frame) is { } screen)
            return Say("지금 화면: " + screen.Name, screen.IsPopup
                ? $"「{screen.Name}」 창이 떠 있어요 · 닫고 저택 · 노트 · 일일 던전 화면 중 한 곳으로 가 주세요"
                : "던전 매크로는 저택 · 노트 · 일일 던전 화면에서 시작해요") with { ScreenId = screen.Id };
        return Say("지금은 모르는 화면이에요", "저택 · 노트 · 일일 던전 화면 중 한 곳으로 가 주세요") with { Unknown = true };
    }
}
