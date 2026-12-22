using Sxs.Core.Emulators;
using Sxs.Core.Homework;
using Sxs.Core.Maps;
using Sxs.Core.Run;
using Sxs.Core.Vision;

namespace Sxs.Core.Gather;

public enum GatherStart
{
    /// <summary>돌았다 (다 돌았든 · 멈췄든 — <see cref="GatherRun.Result"/> 를 본다).</summary>
    Ran,
    /// <summary>누르지 않고 처음 누를 것까지만 봤다.</summary>
    Looked,
    /// <summary>캘 자리가 없다.</summary>
    Nothing,
    /// <summary>지도 자료 · 월드 화면을 알아보는 그림이 없다.</summary>
    BadData,
    /// <summary>글자 읽기를 못 켰다.</summary>
    NoReader,
    /// <summary>다른 매크로가 에뮬레이터를 쓰고 있다.</summary>
    Busy,
    /// <summary>에뮬레이터를 못 찾았거나 꺼져 있다.</summary>
    NotReady,
    NoCapture,
    /// <summary>찍힌 화면 크기가 900 x 1600 이 아니다.</summary>
    WrongSize,
    /// <summary>맵 탐색 화면도 그 나라의 큰 지도도 아니다 — 아무것도 누르지 않았다.</summary>
    WrongScreen,
    /// <summary>게임은 다른 나라에 있다 — 아무것도 누르지 않았다.</summary>
    WrongKingdom,
}

/// <summary>자동 채집 한 판에 필요한 것들. 창 · 만드는 사람 도구(sxs-cli gather)가 같이 쓴다.</summary>
public sealed record GatherRequest
{
    public required GatherKingdom Kingdom { get; init; }

    /// <summary>들를 자리 (차례는 여기서 정한다 — 캐릭터에서 가까운 자리부터).</summary>
    public required IReadOnlyList<GatherTarget> Spots { get; init; }

    /// <summary>등급마다 오늘 더 캘 수 있는 수.</summary>
    public required IReadOnlyDictionary<GatherKind, int> Room { get; init; }

    /// <summary>월드 화면을 알아보는 조각 (data/gather/world.png). 못 읽었으면 null (까닭은 <see cref="MarkProblem"/>).</summary>
    public Picture? WorldMark { get; init; }

    /// <summary>둘째 조각 (data/gather/world2.png · <see cref="WorldReader.LoadMark2"/>). 없으면 첫째만 본다.</summary>
    public Picture? WorldMark2 { get; init; }

    /// <summary>셋째 조각 (data/gather/world3.png · <see cref="WorldReader.LoadMark3"/>). 없으면 탐색 단추만 본다.</summary>
    public Picture? WorldMark3 { get; init; }

    /// <summary>초대 띠의 수락 단추 그림 (data/gather/invite.png · <see cref="WorldReader.LoadInvite"/>). 없으면 초대 띠를 못 알아본다.</summary>
    public Picture? InviteMark { get; init; }
    public string MarkProblem { get; init; } = "";

    public required IEmulator Emulator { get; init; }

    /// <summary>에뮬레이터 잠금 잡기 (못 잡으면 null) — 던전 매크로 · 숙제 사기와 같은 잠금.</summary>
    public required Func<IDisposable?> TakeLock { get; init; }

    /// <summary>월드 화면의 글자 읽기. 못 켰으면 null (까닭은 <see cref="ReaderProblem"/>).</summary>
    public IShopTextReader? Reader { get; init; }
    public string ReaderProblem { get; init; } = "";

    public required IClock Clock { get; init; }
    public required IRandom Random { get; init; }
    public required Action<string> Say { get; init; }
    public Func<bool> StopRequested { get; init; } = () => false;

    /// <summary>실제로 누를지. **기본은 안 누른다**: 지금 화면을 읽고 처음 누를 것만 적는다.</summary>
    public bool Press { get; init; }

    /// <summary>헷갈린 장면을 남기는 곳. 없으면 안 남긴다.</summary>
    public GatherShots? Shots { get; init; }

    /// <summary>재료의 그림 (<see cref="NodeSprite.Load"/>). 못 읽었으면 빈 것 (까닭은 <see cref="SpriteProblem"/>).</summary>
    public IReadOnlyDictionary<string, NodeSprite> Sprites { get; init; } = NodeSprite.None;
    public string SpriteProblem { get; init; } = "";

    /// <summary>큰 지도 아래 나라 단추의 글자 (<see cref="NationRow.Load"/> · 여러 나라를 이어서 돌 때만 쓴다).</summary>
    public IReadOnlyDictionary<int, Picture> NationLabels { get; init; } = new Dictionary<int, Picture>();

    /// <summary>「차원문」 창의 제목 · 「전송」 글자 (<see cref="GateWindow.Load"/>). 없으면 나라를 스스로 못 옮기고 손으로 옮기기를 기다린다.</summary>
    public GateMark? GateMark { get; init; }

    /// <summary>여러 나라를 이어서 돌 때 걸음이 바뀔 때마다 불린다 (<see cref="GatherTrip"/> — 창의 카드에 보인다).</summary>
    public Action<GatherTripStep>? OnStep { get; init; }
}

/// <summary>어떻게 끝났나 · 돌았으면 그 결과 · 못 돌았으면 까닭.</summary>
public sealed record GatherRun(GatherStart Start, GatherResult? Result, string Why = "");

/// <summary>
/// 자동 채집 한 판: 자리 · 자료 확인 → 글자 읽기 → 잠금 (다른 매크로가 돌면 시작 안 함) → 에뮬레이터 점검 (켜짐 · 한 장 찍어 900 x 1600)
/// → 지금 화면 확인 (맵 탐색 화면이나 그 나라의 큰 지도 · 다른 나라면 시작 안 함) → 돌기. 잠금은 끝날 때까지 쥐고 있는다.
/// 누르기 전의 확인에서 걸리면 **아무것도 누르지 않는다.**
/// </summary>
public static class GatherSession
{
    /// <summary>이미 쥔 잠금 안에서 또 잡을 때 (아무것도 안 한다).</summary>
    internal sealed class Nothing : IDisposable
    {
        public void Dispose()
        {
        }
    }

    /// <summary>에뮬레이터를 건드리기 전에 알 수 있는 것: 자리 · 지도 자료 · 화면을 알아보는 그림 · 글자 읽기. 다 있으면 null.</summary>
    internal static GatherRun? Missing(GatherRequest r)
    {
        static GatherRun No(GatherStart start, string why) => new(start, null, why);
        if (r.Spots.Count == 0) return No(GatherStart.Nothing, "캘 자리가 없어요 (지도에서 식재료를 켜 주세요)");
        if (r.Kingdom.Origin is null) return No(GatherStart.BadData, $"지도 자료에 {GatherNames.Kingdom(r.Kingdom).Full}의 좌표 기준이 없어서 시작하지 않아요");
        if (r.WorldMark is null)
            return No(GatherStart.BadData, "맵 탐색 화면을 알아보는 그림을 읽지 못해서 시작하지 않아요" + (r.MarkProblem.Length > 0 ? " — " + r.MarkProblem : ""));
        // 빛만으로 못 믿는 재료는 그림이 있어야 한다 — 없으면 흰 빛을 보고 누르게 되므로 시작하지 않는다
        var blind = r.Spots.Where(s => !NodeFinder.Trusted(s.Kind) && NodeSprite.Of(r.Sprites, s.Item) is null).Select(s => GatherNames.Item(s.Item)).Distinct(StringComparer.Ordinal).ToList();
        if (blind.Count > 0)
            return No(GatherStart.BadData, $"{string.Join(" · ", blind)}을(를) 알아보는 그림이 없어서 시작하지 않아요" + (r.SpriteProblem.Length > 0 ? " — " + r.SpriteProblem : ""));
        if (r.Reader is null)
            return No(GatherStart.NoReader, "글자 읽기를 못 켜서 좌표와 캔 것을 못 읽어요 — 시작하지 않아요" + (r.ReaderProblem.Length > 0 ? " (" + r.ReaderProblem + ")" : ""));
        return null;
    }

    /// <summary>에뮬레이터 점검 (읽기만 한다 · 잠금은 부른 쪽이 이미 쥐고 있다): 켜져 있고 한 장이 900 x 1600 으로 찍히나. 되면 그 한 장, 안 되면 까닭.</summary>
    internal static async Task<(Picture? First, GatherRun? Problem)> ProbeAsync(GatherRequest r, CancellationToken ct)
    {
        var report = await EmulatorProbe.RunAsync(r.Emulator, () => new Nothing(), null, ct).ConfigureAwait(false);
        if (report.Result != ProbeResult.Ok)
            return (null, new GatherRun(report.Result == ProbeResult.NoCapture ? GatherStart.NoCapture : GatherStart.NotReady, null,
                report.Lines.Count > 0 ? report.Lines[^1] + " — 시작하지 않아요" : "에뮬레이터를 쓸 수 없어서 시작하지 않아요"));
        var first = report.Shot!.Picture!;
        if (first.Width != EmulatorProbe.ExpectedWidth || first.Height != EmulatorProbe.ExpectedHeight)
            return (null, new GatherRun(GatherStart.WrongSize, null, $"찍힌 화면이 {first.Width} x {first.Height} 예요. {EmulatorProbe.ExpectedWidth} x {EmulatorProbe.ExpectedHeight} 이어야 화면을 알아봐요 — "
                + $"{r.Emulator.Name} 화면 설정을 맞춘 뒤 다시 해 주세요"));
        return (first, null);
    }

    /// <summary>눈과 손에 넘길 것들.</summary>
    internal static GatherParts Parts(GatherRequest r) => new()
    {
        Emulator = r.Press ? r.Emulator : new DryEmulator(r.Emulator, r.Say),
        Clock = r.Clock,
        Random = r.Random,
        Say = r.Say,
        StopRequested = r.StopRequested,
        Reader = r.Reader!,
        Kingdom = r.Kingdom,
        WorldMark = r.WorldMark!,
        WorldMark2 = r.WorldMark2,
        WorldMark3 = r.WorldMark3,
        InviteMark = r.InviteMark,
        Press = r.Press,
        Keep = r.Shots is { } shots ? shots.Keep : null,
        Sprites = r.Sprites,
    };

    public static async Task<GatherRun> RunAsync(GatherRequest r, CancellationToken ct = default)
    {
        var say = r.Say;
        GatherRun Stop(GatherRun run)
        {
            say(run.Why);
            return run;
        }
        GatherRun No(GatherStart start, string why) => Stop(new GatherRun(start, null, why));

        string name = GatherNames.Kingdom(r.Kingdom).Full;
        if (Missing(r) is { } missing) return Stop(missing);
        var (mark, reader) = (r.WorldMark!, r.Reader!);

        using var held = r.TakeLock();
        if (held is null) return No(GatherStart.Busy, "다른 매크로가 이미 돌고 있어서 시작하지 않아요");
        var (shot, problem) = await ProbeAsync(r, ct).ConfigureAwait(false);
        if (shot is not { } first) return Stop(problem!);

        // 지금 화면: 맵 탐색 화면이면 어느 나라인지 · 캐릭터가 어디 있는지 읽는다
        (int X, int Y)? start = null;
        if (WorldReader.IsWorld(first, mark, r.WorldMark2, r.WorldMark3))
        {
            var label = reader.Read(first, WorldReader.PositionField);
            if (GatherNames.OtherKingdom(label, r.Kingdom) is { } other)
                return No(GatherStart.WrongKingdom, $"게임은 지금 {other}에 있는 것 같아요. 지도에서 고른 나라는 {name}예요 — 나라를 맞춘 뒤 다시 해 주세요 (아무것도 누르지 않았어요)");
            start = WorldReader.Position(label);
            say($"맵 탐색 화면이에요 · 캐릭터 자리 {(start is { } at ? $"({at.X}, {at.Y})" : "(못 읽음)")}");
        }
        else if (BigMap.Locate(first, r.Kingdom) is null)
        {
            // 무슨 화면이었는지 남긴다 — 12-21: 맵 탐색 화면인데 시작을 못 한 까닭(탐색 단추가 하나뿐)을 그 화면 없이는 알 수 없었다
            r.Shots?.Keep("start", first);
            var no = No(GatherStart.WrongScreen, $"게임에서 {name}의 「맵 탐색」 화면을 띄운 뒤 다시 해 주세요 — 지금은 다른 화면이라 아무것도 누르지 않았어요");
            if (r.Shots is { Saved: > 0 } seen) say($"그 화면 1장을 남겼어요 — {seen.Dir} (이 PC 에만 · 문제를 찾을 때 봐요)");
            return no;
        }
        else say($"{name}의 큰 지도예요");

        if (r.InviteMark is null) say("초대 창의 그림을 못 읽어서, 초대 창이 떠도 못 알아봐요 — 꼭 지켜보면서 써 주세요");
        var order = GatherRunner.Order(r.Spots, start);
        say($"{name} · {GatherAutoViews.Count(order)}을 돌아요");
        if (!r.Press) say("보기만 해요 — 누르려던 것은 「(누르지 않음)」 으로 남겨요");
        var runner = new GatherRunner(Parts(r));
        var result = await runner.RunAsync(order, r.Room, ct).ConfigureAwait(false);
        say(GatherAutoViews.EndLine(result));
        if (r.Shots is { Saved: > 0 } kept) say($"헷갈린 장면 {kept.Saved}장을 남겼어요 — {kept.Dir} (이 PC 에만 · 문제를 찾을 때 봐요)");
        return new GatherRun(result.End == GatherEnd.LookOnly ? GatherStart.Looked : GatherStart.Ran, result, result.Why);
    }
}
