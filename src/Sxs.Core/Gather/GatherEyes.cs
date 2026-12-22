using Sxs.Core.Emulators;
using Sxs.Core.Maps;
using Sxs.Core.Run;
using Sxs.Core.Vision;

namespace Sxs.Core.Gather;

public enum GatherScreen { World, Map, Other, NoShot }

/// <param name="Kingdom">큰 지도면 그것이 어느 나라인가 (그 밖의 화면은 null).</param>
/// <param name="Invite">초대 띠가 떠 있는 화면이다 (기다리지 않고 본 것 — 이 화면에서는 누르지 않는다).</param>
/// <param name="Unlocated">큰 지도 읽기(<see cref="GatherParts.Locate"/>)만 못 한 장면 (그 밖의 까닭으로 Other 인 장면 — 초대 띠를 기다리다 그만둠 · 지도 위의 창 — 과 가른다).</param>
public sealed record GatherLook(GatherScreen Kind, Picture? Frame, BigMapFix? Fix, GatherKingdom? Kingdom, bool Invite = false, bool Unlocated = false);

/// <summary>
/// 채집의 눈과 손: 화면을 찍어 무슨 화면인지 알아보고 · 초대 띠가 걷히기를 기다리고 · 누른다.
/// 나라 하나를 도는 것(<see cref="GatherRunner"/>)과 나라를 옮기는 것이 같이 쓴다.
/// </summary>
/// <param name="kingdoms">큰 지도를 대 볼 나라들 (한 나라만 돌면 그 나라 하나).</param>
public sealed class GatherEyes(GatherParts parts, IReadOnlyList<GatherKingdom> kingdoms)
{
    private readonly GatherParts _p = parts;

    // 보기만 하는 판은 부른 쪽이 잊어도 여기서 막는다 (누르는 명령이 진짜 에뮬레이터로 가지 않게)
    public IEmulator Emulator { get; } = parts.Press || parts.Emulator is DryEmulator ? parts.Emulator : new DryEmulator(parts.Emulator, parts.Say);

    /// <summary>마지막으로 찍은 화면.</summary>
    public Picture? LastFrame { get; private set; }

    /// <summary>마지막으로 큰 지도에서 본 나라 · 그 지도를 읽은 것 (다음 장면은 그 언저리부터 본다) · 그 나라에서 밝게 본 칸.</summary>
    private GatherKingdom? _seen;
    private BigMapFix? _lastFix;
    private LitCells? _lit;
    private bool _emoteKept, _inviteKept, _inviteOutKept, _inviteOpen, _inviteWaited;
    /// <summary>초대 띠가 안 보인 장면이 이어진 수 (띠를 본 적이 없으면 처음부터 <see cref="GatherRunner.InviteClearShots"/>).</summary>
    private int _inviteClear = GatherRunner.InviteClearShots;
    /// <summary>초대 띠를 기다리다 끝났으면 그 끝 (Lost = 끝까지 안 사라짐 · Stopped = 기다리는 중에 멈춰 달라고 함).</summary>
    public GatherEnd? InviteEnd { get; private set; }
    private int _covered;
    /// <summary>마지막으로 못 찍은 까닭 (멈출 때 적는다) · 그것이 크기가 다른 그림이었나.</summary>
    public string ShotProblem { get; private set; } = "";
    public bool ShotOdd { get; private set; }
    /// <summary>다시 찍는 사이에 멈춰 달라고 해서 그만 찍었다 (못 찍은 것이 아니라 멈춘 것으로 끝낸다).</summary>
    public bool ShotStopped { get; private set; }
    /// <summary>방금 본 화면을 다시 찍어서 얻었다 (기다림의 기한을 그만큼 늦춘다 — <see cref="WaitAsync"/>).</summary>
    private bool _shotRetried;

    /// <summary>큰 지도로 못 읽은 화면이 어디서 걸렸는지 (기록에 남기는 꼬리말 — 다음에 고칠 때 본다).</summary>
    public string WhyNotMap(GatherLook look) => look.Frame is not { } frame || look.Kind != GatherScreen.Other ? ""
        : _covered >= GatherRunner.MaxCovered ? $" (큰 지도 위에 다른 창이 뜬 것 같아요 — 밝던 칸 {_covered}개가 어둡게 가려졌어요)"
        : $" (지도 읽기: {BigMap.Explain(frame, _seen ?? kingdoms[0])})";

    /// <summary>
    /// 화면 한 장. 못 찍으면(에뮬레이터가 아무것도 안 줌 · 그림이 아님 · 크기가 다름) 조금 쉬고 다시 찍는다 — <see cref="GatherRunner.MaxShotTries"/> 번 이어서 못 찍으면 null.
    /// </summary>
    private async Task<Picture?> ShootAsync(CancellationToken ct)
    {
        for (int tries = 1; ; tries++)
        {
            var shot = await Emulator.CaptureAsync(ct);
            if (shot.Picture is { Width: EmulatorProbe.ExpectedWidth, Height: EmulatorProbe.ExpectedHeight } frame)
            {
                if (tries > 1)
                {
                    _shotRetried = true;
                    _p.Say("  다시 찍었어요 — 이어서 해요");
                }
                return frame;
            }
            ShotOdd = shot.Picture is not null;
            ShotProblem = shot.Picture is { } odd ? $"화면 크기가 {odd.Width}x{odd.Height} 이에요"
                : shot.Problem.Length > 0 ? shot.Problem : "까닭을 몰라요";
            if (tries >= GatherRunner.MaxShotTries) return null;
            if (_p.StopRequested())
            {
                ShotStopped = true;
                return null;
            }
            _p.Say($"  화면을 못 찍었어요 ({ShotProblem}) — 잠깐 뒤 다시 찍어요");
            await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 1000, 1500)), ct);
        }
    }

    /// <param name="hold">
    /// 초대 띠가 떠 있으면 사라질 때까지 여기서 기다린다 (누르기 앞의 살핌은 다 이렇게).
    /// false = 기다리지 않고 그 화면을 그대로 돌려준다 (<see cref="GatherLook.Invite"/> 가 켜진다) — 캔 것을 읽는 고리처럼 기다리면 놓치는 곳에서.
    /// </param>
    public async Task<GatherLook> LookAsync(CancellationToken ct, bool hold = true)
    {
        if (await ShootAsync(ct) is not { } frame) return new GatherLook(GatherScreen.NoShot, null, null, null);
        LastFrame = frame;
        // 초대 띠(「파티 초대 … [X] / [✓]」)가 떠 있으면 아무것도 누르지 않고 사라지기를 기다린다 — 띠의 단추가 지도 · 재료를 누르는 곳 안에 있다.
        // 12-21 실제 게임: 미니맵을 누른 순간 큰 지도 위에 떴고, 어두운 머리띠 덕에 「밝던 칸 31개가 가려짐」 (문턱 30) 으로 겨우 알아채 멈췄다.
        // 「사라졌다」 는 띠가 안 보이는 장면이 **두 장 이어질 때**다 (Banner) — 띠가 미끄러지거나 흐려지며 나가는 중의 한 장을 「없다」 로 보고 바로 누르지 않게.
        bool invite = Banner(frame);
        if (invite && !hold)
        {
            if (!_inviteOpen) _p.Say("  초대 창이 떠 있어요 — 떠 있는 동안에는 누르지 않아요");
            _inviteOpen = true;
        }
        else if (invite)
        {
            _p.Say($"  초대 창이 떠 있어요 — 아무것도 누르지 않고 사라지기를 기다려요 (길어도 {GatherRunner.InviteWaitMs / 1000}초)");
            _inviteOpen = true;
            var since = _p.Clock.Now;
            while (invite)
            {
                if (_p.StopRequested() || (_p.Clock.Now - since).TotalMilliseconds >= GatherRunner.InviteWaitMs)
                {
                    InviteEnd = _p.StopRequested() ? GatherEnd.Stopped : GatherEnd.Lost;
                    return new GatherLook(GatherScreen.Other, frame, null, null);
                }
                // 띠가 보이는 동안은 1초쯤마다, 안 보이기 시작하면 반 초 뒤에 한 번 더 본다
                await _p.Clock.Delay(_inviteClear == 0 ? Human.ToInt(Human.Uniform(_p.Random, 800, 1200)) : Human.ToInt(Human.Uniform(_p.Random, 400, 600)), ct);
                if (await ShootAsync(ct) is not { } next) return new GatherLook(GatherScreen.NoShot, null, null, null);
                LastFrame = frame = next;
                invite = Banner(frame);
            }
            _inviteWaited = true;
        }
        if (!invite && _inviteOpen)
        {
            _inviteOpen = false;
            _p.Say("  초대 창이 사라졌어요 — 이어서 해요");
        }
        if (WorldReader.IsWorld(frame, _p.WorldMark, _p.WorldMark2, _p.WorldMark3))
        {
            // 탐색 단추는 안 보이고 얼굴 단추로만 알아본 첫 장면은 남긴다 — 실제 게임에서 그런 화면이 정말 맵 탐색 화면이었는지 나중에 본다
            if (!_emoteKept && WorldReader.WorldBy(frame, _p.WorldMark, _p.WorldMark2, _p.WorldMark3) == WorldReader.EmoteOnly)
            {
                _emoteKept = true;
                _p.Say("  탐색 단추가 가려져서 얼굴 단추로 맵 탐색 화면을 알아봤어요");
                _p.Keep?.Invoke("emote", frame);
            }
            return new GatherLook(GatherScreen.World, frame, null, null, invite);
        }
        _covered = 0;
        // 나라가 여럿이면 마지막에 본 나라부터 대 본다 (그 나라일 때가 가장 많다)
        foreach (var kingdom in kingdoms.OrderBy(k => k == _seen ? 0 : 1).ToList())
        {
            if (_p.Locate(frame, kingdom, kingdom == _seen ? _lastFix : null) is not { } fix) continue;
            if (_lit is null || kingdom != _seen) _lit = new LitCells(kingdom.Width, kingdom.Height);
            _seen = kingdom;
            if ((_covered = _lit.Covered(BigMap.Shade(frame, fix), GatherRunner.MaxCovered)) >= GatherRunner.MaxCovered) return new GatherLook(GatherScreen.Other, frame, null, null);
            _lastFix = fix;
            return new GatherLook(GatherScreen.Map, frame, fix, kingdom);
        }
        return new GatherLook(GatherScreen.Other, frame, null, null, Unlocated: true);
    }

    /// <summary>
    /// 이 장면에 초대 띠가 걸려 있는가 — 띠가 보이거나, 보이다가 안 보인 지 아직 한 장뿐이다 (<see cref="GatherRunner.InviteClearShots"/>).
    /// 띠를 처음 본 장면과, 보이다가 처음 안 보인 장면(나가는 중일 수 있는 장면)을 한 장씩 남긴다 — 띠가 어떻게 나가는지 나중에 본다.
    /// </summary>
    private bool Banner(Picture frame)
    {
        if (InviteBanner.Shown(frame, _p.InviteMark))
        {
            _inviteClear = 0;
            if (!_inviteKept)
            {
                _inviteKept = true;
                _p.Keep?.Invoke("invite", frame);
            }
        }
        else if (_inviteClear < GatherRunner.InviteClearShots)
        {
            if (_inviteClear++ == 0 && !_inviteOutKept)
            {
                _inviteOutKept = true;
                _p.Keep?.Invoke("inviteout", frame);
            }
        }
        return _inviteClear < GatherRunner.InviteClearShots;
    }

    public Task<GatherLook> WaitAsync(GatherScreen want, int waitMs, CancellationToken ct) => WaitAsync(look => look.Kind == want, waitMs, ct);

    /// <summary>바라던 화면이 보일 때까지 · 길어도 waitMs. 마지막으로 본 화면을 돌려준다.</summary>
    public async Task<GatherLook> WaitAsync(Func<GatherLook, bool> want, int waitMs, CancellationToken ct)
    {
        var start = _p.Clock.Now;
        while (true)
        {
            _inviteWaited = _shotRetried = false;
            var look = await LookAsync(ct);
            // 초대 띠를 기다린 시간은 이 기다림에서 뺀다 (띠가 걷힌 직후의 한 장만 보고 「다른 화면」 이라 하지 않게). 띠가 끝까지 안 사라졌으면 바로 돌아간다
            if (InviteEnd is not null) return look;
            // 다시 찍느라 쓴 시간도 뺀다 (못 찍은 사이에 기한이 다 가서 한 장만 보고 정하지 않게)
            if (_inviteWaited || _shotRetried) start = _p.Clock.Now;
            if (want(look) || (_p.Clock.Now - start).TotalMilliseconds >= waitMs || _p.StopRequested()) return look;
            await _p.Clock.Delay(Human.ToInt(Human.Uniform(_p.Random, 400, 800)), ct);
        }
    }

    /// <summary>
    /// 큰 지도의 그 점이 화면 가운데로 오게 지도를 끈다 (한 번에 많아야 560 · 760점 — 손가락이 범례 · 확대 막대 · 아래 단추에 안 닿는 만큼).
    /// 손을 떼도 지도가 더 미끄러지므로 (<see cref="GatherRunner.MapGlide"/>) 그만큼 덜 끈다.
    /// </summary>
    public async Task DragMapAsync((int X, int Y) at, CancellationToken ct)
    {
        int dx = Math.Clamp((int)Math.Round((WorldView.MidX - at.X) / GatherRunner.MapGlide), -560, 560), dy = Math.Clamp((int)Math.Round((WorldView.MidY - at.Y) / GatherRunner.MapGlide), -760, 760);
        int x0 = WorldView.MidX - dx / 2, y0 = 820 - dy / 2;
        int ms = Human.ToInt(Human.Uniform(_p.Random, 600, 800));
        _p.Say($"  지도 끌기 ({x0},{y0} → {x0 + dx},{y0 + dy} · {ms}ms)");
        await Emulator.PressAsync(x0, y0, x0 + dx, y0 + dy, ms, ct);
    }

    /// <summary>쉰다. 쉬는 동안 멈춰 달라고 하면 바로 그만두고 false.</summary>
    public async Task<bool> PauseAsync(int ms, CancellationToken ct)
    {
        for (int left = ms; left > 0; left -= 500)
        {
            if (_p.StopRequested()) return false;
            await _p.Clock.Delay(Math.Min(left, 500), ct);
        }
        return !_p.StopRequested();
    }

    /// <summary>누른다. 보기만 하는 판이면 (에뮬레이터가 기록만 남기고) false.</summary>
    public async Task<bool> TapAsync(int x, int y, int half, string what, CancellationToken ct)
    {
        var tap = Human.PickTap(_p.Random, new Box(x - half, y - half, x + half, y + half));
        _p.Say($"  {what} 누르기 ({tap.Shown})");
        await Emulator.PressAsync(tap.X, tap.Y, tap.X2, tap.Y2, tap.DurationMs, ct);
        return _p.Press;
    }

    /// <summary>
    /// 월드 화면(look)에서 미니맵을 눌러 큰 지도를 연다. 한 번에 안 먹을 때가 있어 <see cref="GatherRunner.MaxDoorTaps"/> 번까지 — 다시 누르는 것은 아직 월드 화면일 때만.
    /// 보기만 하는 판이면 null (누르려던 것만 적었다).
    /// </summary>
    public async Task<GatherLook?> OpenMapAsync(GatherLook look, CancellationToken ct)
    {
        for (int n = 0; n < GatherRunner.MaxDoorTaps && look.Kind == GatherScreen.World && !(n > 0 && _p.StopRequested()); n++)
        {
            if (n > 0) _p.Say("  큰 지도가 아직 안 열렸어요 — 미니맵을 다시 눌러요");
            if (!await TapAsync(GatherRunner.Minimap.X, GatherRunner.Minimap.Y, 24, "미니맵(큰 지도 열기)", ct)) return null;
            look = await WaitAsync(GatherScreen.Map, GatherRunner.DoorWaitMs, ct);
        }
        return look;
    }

    /// <summary>큰 지도(look)를 「&lt;」 로 닫는다 (누르는 횟수는 <see cref="OpenMapAsync"/> 와 같다).</summary>
    public async Task<GatherLook> CloseMapAsync(GatherLook look, CancellationToken ct)
    {
        for (int n = 0; n < GatherRunner.MaxDoorTaps && look.Kind == GatherScreen.Map && !(n > 0 && _p.StopRequested()); n++)
        {
            if (n > 0) _p.Say("  큰 지도가 아직 안 닫혔어요 — 「<」 를 다시 눌러요");
            await TapAsync(GatherRunner.Back.X, GatherRunner.Back.Y, 14, "「<」(지도 닫기)", ct);
            look = await WaitAsync(GatherScreen.World, GatherRunner.DoorWaitMs, ct);
        }
        return look;
    }

    /// <summary>
    /// 지도를 누른 뒤 지도가 그대로고 흰 네모만 누른 자리로 옮겨졌나 (<see cref="BigMap.Unmoved"/> · 네모의 가운데가 누른 점에서 반 칸 안).
    /// 큰 지도 읽기만 못 한 장면이어야 한다 — 초대 띠를 기다리다 그만둔 장면 · 띠가 떠 있는 장면 · 지도 위에 창이 떠서 밝던 칸이 가려진 장면은 그대로 멈춘다.
    /// </summary>
    public bool Stayed(Picture before, GatherLook look, BigMapFix fix, (int X, int Y) tapped) =>
        look is { Kind: GatherScreen.Other, Unlocated: true, Frame: { } after } && InviteEnd is null && !_inviteOpen
        && !InviteBanner.Shown(after, _p.InviteMark)
        && BigMap.Unmoved(before, after, fix)
        // 네모의 가운데가 누른 점에서 반 칸 안 (12-22 실제 화면에서 1점 차이) — 지도가 한 칸 밀렸으면 네모도 한 칸 어긋난다
        && BigMap.ViewBox(after) is { } box
        && Math.Abs((box.X0 + box.X1) / 2.0 - tapped.X) <= fix.Tile / 2.0 && Math.Abs((box.Y0 + box.Y1) / 2.0 - tapped.Y) <= fix.Tile / 2.0
        // 마지막으로 지도 위의 창: 누르기 전에 읽은 자리로 밝던 칸이 서른 칸 넘게 어두워졌나 (LookAsync 와 같은 문턱).
        // 맨 끝에 두는 까닭 — 창이 아니면 지금 밝은 칸을 기억에 더하는데, 그것은 지도가 그대로일 때만 맞다
        && _lit is { } lit && lit.Covered(BigMap.Shade(after, fix), GatherRunner.MaxCovered) < GatherRunner.MaxCovered;
}
