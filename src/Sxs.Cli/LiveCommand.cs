using System.Globalization;
using System.Text;
using Sxs.Core.Emulators;
using Sxs.Core.People;
using Sxs.Core.Run;
using Sxs.Core.Screens;
using Sxs.Windows;

namespace Sxs.Cli;

/// <summary>
/// sxs-cli live: 던전 매크로를 **실제 에뮬레이터**로 돌린다.
/// 기본은 보기만 한다 — 화면을 찍고 읽기만 하고, 누르려던 것은 기록에 「(누르지 않음)」 으로만 남긴다 (60초 뒤 스스로 멈춤).
/// 실제로 누르게 하려면 --press yes 를 줘야 한다.
/// PowerShell 판 매크로와 같은 잠금을 잡으므로 둘이 같이 돌지 않는다.
/// </summary>
internal static class LiveCommand
{
    public static int Run(Args a)
    {
        bool press = a.Get("press") switch
        {
            null => false,
            "yes" => true,
            var other => throw new ArgumentException($"--press 에는 yes 만 쓸 수 있어요 (받은 것: {other}). 안 주면 누르지 않고 보기만 해요."),
        };
        string dataDir = a.Need("data");
        var data = GameData.Load(dataDir);
        var options = RunCommand.OptionsFrom(a);
        var emulatorOptions = Probe.EmulatorFrom(a);
        var (atlas, atlasProblem) = RunCommand.AtlasFrom(dataDir);
        // 보기만 할 때는 화면이 안 바뀌니 오래 돌 까닭이 없다 → 60초 (--seconds 로 바꿈 · 0 = 끝없이)
        int seconds = a.Int("seconds", press ? 0 : 60);

        var clock = new SystemClock();
        string? logFile = a.Get("log");
        var log = new ListRunLog
        {
            OnLine = line =>
            {
                Console.WriteLine(line);
                if (logFile is not null) File.AppendAllText(logFile, line + Environment.NewLine, new UTF8Encoding(false));
            },
        };

        // 멈추기: Ctrl+C (한 번 = 하던 것까지만 하고 멈춤 · 두 번 = 바로 끔) · --stop-file 로 준 파일이 생기면 · --seconds 가 지나면
        bool stop = false;
        Console.CancelKeyPress += (_, e) =>
        {
            if (stop) return;
            stop = true;
            e.Cancel = true;
            Console.Error.WriteLine("(멈춰 달라고 했어요 — 하던 것까지만 하고 멈춰요. 바로 끄려면 한 번 더 눌러 주세요)");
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

        // 글자 읽기: 실제로 돌릴 때는 늘 켠다 (못 켜면 PowerShell 판처럼 이름 그림으로만 · 보상 받기는 끈 것으로)
        var ocr = WindowsOcr.Create();
        IClaimConfirmFinder? confirm = options.ClaimReward && ocr.Ready ? new WindowsClaimConfirmFinder(ocr) : null;
        IPeopleBook? people = a.Get("people") is { } peopleDir ? new PeopleBook(new PeopleStore(peopleDir), clock, new WindowsNameTextReader(ocr)) : null;

        Console.Error.WriteLine(press
            ? "(실제로 눌러요. 멈추려면 Ctrl+C)"
            : $"(보기만 해요 — 누르지 않아요{(seconds > 0 ? $" · {seconds}초 뒤 멈춤" : "")}. 실제로 누르게 하려면 --press yes)");
        var outcome = LiveSession.RunAsync(new LiveRequest
        {
            Data = data,
            DungeonId = a.Get("dungeon") ?? "haesingung",
            DifficultyId = a.Get("difficulty") ?? "hard",
            Options = options,
            Emulator = EmulatorFactory.Create(emulatorOptions, new SystemHost()),
            TakeLock = () => EmulatorLock.TryTake(emulatorOptions),
            Clock = clock,
            Random = a.Get("seed") is { } seed ? new SystemRandom(int.Parse(seed, CultureInfo.InvariantCulture)) : new SystemRandom(),
            Log = log,
            StopRequested = StopRequested,
            Atlas = atlas,
            AtlasProblem = atlasProblem,
            ClaimConfirm = confirm,
            ClaimConfirmProblem = ocr.Problem,
            People = people,
            Press = press,
        }).GetAwaiter().GetResult();
        foreach (string line in outcome.Checks) Console.Error.WriteLine($"(점검: {line})");
        Console.Error.WriteLine($"(끝: {outcome.Cycles}바퀴 · 기록 {log.Lines.Count}줄)");
        return outcome.Result switch
        {
            LiveResult.Ran => 0,
            LiveResult.Busy => 3,
            _ => 1,
        };
    }
}
