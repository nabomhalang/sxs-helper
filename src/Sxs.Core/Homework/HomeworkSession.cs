using Sxs.Core.Emulators;
using Sxs.Core.Run;
using Sxs.Core.Screens;

namespace Sxs.Core.Homework;

public enum HomeworkResult
{
    /// <summary>사기를 돌렸다 (다 샀든 · 멈췄든 — <see cref="HomeworkRun.Outcome"/> 를 본다).</summary>
    Ran,
    /// <summary>누르지 않고 지금 화면 · 갈 길만 봤다.</summary>
    Looked,
    /// <summary>살 숙제가 없다 (켠 숙제가 없거나 횟수가 0).</summary>
    Nothing,
    /// <summary>화면 지도 · 구매 창 칸 · 숙제 표가 없거나 서로 안 맞는다.</summary>
    BadData,
    /// <summary>Windows 글자 읽기를 못 켜서 구매 창 숫자를 못 읽는다.</summary>
    NoReader,
    /// <summary>다른 매크로가 에뮬레이터를 쓰고 있다.</summary>
    Busy,
    /// <summary>에뮬레이터를 못 찾았거나 꺼져 있다.</summary>
    NotReady,
    /// <summary>화면을 못 찍었다.</summary>
    NoCapture,
    /// <summary>찍힌 화면 크기가 900 x 1600 이 아니다.</summary>
    WrongSize,
}

/// <summary>일일 숙제를 실제 에뮬레이터로 대신 살 때 필요한 것들. 창 · 만드는 사람 도구(sxs-cli homework)가 같이 쓴다.</summary>
public sealed record HomeworkRequest
{
    public required HomeworkTable Table { get; init; }
    public Atlas? Atlas { get; init; }
    public string AtlasProblem { get; init; } = "";
    public ShopLayouts? Shop { get; init; }
    public string ShopProblem { get; init; } = "";

    /// <summary>살 것 (숙제 id · 그날 몇 번째까지). 앞에서부터 하나씩.</summary>
    public required IReadOnlyList<BuyRequest> Items { get; init; }

    public required IEmulator Emulator { get; init; }

    /// <summary>에뮬레이터 잠금 잡기 (못 잡으면 null) — 던전 매크로 · PowerShell 판과 같은 잠금.</summary>
    public required Func<IDisposable?> TakeLock { get; init; }

    /// <summary>구매 창 숫자 읽기. 못 켰으면 null (까닭은 <see cref="ReaderProblem"/>).</summary>
    public IShopTextReader? Reader { get; init; }
    public string ReaderProblem { get; init; } = "";

    /// <summary>산 것 장부. **실제로 살 때만** 부른다 (보기만 할 때는 파일을 안 만든다).</summary>
    public required Func<IHomeworkLedger> Ledger { get; init; }

    public required IClock Clock { get; init; }
    public required IRandom Random { get; init; }
    public required Action<string> Say { get; init; }
    public Func<bool> StopRequested { get; init; } = () => false;

    /// <summary>실제로 누를지. **기본은 안 누른다**: 점검 뒤 지금 화면과 첫 숙제까지 갈 길만 적는다.</summary>
    public bool Press { get; init; }

    public BuyMode Mode { get; init; } = BuyMode.Open;

    /// <summary>실제 게임에서 끝까지 못 본 흐름(verified = false)도 돌릴지. 창은 늘 false.</summary>
    public bool AllowUnverified { get; init; }

    /// <summary>찾아가다 다른 화면이 몇 번 나오면 멈출지 (창은 1 — 처음 실제 시험과 같게).</summary>
    public int MaxWrong { get; init; } = 1;
}

/// <summary>어떻게 끝났나 · 사기를 돌렸으면 그 결과 · 점검에서 본 줄.</summary>
public sealed record HomeworkRun(HomeworkResult Result, BuyOutcome? Outcome, IReadOnlyList<string> Checks);

/// <summary>
/// 일일 숙제 대신 사기 한 번: 살 것 · 자료 확인 → 글자 읽기 → 잠금 (다른 매크로가 돌면 시작 안 함) → 에뮬레이터 점검 (켜짐 · 한 장 찍어 900 x 1600) → 사기.
/// 던전의 <see cref="LiveSession"/> 자리. 잠금은 끝날 때까지 쥐고 있는다.
/// </summary>
public static class HomeworkSession
{
    private sealed class Nothing : IDisposable
    {
        public void Dispose()
        {
        }
    }

    public static async Task<HomeworkRun> RunAsync(HomeworkRequest r, CancellationToken ct = default)
    {
        var say = r.Say;
        if (r.Items.Count == 0)
        {
            say("살 숙제가 없어요 (「자동으로 사기」 를 켠 숙제가 없거나 횟수가 0이에요)");
            return new HomeworkRun(HomeworkResult.Nothing, null, []);
        }
        if (r.Atlas is not { } atlas)
        {
            say("화면 지도를 읽지 못해서 시작하지 않아요" + (r.AtlasProblem.Length > 0 ? " — " + r.AtlasProblem : ""));
            return new HomeworkRun(HomeworkResult.BadData, null, []);
        }
        if (r.Shop is not { } shop)
        {
            say("구매 창 칸 자료를 읽지 못해서 시작하지 않아요" + (r.ShopProblem.Length > 0 ? " — " + r.ShopProblem : ""));
            return new HomeworkRun(HomeworkResult.BadData, null, []);
        }
        if (HomeworkBuyer.Check(r.Table, atlas, shop) is { Count: > 0 } problems)
        {
            say("자료가 서로 안 맞아서 시작하지 않아요 — " + string.Join(" · ", problems));
            return new HomeworkRun(HomeworkResult.BadData, null, []);
        }
        if (r.Reader is not { } reader)
        {
            say("Windows 글자 읽기를 못 켜서 구매 창 숫자를 못 읽어요 — 시작하지 않아요" + (r.ReaderProblem.Length > 0 ? " (" + r.ReaderProblem + ")" : ""));
            return new HomeworkRun(HomeworkResult.NoReader, null, []);
        }

        using var held = r.TakeLock();
        if (held is null)
        {
            say("다른 매크로가 이미 돌고 있어서 시작하지 않아요");
            return new HomeworkRun(HomeworkResult.Busy, null, []);
        }
        // 점검은 읽기만 한다. 잠금은 위에서 이미 잡았다
        var report = await EmulatorProbe.RunAsync(r.Emulator, () => new Nothing(), null, ct).ConfigureAwait(false);
        if (report.Result != ProbeResult.Ok)
        {
            say(report.Lines.Count > 0 ? report.Lines[^1] + " — 시작하지 않아요" : "에뮬레이터를 쓸 수 없어서 시작하지 않아요");
            return new HomeworkRun(report.Result == ProbeResult.NoCapture ? HomeworkResult.NoCapture : HomeworkResult.NotReady, null, report.Lines);
        }
        var first = report.Shot!.Picture!;
        if (first.Width != EmulatorProbe.ExpectedWidth || first.Height != EmulatorProbe.ExpectedHeight)
        {
            say($"찍힌 화면이 {first.Width} x {first.Height} 예요. {EmulatorProbe.ExpectedWidth} x {EmulatorProbe.ExpectedHeight} 이어야 화면을 알아봐요 — "
                + $"{r.Emulator.Name} 화면 설정을 맞춘 뒤 다시 해 주세요");
            return new HomeworkRun(HomeworkResult.WrongSize, null, report.Lines);
        }

        var navigator = new Navigator(new NavigatorParts
        {
            Emulator = r.Emulator,
            Atlas = atlas,
            Clock = r.Clock,
            Random = r.Random,
            Say = say,
            StopRequested = r.StopRequested,
            MaxWrong = r.MaxWrong,
        });
        if (!r.Press)
        {
            await LookAsync(navigator, atlas, r, ct).ConfigureAwait(false);
            return new HomeworkRun(HomeworkResult.Looked, null, report.Lines);
        }

        var buyer = new HomeworkBuyer(new BuyerParts
        {
            Navigator = navigator,
            Table = r.Table,
            Shop = shop,
            Reader = reader,
            Ledger = r.Ledger(),
            Clock = r.Clock,
            Random = r.Random,
            Say = say,
            StopRequested = r.StopRequested,
            Mode = r.Mode,
            AllowUnverified = r.AllowUnverified,
        });
        var outcome = await buyer.RunAsync(r.Items, ct).ConfigureAwait(false);
        return new HomeworkRun(HomeworkResult.Ran, outcome, report.Lines);
    }

    /// <summary>보기만: 지금 화면과 첫 숙제의 화면까지 갈 길. 아무것도 누르지 않는다.</summary>
    private static async Task LookAsync(Navigator navigator, Atlas atlas, HomeworkRequest r, CancellationToken ct)
    {
        r.Say("보기만 해요 — 아무것도 누르지 않아요");
        var look = await navigator.LookAsync(ct).ConfigureAwait(false);
        if (look.Screen is not { } here)
        {
            r.Say(look.ShotFailed ? "화면을 못 찍었어요" : "지금 화면: 지도에 없는 화면");
            return;
        }
        r.Say($"지금 화면: {here.Name}");
        var item = r.Items.Select(i => r.Table.Item(i.Item)).FirstOrDefault(i => i?.Buy is not null);
        if (item?.Buy is not { } buy) return;
        if (atlas.Route(here.Id, buy.Screen) is not { } route)
        {
            r.Say($"  {item.Name} 화면까지 가는 길이 지도에 없어요");
            return;
        }
        if (route.Count == 0) r.Say($"  이미 {item.Name} 화면이에요");
        foreach (var step in route)
            r.Say($"  → {atlas.Get(step.To)!.Name} ({(step.Tap is { } t ? $"{t.X},{t.Y} 누르기" : $"키 {step.Key}")}) — 누르지 않음");
    }
}
