using Sxs.Core.Emulators;
using Sxs.Core.Screens;

namespace Sxs.Core.Run;

public enum LiveResult
{
    /// <summary>매크로가 돌았다 (스스로 멈췄든 멈춰 달라고 했든).</summary>
    Ran,
    /// <summary>다른 매크로가 에뮬레이터를 쓰고 있어서 시작하지 않았다.</summary>
    Busy,
    /// <summary>에뮬레이터를 못 찾았거나 꺼져 있다.</summary>
    NotReady,
    /// <summary>화면을 못 찍었다.</summary>
    NoCapture,
    /// <summary>찍힌 화면 크기가 화면 자료와 다르다.</summary>
    WrongSize,
}

/// <summary>실제 에뮬레이터로 던전 매크로를 돌릴 때 필요한 것들.</summary>
public sealed record LiveRequest
{
    public required GameData Data { get; init; }
    public string DungeonId { get; init; } = "haesingung";
    public string DifficultyId { get; init; } = "hard";
    public RunOptions Options { get; init; } = new();
    public required IEmulator Emulator { get; init; }

    /// <summary>에뮬레이터 잠금 잡기 (못 잡으면 null). 보통 <see cref="EmulatorLock.TryTake"/> — PowerShell 판 매크로와 같은 잠금이다.</summary>
    public required Func<IDisposable?> TakeLock { get; init; }

    public required IClock Clock { get; init; }
    public required IRandom Random { get; init; }
    public required IRunLog Log { get; init; }
    public Func<bool> StopRequested { get; init; } = () => false;
    public Atlas? Atlas { get; init; }
    public string AtlasProblem { get; init; } = "";
    public IClaimConfirmFinder? ClaimConfirm { get; init; }
    public string ClaimConfirmProblem { get; init; } = "";
    public IPeopleBook? People { get; init; }

    /// <summary>모르는 화면을 남기는 곳. 보기만 할 때는 안 넘긴다 (보기만 하는데 파일이 생기지 않게).</summary>
    public IUnknownScreens? Unknown { get; init; }

    /// <summary>
    /// 실제로 누를지. **기본은 안 누른다**: 찍고 읽기만 하고, 누르려던 것은 기록에 「(누르지 않음)」 으로만 남긴다.
    /// 그때는 「최근 만난 사람」 에도 남기지 않는다.
    /// </summary>
    public bool Press { get; init; }
}

/// <summary>결과와 돈 바퀴 수, 시작 전 점검에서 본 것 (사람이 읽을 줄들).</summary>
public sealed record LiveOutcome(LiveResult Result, int Cycles, IReadOnlyList<string> Checks);

/// <summary>
/// 실제 에뮬레이터로 던전 매크로 돌리기. PowerShell 판 macro.ps1 의 시작 부분:
/// 잠금을 잡고 (다른 매크로가 돌면 시작하지 않는다) → 에뮬레이터를 점검하고 (찾기 · 켜져 있나 · 한 장 찍어 크기 보기) → 몸통을 돌린다.
/// 잠금은 끝날 때까지 쥐고 있는다.
/// </summary>
public static class LiveSession
{
    private sealed class Nothing : IDisposable
    {
        public void Dispose()
        {
        }
    }

    /// <summary>보기만 할 때의 장부: 블랙리스트는 그대로 보되 「최근 만난 사람」 에는 남기지 않는다 (보기만 하는데 파일이 바뀌지 않게).</summary>
    private sealed class LookOnlyPeople(IPeopleBook inner) : IPeopleBook
    {
        public int BlackCount => inner.BlackCount;

        public string ReaderProblem => inner.ReaderProblem;

        public BlackHit? Check(Vision.Picture frame, People.MatchNames names, bool remember) => inner.Check(frame, names, remember: false);
    }

    public static async Task<LiveOutcome> RunAsync(LiveRequest r, CancellationToken ct = default)
    {
        void Log(string message) => r.Log.Line(r.Clock.Now, message);

        // 자료가 잘못됐으면 (없는 던전 · 난이도) 에뮬레이터를 건드리기 전에 끝난다
        var emulator = r.Press ? r.Emulator : new DryEmulator(r.Emulator, Log);
        var runner = DungeonRunner.Create(r.Data, r.DungeonId, r.DifficultyId, r.Options, new RunParts
        {
            Emulator = emulator,
            Clock = r.Clock,
            Random = r.Random,
            Log = r.Log,
            StopRequested = r.StopRequested,
            Atlas = r.Atlas,
            AtlasProblem = r.AtlasProblem,
            ClaimConfirm = r.ClaimConfirm,
            ClaimConfirmProblem = r.ClaimConfirmProblem,
            People = r.Press || r.People is null ? r.People : new LookOnlyPeople(r.People),
            Unknown = r.Press ? r.Unknown : null,
        });

        using var held = r.TakeLock();
        if (held is null)
        {
            Log("다른 매크로가 이미 돌고 있어서 시작하지 않아요");
            return new LiveOutcome(LiveResult.Busy, 0, []);
        }

        // 점검은 읽기만 한다. 잠금은 위에서 이미 잡았다
        var report = await EmulatorProbe.RunAsync(r.Emulator, () => new Nothing(), null, ct);
        if (report.Result != ProbeResult.Ok)
        {
            Log(report.Lines.Count > 0 ? report.Lines[^1] + " — 시작하지 않아요" : "에뮬레이터를 쓸 수 없어서 시작하지 않아요");
            var why = report.Result == ProbeResult.NoCapture ? LiveResult.NoCapture : LiveResult.NotReady;
            return new LiveOutcome(why, 0, report.Lines);
        }
        var first = report.Shot!.Picture!;
        if (first.Width != EmulatorProbe.ExpectedWidth || first.Height != EmulatorProbe.ExpectedHeight)
        {
            Log($"찍힌 화면이 {first.Width} x {first.Height} 예요. {EmulatorProbe.ExpectedWidth} x {EmulatorProbe.ExpectedHeight} 이어야 화면을 알아봐요 — "
                + $"{r.Emulator.Name} 화면 설정을 맞춘 뒤 다시 시작해 주세요");
            return new LiveOutcome(LiveResult.WrongSize, 0, report.Lines);
        }

        if (!r.Press) Log("보기만 해요 — 누르기는 보내지 않고 기록에 「(누르지 않음)」 으로만 남겨요");
        int cycles = await runner.RunAsync(ct);
        return new LiveOutcome(LiveResult.Ran, cycles, report.Lines);
    }
}
