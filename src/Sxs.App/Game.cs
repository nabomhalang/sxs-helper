using System.IO;
using System.Text;
using Sxs.Core;
using Sxs.Core.Emulators;
using Sxs.Core.Homework;
using Sxs.Core.People;
using Sxs.Core.Run;
using Sxs.Core.Screens;
using Sxs.Windows;

namespace Sxs.App;

/// <summary>
/// 실행 파일 옆 data\ 에 든 화면 자료 (화면 정의 · 던전 · 화면 지도 · 기준 그림).
/// 못 읽어도 앱은 켜진다 — 그때는 던전 화면이 까닭을 보여 주고 시작 버튼이 잠긴다. 업데이트는 그대로 된다.
/// </summary>
internal sealed class GameFiles
{
    /// <summary>자료 폴더를 다른 곳으로 돌릴 때 쓰는 환경 변수 (시험용).</summary>
    public const string DataVariable = "SXS_GAME_DATA";

    public required string Dir { get; init; }
    public GameData? Data { get; init; }

    /// <summary>자료를 못 읽었으면 그 까닭.</summary>
    public string Problem { get; init; } = "";

    public Atlas? Atlas { get; init; }
    public string AtlasProblem { get; init; } = "";

    /// <summary>일일 숙제 표 (data/homework.toml · 던전 자료와 따로 읽는다 — 못 읽으면 숙제 화면만 까닭을 보인다).</summary>
    public HomeworkTable? Homework { get; init; }
    public string HomeworkProblem { get; init; } = "";

    /// <summary>구매 창에서 읽을 칸 (data/shop.toml · 숙제 대신 사기에만 쓴다).</summary>
    public ShopLayouts? Shop { get; init; }
    public string ShopProblem { get; init; } = "";

    public static string DefaultDir
    {
        get
        {
            var overridden = Environment.GetEnvironmentVariable(DataVariable);
            return !string.IsNullOrWhiteSpace(overridden) ? Path.GetFullPath(overridden) : Path.Combine(AppContext.BaseDirectory, "data");
        }
    }

    public static GameFiles Load() => Load(DefaultDir);

    public static GameFiles Load(string dir)
    {
        GameData? data = null;
        string problem = "";
        try
        {
            if (!Directory.Exists(dir)) problem = "화면 자료 폴더가 없어요: " + dir;
            else
            {
                data = GameData.Load(dir);
                if (data.Dungeons.Count == 0)
                {
                    data = null;
                    problem = "던전 자료가 하나도 없어요: " + Path.Combine(dir, "dungeons");
                }
            }
        }
        catch (Exception e)
        {
            // 무슨 까닭이든 창은 켜져야 한다 (업데이트로 고친 판을 받을 수 있게)
            problem = e.Message;
        }

        Atlas? atlas = null;
        string atlasProblem = "";
        if (data is not null)
        {
            try
            {
                atlas = Atlas.Load(Path.Combine(dir, "atlas"));
            }
            catch (Exception e)
            {
                atlasProblem = e.Message;
            }
        }
        HomeworkTable? homework = null;
        string homeworkProblem = "";
        try
        {
            homework = HomeworkTable.Load(dir);
        }
        catch (Exception e)
        {
            homeworkProblem = e.Message;
        }
        ShopLayouts? shop = null;
        string shopProblem = "";
        try
        {
            shop = ShopLayouts.Load(dir);
        }
        catch (Exception e)
        {
            shopProblem = e.Message;
        }
        return new GameFiles
        {
            Dir = dir, Data = data, Problem = problem, Atlas = atlas, AtlasProblem = atlasProblem,
            Homework = homework, HomeworkProblem = homeworkProblem, Shop = shop, ShopProblem = shopProblem,
        };
    }
}

/// <summary>설정에서 매크로 한 번 돌릴 거리를 만든다. 창과 창 없는 점검(--look)이 같은 길을 쓴다.</summary>
internal static class Macros
{
    public const string EmulatorName = "LD플레이어";

    public static EmulatorOptions Emulator(AppSettings settings) => new() { Kind = EmulatorKind.Ld, LdDir = settings.LdDirOrDefault };

    /// <summary>뒤 스레드에서 불린다 (글자 읽기를 켜는 데 시간이 걸릴 수 있다).</summary>
    /// <param name="press">false 면 보기만 한다 — 찍고 읽기만 하고 누르지 않는다.</param>
    /// <param name="people">블랙리스트 · 최근 만난 사람 장부. 창과 같은 인스턴스를 넘긴다 (같이 쓰는 동안 잠금이 걸린다).</param>
    public static LiveRequest Request(GameFiles files, AppSettings settings, PeopleStore people, MacroHooks hooks, bool press, Func<bool>? alsoStop = null)
    {
        var data = files.Data ?? throw new GameDataException("화면 자료를 읽지 못했어요 — " + files.Problem);
        var options = settings.Dungeon.ToRunOptions();
        var emulator = Emulator(settings);
        var clock = new SystemClock();
        // 글자 읽기: 늘 켠다 (수락 화면의 이름 · 보상 수령 확인 창). 못 켜면 블랙리스트는 이름 그림으로만 맞추고, 보상 받기는 끈 것으로 돈다
        var ocr = WindowsOcr.Create();
        return new LiveRequest
        {
            Data = data,
            DungeonId = settings.Dungeon.DungeonId,
            DifficultyId = settings.Dungeon.DifficultyId,
            Options = options,
            Emulator = EmulatorFactory.Create(emulator, new SystemHost()),
            TakeLock = () => EmulatorLock.TryTake(emulator),
            Clock = clock,
            Random = new SystemRandom(),
            Log = hooks.Log,
            StopRequested = alsoStop is null ? hooks.StopRequested : () => hooks.StopRequested() || alsoStop(),
            Atlas = files.Atlas,
            AtlasProblem = files.AtlasProblem,
            ClaimConfirm = options.ClaimReward && ocr.Ready ? new WindowsClaimConfirmFinder(ocr) : null,
            ClaimConfirmProblem = options.ClaimReward ? ocr.Problem : "",
            People = new PeopleBook(people, clock, new WindowsNameTextReader(ocr)),
            // 모르는 화면 모으기 (화면 지도 스위치 · 처음엔 꺼짐). 보기만 할 때는 LiveSession 이 안 넘긴다
            Unknown = options.CollectAfterSec > 0 ? new UnknownScreens(AppPaths.UnknownDir, clock) : null,
            Press = press,
        };
    }

    /// <summary>「지금 화면 확인」: 읽기만 한다. 뒤 스레드에서 부른다.</summary>
    public static async Task<ScreenCheckResult> CheckScreenAsync(GameFiles files, AppSettings settings)
    {
        var emulator = Emulator(settings);
        ScreenTable? table = null;
        try
        {
            table = files.Data?.Table(settings.Dungeon.DungeonId, settings.Dungeon.DifficultyId, settings.Dungeon.ClaimReward ? ["claim"] : null);
        }
        catch (GameDataException)
        {
            // 고른 던전이 자료에 없으면 화면 지도로만 이름을 붙인다
        }
        return await ScreenCheck.RunAsync(EmulatorFactory.Create(emulator, new SystemHost()), () => EmulatorLock.TryTake(emulator), table, files.Atlas)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// 일일 숙제 대신 사기 한 번 (「대신 하기」 의 「시작하기」 · 창 없는 --homework-look). 뒤 스레드에서 불린다.
    /// 창에서는 늘 <see cref="BuyMode.Buy"/> · 확인 전 흐름은 안 함(AllowUnverified = false) · 다른 화면 한 번이면 멈춤.
    /// 장부는 실제로 살 때만 연다 (자료 폴더의 homework.jsonl).
    /// </summary>
    /// <param name="press">false 면 보기만 한다 — 점검 뒤 지금 화면과 갈 길만 적는다.</param>
    public static HomeworkRequest Homework(GameFiles files, AppSettings settings, MacroHooks hooks, IReadOnlyList<BuyRequest> items, bool press)
    {
        var table = files.Homework ?? throw new GameDataException("숙제 표를 읽지 못했어요 — " + files.HomeworkProblem);
        var emulator = Emulator(settings);
        var clock = new SystemClock();
        var ocr = WindowsOcr.Create();
        return new HomeworkRequest
        {
            Table = table,
            Atlas = files.Atlas,
            AtlasProblem = files.Atlas is null ? (files.AtlasProblem.Length > 0 ? files.AtlasProblem : files.Problem) : "",
            Shop = files.Shop,
            ShopProblem = files.ShopProblem,
            Items = items,
            Emulator = EmulatorFactory.Create(emulator, new SystemHost()),
            TakeLock = () => EmulatorLock.TryTake(emulator),
            Reader = ocr.Ready ? new WindowsShopTextReader(ocr) : null,
            ReaderProblem = ocr.Problem,
            Ledger = () => new FileLedger(AppPaths.HomeworkLedger),
            Clock = clock,
            Random = new SystemRandom(),
            Say = message => hooks.Log.Line(clock.Now, message),
            StopRequested = hooks.StopRequested,
            Press = press,
            Mode = BuyMode.Buy,
            AllowUnverified = false,
            MaxWrong = 1,
        };
    }

    /// <summary>에뮬레이터가 켜져 있나: true · false · null (못 찾음 — problem 에 까닭). ldconsole 만 부른다 (게임 화면은 안 건드림).</summary>
    public static async Task<(bool? Running, string Problem)> EmulatorStateAsync(AppSettings settings)
    {
        var emulator = EmulatorFactory.Create(Emulator(settings), new SystemHost());
        if (await emulator.PrepareAsync().ConfigureAwait(false) is { } problem) return (null, problem);
        bool? running = await emulator.IsRunningAsync().ConfigureAwait(false);
        return (running, running is null ? "켜져 있는지 확인하는 도구(ldconsole.exe)를 못 찾았어요" : "");
    }
}

/// <summary>매크로 기록 파일 (자료 폴더의 macro.log). 다른 사람 닉네임이 들어갈 수 있어서 쓰는 사람 PC 에만 둔다.</summary>
internal static class MacroLog
{
    private const long MaxBytes = 2 * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false);

    public static string FilePath => Path.Combine(AppPaths.DataRoot, "macro.log");

    /// <summary>켤 때 한 번: 너무 커졌으면 옛 것 하나만 남기고 새로 시작한다.</summary>
    public static void Trim()
    {
        try
        {
            var file = new FileInfo(FilePath);
            if (file.Exists && file.Length > MaxBytes) File.Move(FilePath, Path.Combine(AppPaths.DataRoot, "macro.old.log"), overwrite: true);
        }
        catch (Exception)
        {
            // 창을 켜기 전에 불린다 — 여기서 무슨 일이 나도 창은 켜져야 한다 (기록 파일은 그대로 둔다)
        }
    }

    /// <summary>한 줄 덧붙인다. 못 적으면 IOException — 부르는 쪽(MacroHost)이 넘긴다.</summary>
    public static void Append(string line)
    {
        Directory.CreateDirectory(AppPaths.DataRoot);
        File.AppendAllText(FilePath, line + Environment.NewLine, Utf8);
    }
}

/// <summary>뜻밖의 오류를 자료 폴더의 crash.log 에 남긴다 (창은 계속 쓴다).</summary>
internal static class CrashLog
{
    public static void Write(Exception e)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataRoot);
            File.AppendAllText(Path.Combine(AppPaths.DataRoot, "crash.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {AppInfo.Version}{Environment.NewLine}{e}{Environment.NewLine}{Environment.NewLine}", new UTF8Encoding(false));
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
        }
    }
}
