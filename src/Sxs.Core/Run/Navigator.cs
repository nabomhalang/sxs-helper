using Sxs.Core.Emulators;
using Sxs.Core.Screens;
using Sxs.Core.Vision;

namespace Sxs.Core.Run;

/// <summary>한 번 본 것: 찍은 화면과 지도의 화면 (모르는 화면이면 null). 못 찍었으면 Frame 도 null 이고 ShotFailed.</summary>
public sealed record AtlasLook(Picture? Frame, AtlasScreen? Screen, bool ShotFailed);

/// <summary>찾아가기 결과. At = 마지막에 본 화면 (모르는 화면 · 못 찍음이면 null).</summary>
public sealed record GoResult(bool Ok, int Steps, string Why, AtlasScreen? At);

/// <summary>찾아가기에 필요한 것들.</summary>
public sealed record NavigatorParts
{
    public required IEmulator Emulator { get; init; }
    public required Atlas Atlas { get; init; }
    public required IClock Clock { get; init; }
    public required IRandom Random { get; init; }

    /// <summary>기록 한 줄.</summary>
    public required Action<string> Say { get; init; }

    public Func<bool> StopRequested { get; init; } = () => false;

    /// <summary>한 번 찾아가기에 누르는 걸음 수의 끝.</summary>
    public int MaxSteps { get; init; } = 15;

    /// <summary>생각과 다른 화면(그대로 · 다른 화면)이 이만큼 나오면 멈춤. 지도를 처음 실제로 맞춰 볼 때는 1.</summary>
    public int MaxWrong { get; init; } = 3;
}

/// <summary>
/// 화면 지도대로 한 화면까지 간다. PowerShell 판 lib/atlas.ps1 의 Invoke-GoTo · Wait-AtlasScreen · Invoke-AtlasStep.
/// 한 걸음마다: 지금 화면을 보고 → 길을 새로 찾아 첫 걸음만 → **누르기 직전에 한 번 더 보고** (그 사이 바뀌었으면 처음부터) → 누르고 → 다음 화면을 기다린다.
/// 지도에 없는 화면이면 **아무것도 안 누르고** 멈춘다. 지도는 화면 이름(제목 조각)만 본다 — 누를 것이 그 자리에 보이는지는 안 본다.
/// </summary>
public sealed class Navigator(NavigatorParts parts)
{
    /// <summary>길의 한 걸음을 누를 때 칸의 반폭 · 반높이 (옛 판 ±18 · ±14).</summary>
    public const int StepHalfWidth = 18;
    public const int StepHalfHeight = 14;

    private readonly NavigatorParts _p = parts;

    public Atlas Atlas => _p.Atlas;

    /// <summary>한 장 찍어 지도에서 찾는다. 크기가 900 x 1600 이 아니면 모르는 화면.</summary>
    public async Task<AtlasLook> LookAsync(CancellationToken ct = default)
    {
        var shot = await _p.Emulator.CaptureAsync(ct);
        if (shot.Picture is not { } frame) return new AtlasLook(null, null, true);
        if (frame.Width != EmulatorProbe.ExpectedWidth || frame.Height != EmulatorProbe.ExpectedHeight) return new AtlasLook(frame, null, false);
        return new AtlasLook(frame, _p.Atlas.Find(frame), false);
    }

    /// <summary>
    /// 아는 화면이 나올 때까지 (not 이면 그 화면이 아닐 때까지) 0.4 ~ 0.8초마다 다시 본다. waitMs 가 지나거나 멈춰 달라고 하면 마지막에 본 것.
    /// </summary>
    public async Task<AtlasLook> WaitAsync(int waitMs, string? not = null, CancellationToken ct = default)
    {
        var start = _p.Clock.Now;
        while (true)
        {
            var look = await LookAsync(ct);
            if (look.Screen is { } s && s.Id != not) return look;
            if ((_p.Clock.Now - start).TotalMilliseconds >= waitMs || _p.StopRequested()) return look;
            await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 400, 800)), ct);
        }
    }

    /// <summary>(x, y) 둘레 ±halfW · ±halfH 칸 안을 사람처럼 누른다. 기록에 적을 꼴(「x,y · ms」)을 준다.</summary>
    public async Task<string> TapAsync(int x, int y, int halfW, int halfH, CancellationToken ct = default)
    {
        var tap = Human.PickTap(_p.Random, new Box(x - halfW, y - halfH, x + halfW, y + halfH));
        await _p.Emulator.PressAsync(tap.X, tap.Y, tap.X2, tap.Y2, tap.DurationMs, ct);
        return tap.Shown;
    }

    /// <summary>지도의 한 걸음 (누르기 또는 안드로이드 키).</summary>
    public async Task<string> StepAsync(AtlasStep step, CancellationToken ct = default)
    {
        if (step.Tap is { } t) return await TapAsync(t.X, t.Y, StepHalfWidth, StepHalfHeight, ct);
        await _p.Emulator.KeyAsync(step.Key!.Value, ct);
        return $"키 {step.Key}";
    }

    /// <summary>
    /// to 화면까지 간다. 도착하면 Ok. 못 가면 까닭: 멈춰 달라고 함 · 못 찍음 · 모르는 화면(안 누름) · 길 없음 · 걸음 수 끝 · 눌러도 그대로 · 다른 화면.
    /// </summary>
    public async Task<GoResult> GoAsync(string to, CancellationToken ct = default)
    {
        if (_p.Atlas.Get(to) is not { } target) return new GoResult(false, 0, $"「{to}」 라는 화면이 지도에 없어요", null);
        int steps = 0, wrong = 0, looks = 0;
        var cur = await WaitAsync(6000, null, ct);
        while (true)
        {
            looks++;
            if (_p.StopRequested()) return new GoResult(false, steps, "멈춰 달라는 요청이 와서 멈춰요", cur.Screen);
            if (looks > _p.MaxSteps * 4) return new GoResult(false, steps, "화면이 자꾸 바뀌어서 멈춰요", cur.Screen);
            if (cur.Screen is not { } here)
                return new GoResult(false, steps, cur.ShotFailed ? "화면을 못 찍어서 멈춰요" : "지도에 없는 화면이라 아무것도 안 누르고 멈춰요", null);
            if (here.Id == to) return new GoResult(true, steps, "", here);
            if (steps >= _p.MaxSteps) return new GoResult(false, steps, $"{_p.MaxSteps}걸음 안에 못 가서 멈춰요", here);
            if (_p.Atlas.Route(here.Id, to) is not { Count: > 0 } route)
                return new GoResult(false, steps, $"{here.Name}에서 {target.Name}까지 가는 길이 지도에 없어요", here);

            var step = route[0];
            await _p.Clock.Delay(Human.ToInt(Human.LogNormal(_p.Random, 700, 0.4, 300, 2000)), ct);
            // 누르기 바로 앞에 한 번 더 (팝업이 늦게 떴거나 사람이 움직였으면 처음부터)
            var again = await LookAsync(ct);
            if (again.Screen?.Id != here.Id)
            {
                cur = await WaitAsync(6000, null, ct);
                continue;
            }
            string how = await StepAsync(step, ct);
            steps++;
            var next = _p.Atlas.Get(step.To)!;
            _p.Say($"  {here.Name} → {next.Name} 누름 ({how})");
            await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 700, 1200)), ct);
            cur = await WaitAsync(9000, here.Id, ct); // 길드 · 아레나는 불러오는 화면이 몇 초 있음
            if (cur.Screen is { } after && after.Id == here.Id)
            {
                wrong++;
                _p.Say($"  눌렀는데 화면이 그대로예요 ({wrong}번째)");
                if (wrong >= _p.MaxWrong) return new GoResult(false, steps, "눌러도 화면이 안 바뀌어서 멈춰요 (지도의 누를 자리가 실제와 다름)", after);
            }
            else if (cur.Screen is { } other && other.Id != step.To)
            {
                wrong++;
                _p.Say($"  {next.Name} 대신 {other.Name} 화면이 나왔어요 ({wrong}번째)");
                if (wrong >= _p.MaxWrong) return new GoResult(false, steps, $"{next.Name} 대신 {other.Name} 화면이 나와서 멈춰요 (지도가 실제와 다름)", other);
            }
        }
    }
}
