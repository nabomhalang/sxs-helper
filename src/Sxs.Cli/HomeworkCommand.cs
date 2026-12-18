using System.Globalization;
using System.Text;
using Sxs.Core.Emulators;
using Sxs.Core.Homework;
using Sxs.Core.Run;
using Sxs.Core.Screens;
using Sxs.Windows;

namespace Sxs.Cli;

/// <summary>
/// 실제 에뮬레이터로 화면 지도 찾아가기 (sxs-cli goto) · 일일 숙제 대신 사기 (sxs-cli homework).
/// **기본은 안 누른다**: 지금 화면과 갈 길만 적는다. --press yes 를 줘야 누른다 (자기야가 볼 때만).
/// 던전 매크로 · PowerShell 판과 같은 에뮬레이터 잠금을 잡으므로 같이 돌지 않는다.
/// </summary>
internal static class HomeworkCommand
{
    internal sealed class Session : IDisposable
    {
        public required IEmulator Emulator { get; init; }
        public required IDisposable Lock { get; init; }
        public required SystemClock Clock { get; init; }
        public required IRandom Random { get; init; }
        public required Action<string> Say { get; init; }
        public required Func<bool> StopRequested { get; init; }

        public void Dispose() => Lock.Dispose();
    }

    internal static bool Press(Args a) => a.Get("press") switch
    {
        null => false,
        "yes" => true,
        var other => throw new ArgumentException($"--press 에는 yes 만 쓸 수 있어요 (받은 것: {other}). 안 주면 누르지 않고 보기만 해요."),
    };

    /// <summary>시각을 붙여 화면에 · (주면) --log 파일에.</summary>
    private static Action<string> Sayer(Args a, SystemClock clock)
    {
        string? logFile = a.Get("log");
        return line =>
        {
            string stamped = $"{clock.Now:HH:mm:ss}  {line}";
            Console.WriteLine(stamped);
            if (logFile is not null) File.AppendAllText(logFile, stamped + Environment.NewLine, new UTF8Encoding(false));
        };
    }

    private static IRandom RandomFrom(Args a) =>
        a.Get("seed") is { } seed ? new SystemRandom(int.Parse(seed, CultureInfo.InvariantCulture)) : new SystemRandom();

    /// <summary>멈추기: Ctrl+C · --stop-file · --seconds (누를 때 기본 600초 · 보기만 60초).</summary>
    private static Func<bool> Stopper(Args a, bool press, SystemClock clock)
    {
        int seconds = a.Int("seconds", press ? 600 : 60);
        bool stop = false;
        Console.CancelKeyPress += (_, e) =>
        {
            if (stop) return;
            stop = true;
            e.Cancel = true;
            Console.Error.WriteLine("(멈춰 달라고 했어요 — 하던 걸음까지만 하고 멈춰요. 바로 끄려면 한 번 더 눌러 주세요)");
        };
        string? stopFile = a.Get("stop-file");
        if (stopFile is not null && File.Exists(stopFile)) File.Delete(stopFile);
        var until = seconds > 0 ? clock.Now.AddSeconds(seconds) : (DateTime?)null;
        bool StopRequested()
        {
            if (stopFile is not null && File.Exists(stopFile))
            {
                File.Delete(stopFile);
                stop = true;
            }
            if (until is { } at && clock.Now >= at) stop = true;
            return stop;
        }
        return StopRequested;
    }

    /// <summary>잠금 · 점검(찾기 · 켜짐 · 한 장 찍어 900 x 1600 인지) · 멈추기(Ctrl+C · --stop-file · --seconds). 못 하면 null (까닭은 이미 적음).</summary>
    internal static Session? Open(Args a, bool press)
    {
        var options = Probe.EmulatorFrom(a);
        var clock = new SystemClock();
        var say = Sayer(a, clock);
        var stopRequested = Stopper(a, press, clock);
        var held = EmulatorLock.TryTake(options);
        if (held is null)
        {
            say("다른 매크로가 에뮬레이터를 쓰고 있어서 시작하지 않아요");
            return null;
        }
        var emulator = EmulatorFactory.Create(options, new SystemHost());
        var report = EmulatorProbe.RunAsync(emulator, () => new Nothing(), null).GetAwaiter().GetResult();
        if (report.Result != ProbeResult.Ok || report.Shot?.Picture is not { Width: EmulatorProbe.ExpectedWidth, Height: EmulatorProbe.ExpectedHeight })
        {
            foreach (var line in report.Lines) Console.Error.WriteLine($"(점검: {line})");
            say("에뮬레이터를 쓸 수 없거나 화면 크기가 900 x 1600 이 아니라서 시작하지 않아요");
            held.Dispose();
            return null;
        }
        return new Session
        {
            Emulator = emulator,
            Lock = held,
            Clock = clock,
            Random = RandomFrom(a),
            Say = say,
            StopRequested = stopRequested,
        };
    }

    private sealed class Nothing : IDisposable
    {
        public void Dispose()
        {
        }
    }

    private static Navigator NavigatorFor(Session s, Atlas atlas, Args a) => new(new NavigatorParts
    {
        Emulator = s.Emulator,
        Atlas = atlas,
        Clock = s.Clock,
        Random = s.Random,
        Say = s.Say,
        StopRequested = s.StopRequested,
        MaxWrong = a.Int("max-wrong", 3),
    });

    /// <summary>보기만: 지금 화면과 (주면) 갈 길을 적는다. 누르지 않는다.</summary>
    private static void LookOnly(Session s, Atlas atlas, string? to)
    {
        var look = NavigatorFor(s, atlas, Args.Parse([])).LookAsync().GetAwaiter().GetResult();
        if (look.Screen is not { } here)
        {
            s.Say(look.ShotFailed ? "화면을 못 찍었어요" : "지금 화면: 지도에 없는 화면");
            return;
        }
        s.Say($"지금 화면: {here.Name} ({here.Id})");
        if (to is null) return;
        if (atlas.Route(here.Id, to) is not { } route)
        {
            s.Say($"  {to} 까지 가는 길이 지도에 없어요");
            return;
        }
        foreach (var step in route) s.Say($"  → {atlas.Get(step.To)!.Name}  ({(step.Tap is { } t ? $"{t.X},{t.Y} 누르기" : $"키 {step.Key}")}) — 누르지 않음");
        s.Say("(보기만 했어요. 실제로 가려면 --press yes)");
    }

    /// <summary>sxs-cli goto --data &lt;data&gt; --to a[,b,…] [--press yes] [--max-wrong 1] [--seconds 600] [--stop-file f]</summary>
    public static int GoTo(Args a)
    {
        bool press = Press(a);
        var atlas = Atlas.Load(Path.Combine(a.Need("data"), "atlas"));
        var targets = a.Need("to").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var t in targets)
            if (atlas.Get(t) is null) throw new ArgumentException($"「{t}」 라는 화면이 지도에 없어요.");
        using var s = Open(a, press);
        if (s is null) return 3;
        if (!press)
        {
            LookOnly(s, atlas, targets[0]);
            return 0;
        }
        var nav = NavigatorFor(s, atlas, a);
        int ok = 0;
        foreach (var t in targets)
        {
            s.Say($"→ {atlas.Get(t)!.Name}");
            var r = nav.GoAsync(t).GetAwaiter().GetResult();
            if (!r.Ok)
            {
                s.Say($"  못 감: {r.Why}");
                break;
            }
            ok++;
            s.Say($"  도착 ({r.Steps}걸음)");
        }
        s.Say($"{targets.Length}곳 중 {ok}곳 도착");
        return ok == targets.Length ? 0 : 1;
    }

    /// <summary>
    /// sxs-cli homework --data &lt;data&gt; --items realm_iron:4,guild_donate:3 [--mode open|buy] [--press yes] [--unverified yes] [--ledger 파일] …
    ///   open = 찾아가서 창을 열고 숫자를 읽고 닫기만 · buy = 실제로 산다 (--press yes · --ledger 가 꼭 있어야 함).
    /// </summary>
    public static int Run(Args a)
    {
        bool press = Press(a);
        string dataDir = a.Need("data");
        var table = HomeworkTable.Load(dataDir);
        var shop = ShopLayouts.Load(dataDir);
        var atlas = Atlas.Load(Path.Combine(dataDir, "atlas"));
        var mode = a.Get("mode") switch
        {
            null or "open" => BuyMode.Open,
            "buy" => BuyMode.Buy,
            var other => throw new ArgumentException($"--mode 는 open · buy 중 하나예요 (받은 것: {other})."),
        };
        var requests = new List<BuyRequest>();
        foreach (var part in a.Need("items").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var kv = part.Split(':');
            if (kv.Length != 2 || !int.TryParse(kv[1], NumberStyles.None, CultureInfo.InvariantCulture, out int want))
                throw new ArgumentException($"--items 는 「숙제id:횟수」 를 쉼표로 이어요 (받은 것: {part}).");
            if (table.Item(kv[0]) is null) throw new ArgumentException($"숙제 표에 「{kv[0]}」 가 없어요.");
            requests.Add(new BuyRequest(kv[0], want));
        }
        string? ledgerPath = a.Get("ledger");
        if (mode == BuyMode.Buy && (!press || ledgerPath is null))
            throw new ArgumentException("--mode buy 는 --press yes 와 --ledger <파일> 이 같이 있어야 해요 (실제로 사요).");
        bool unverified = a.Get("unverified") == "yes";
        if (BuyerCheck(table, atlas, shop) is { } problem) throw new ArgumentException(problem);

        var ocr = WindowsOcr.Create();
        if (!ocr.Ready)
        {
            Console.Error.WriteLine($"Windows 글자 읽기를 못 써서 숫자를 못 읽어요: {ocr.Problem}");
            return 2;
        }

        // 창과 같은 길 (HomeworkSession): 잠금 → 점검 → 보기만 · 사기
        var options = Probe.EmulatorFrom(a);
        var clock = new SystemClock();
        var say = Sayer(a, clock);
        if (press) say(mode == BuyMode.Buy ? "실제로 사요 (멈추려면 Ctrl+C 또는 --stop-file)" : "열어 보기만 해요 — 사는 단추 · 수량 「+」 · 확인은 안 눌러요");
        var run = HomeworkSession.RunAsync(new HomeworkRequest
        {
            Table = table,
            Atlas = atlas,
            Shop = shop,
            Items = requests,
            Emulator = EmulatorFactory.Create(options, new SystemHost()),
            TakeLock = () => EmulatorLock.TryTake(options),
            Reader = new WindowsShopTextReader(ocr),
            Ledger = () => ledgerPath is null ? new MemoryLedger() : new FileLedger(ledgerPath),
            Clock = clock,
            Random = RandomFrom(a),
            Say = say,
            StopRequested = Stopper(a, press, clock),
            Press = press,
            Mode = mode,
            AllowUnverified = unverified,
            MaxWrong = a.Int("max-wrong", 3),
        }).GetAwaiter().GetResult();
        if (run.Result is not (HomeworkResult.Ran or HomeworkResult.Looked))
            foreach (var line in run.Checks) Console.Error.WriteLine($"(점검: {line})");
        switch (run.Result)
        {
            case HomeworkResult.Ran:
                var outcome = run.Outcome!;
                foreach (var item in outcome.Items) say($"[{item.Item}] {item.State} · {item.Bought}번 · {item.Luna} 루나 · {item.Note}");
                say(outcome.Stop.Length > 0 ? $"멈춤: {outcome.Stop}" : $"끝 · 이번에 쓴 루나 {outcome.Luna}");
                return outcome.Stop.Length > 0 ? 1 : 0;
            case HomeworkResult.Looked:
                say("(보기만 했어요. 실제로 하려면 --press yes)");
                return 0;
            case HomeworkResult.Nothing:
                return 0;
            case HomeworkResult.BadData or HomeworkResult.NoReader:
                return 2;
            default:
                return 3;
        }
    }

    private static string? BuyerCheck(HomeworkTable table, Atlas atlas, ShopLayouts shop) =>
        HomeworkBuyer.Check(table, atlas, shop) is { Count: > 0 } problems ? "자료가 서로 안 맞아요: " + string.Join(" · ", problems) : null;
}
