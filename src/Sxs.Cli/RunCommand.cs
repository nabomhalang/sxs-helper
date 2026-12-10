using System.Globalization;
using System.Text;
using Sxs.Core.Emulators;
using Sxs.Core.People;
using Sxs.Core.Run;
using Sxs.Core.Screens;
using Sxs.Core.Vision;
using Sxs.Windows;

namespace Sxs.Cli;

/// <summary>
/// sxs-cli run --replay: 던전 매크로를 저장 화면으로 돌려 본다 (에뮬레이터를 안 쓰고, 누르기는 기록에만 남는다).
/// 시계는 가짜라서(기다리면 시각만 간다) 바로 끝나고, 씨앗을 주면 늘 같은 기록이 나온다 — PowerShell 판의 재생 기록과 줄 단위로 맞춰 볼 수 있다.
/// 실제 에뮬레이터로 돌리는 것은 아직 여기에 없다.
/// </summary>
internal static class RunCommand
{
    private static readonly string[] Known = ["claim", "no-blacklist", "no-thumbs", "no-breaks", "skip-partner", "stop-at-target"];

    /// <summary>재생 전용: 보상 수령 확인 창을 읽지 않는다 (늘 「아니다」). 정답지(--confirm)가 없을 때.</summary>
    private sealed class NeverConfirm : IClaimConfirmFinder
    {
        public ClaimConfirm? Find(Picture frame) => null;
    }

    /// <summary>「--opt a,b --max-cycles n --max-hours h --idle-min m」 → 매크로 옵션.</summary>
    public static RunOptions OptionsFrom(Args a)
    {
        var opts = (a.Get("opt") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
        if (opts.FirstOrDefault(o => !Known.Contains(o)) is { } unknown)
            throw new ArgumentException($"--opt 에 모르는 것이 있어요: {unknown} (쓸 수 있는 것: {string.Join(" · ", Known)})");
        return new RunOptions
        {
            MaxCycles = a.Int("max-cycles", 0),
            MaxHours = double.Parse(a.Get("max-hours") ?? "0", CultureInfo.InvariantCulture),
            IdleLimitMin = a.Int("idle-min", 10),
            ClaimReward = opts.Contains("claim"),
            NoBlacklist = opts.Contains("no-blacklist"),
            NoThumbs = opts.Contains("no-thumbs"),
            NoBreaks = opts.Contains("no-breaks"),
            SkipPartner = opts.Contains("skip-partner"),
            StopAtTarget = opts.Contains("stop-at-target"),
        };
    }

    /// <summary>화면 지도 읽기. 못 읽어도 매크로는 돈다 (까닭만 돌려준다).</summary>
    public static (Atlas? Atlas, string Problem) AtlasFrom(string dataDir)
    {
        try
        {
            return (Atlas.Load(Path.Combine(dataDir, "atlas")), "");
        }
        catch (Exception e) when (e is GameDataException or IOException)
        {
            return (null, e.Message);
        }
    }

    public static int Run(Args a)
    {
        string replayDir = a.Get("replay") ?? throw new ArgumentException("--replay <저장 화면 폴더> 가 필요해요 (실제 에뮬레이터로 돌리는 것은 아직 없어요).");
        string dataDir = a.Need("data");
        var data = GameData.Load(dataDir);
        var options = OptionsFrom(a);

        var clock = new VirtualClock(DateTime.Parse(a.Get("start") ?? "2026-01-01 09:00:00", CultureInfo.InvariantCulture));
        int captureMs = a.Int("capture-ms", 0);
        IRandom random = a.Get("seed") is { } seed ? new SystemRandom(int.Parse(seed, CultureInfo.InvariantCulture)) : new SystemRandom();
        var log = new ListRunLog { OnLine = Console.WriteLine };
        var replay = new ReplayEmulator(ReplayEmulator.FilesIn(replayDir), message => log.Line(clock.Now, message),
            () => clock.Advance(captureMs), a.Get("emulator-name") ?? "LD플레이어");

        var (atlas, atlasProblem) = AtlasFrom(dataDir);

        using var held = EmulatorLock.TryTakeReplay();
        if (held is null)
        {
            Console.WriteLine("다른 재생이 돌고 있어서 시작하지 않아요");
            return 3;
        }
        // --ocr windows: 이름 글자 · 보상 수령 확인 창을 Windows 글자 읽기로 실제로 읽는다 (윈도우에서만 켜진다)
        WindowsOcr? ocr = null;
        if (a.Get("ocr") is { } how)
        {
            if (how != "windows") throw new ArgumentException($"--ocr 에는 windows 만 쓸 수 있어요: {how}");
            ocr = WindowsOcr.Create();
            Console.Error.WriteLine(ocr.Ready ? "(재생: 글자는 Windows 글자 읽기로 읽어요)" : $"(재생: {ocr.Problem})");
        }
        IClaimConfirmFinder? confirm = null;
        string confirmProblem = "";
        if (options.ClaimReward)
        {
            if (a.Get("confirm") is { } golden)
            {
                confirm = new RecordedConfirm(replay, RecordedConfirm.Parse(File.ReadLines(golden)));
                Console.Error.WriteLine("(재생: 보상 수령 확인 창은 정답지에 적힌 대로 봐요)");
            }
            else if (ocr is not null)
            {
                // 글자 읽기를 못 쓰면 PowerShell 판처럼 옵션을 끈 것으로 돈다 (까닭이 기록 첫머리에 적힌다)
                if (ocr.Ready) confirm = new WindowsClaimConfirmFinder(ocr);
                else confirmProblem = ocr.Problem;
            }
            else
            {
                confirm = new NeverConfirm();
                Console.Error.WriteLine("(재생: 보상 수령 확인 창은 읽지 않아요 — 늘 「확인 창이 아니다」 로 봐요. 정답지가 있으면 --confirm 으로 주세요)");
            }
        }
        var runner = DungeonRunner.Create(data, a.Get("dungeon") ?? "haesingung", a.Get("difficulty") ?? "hard", options, new RunParts
        {
            Emulator = replay,
            Clock = clock,
            Random = random,
            Log = log,
            StopRequested = () => replay.Ended,
            Atlas = atlas,
            AtlasProblem = atlasProblem,
            ClaimConfirm = confirm,
            ClaimConfirmProblem = confirmProblem,
            // --ocr 이 없으면 이름 그림으로만 맞춘다 (기록 첫머리에 그렇게 적힌다)
            People = a.Get("people") is { } peopleDir
                ? new PeopleBook(new PeopleStore(peopleDir), clock, ocr is null ? null : new WindowsNameTextReader(ocr))
                : null,
        });
        int cycles = runner.RunAsync().GetAwaiter().GetResult();
        if (a.Get("log") is { } file) File.WriteAllLines(file, log.Lines, new UTF8Encoding(false));
        if (replay.Unreadable.Count > 0)
            Console.Error.WriteLine($"(읽지 못한 화면 {replay.Unreadable.Count}장은 모르는 화면으로 보여 줬어요: {string.Join(", ", replay.Unreadable.Select(Path.GetFileName))})");
        Console.Error.WriteLine($"(끝: {cycles}바퀴 · 기록 {log.Lines.Count}줄)");
        return 0;
    }
}
