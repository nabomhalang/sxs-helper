using System.IO;
using System.Text;
using Sxs.Core;
using Sxs.Core.Emulators;
using Sxs.Core.Gather;
using Sxs.Core.Homework;
using Sxs.Core.Maps;
using Sxs.Core.People;
using Sxs.Core.Run;
using Sxs.Core.Screens;
using Sxs.Windows;

namespace Sxs.App;

/// <summary>설정에서 매크로 한 번 돌릴 거리를 만든다. 창과 창 없는 점검(--look)이 같은 길을 쓴다.</summary>
internal static class Macros
{
    /// <summary>고른 에뮬레이터 이름 (「LD플레이어」 · 「MuMu 플레이어」 · 「블루스택」).</summary>
    public static string EmulatorName(AppSettings settings) => EmulatorChoice.Name(settings, HostOs.Windows);

    public static EmulatorOptions Emulator(AppSettings settings) => EmulatorChoice.Options(settings, HostOs.Windows);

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
            // 산 것 장부는 계정마다 따로 (한 계정에서 샀다고 다른 계정에서 못 사면 안 된다)
            Ledger = () => new FileLedger(AppPaths.HomeworkLedgerOf(Sxs.Core.Accounts.AccountBook.Current(settings).Id)),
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

    /// <summary>
    /// 자동 채집 한 판 (채집 지도의 「시작하기」). 뒤 스레드에서 불린다.
    /// </summary>
    /// <param name="press">false 면 보기만 한다 — 지금 화면을 읽고 처음 누를 것만 적는다.</param>
    public static GatherRequest Gather(GameFiles files, AppSettings settings, MacroHooks hooks, GatherKingdom kingdom,
        IReadOnlyList<GatherTarget> spots, IReadOnlyDictionary<GatherKind, int> room, bool press)
    {
        var emulator = Emulator(settings);
        var clock = new SystemClock();
        var ocr = WindowsOcr.Create();
        var (mark, markProblem) = WorldReader.LoadMark(files.Dir);
        var (sprites, spriteProblem) = NodeSprite.Load(files.Dir);
        return new GatherRequest
        {
            Kingdom = kingdom,
            Spots = spots,
            Room = room,
            WorldMark = mark,
            WorldMark2 = WorldReader.LoadMark2(files.Dir),
            WorldMark3 = WorldReader.LoadMark3(files.Dir),
            InviteMark = WorldReader.LoadInvite(files.Dir),
            NationLabels = NationRow.Load(files.Dir),
            GateMark = GateWindow.Load(files.Dir),
            MarkProblem = markProblem,
            Sprites = sprites,
            SpriteProblem = spriteProblem,
            Emulator = EmulatorFactory.Create(emulator, new SystemHost()),
            TakeLock = () => EmulatorLock.TryTake(emulator),
            Reader = ocr.Ready ? new WindowsShopTextReader(ocr) : null,
            ReaderProblem = ocr.Problem,
            Clock = clock,
            Random = new SystemRandom(),
            Say = message => hooks.Log.Line(clock.Now, message),
            StopRequested = hooks.StopRequested,
            Press = press,
            Shots = new GatherShots(AppPaths.GatherShotsDir, () => clock.Now),
        };
    }

    /// <summary>
    /// 에뮬레이터가 켜져 있나: true · false · null (못 찾음 — problem 에 까닭). 게임 화면은 안 건드린다
    /// (LD = ldconsole · MuMu = 명령줄 도구 · 블루스택 = 켜진 프로세스 — adb 연결은 하지 않는다).
    /// </summary>
    public static async Task<(bool? Running, string Problem)> EmulatorStateAsync(AppSettings settings)
    {
        var options = Emulator(settings);
        var emulator = EmulatorFactory.Create(options, new SystemHost());
        if (options.Kind == EmulatorKind.Ld && await emulator.PrepareAsync().ConfigureAwait(false) is { } problem) return (null, problem);
        bool? running = await emulator.IsRunningAsync().ConfigureAwait(false);
        return (running, running is null
            ? options.Kind == EmulatorKind.Ld ? "켜져 있는지 확인하는 도구(ldconsole.exe)를 못 찾았어요" : $"{emulator.Name} 가 깔린 곳을 못 찾았어요"
            : "");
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
