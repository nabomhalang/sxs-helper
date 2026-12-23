using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sxs.App.Updates;
using Sxs.Core;
using Sxs.Core.Accounts;
using Sxs.Core.Calc;
using Sxs.Core.Chat;
using Sxs.Core.Emulators;
using Sxs.Core.Homework;
using Sxs.Core.Licensing;
using Sxs.Core.Maps;
using Sxs.Core.People;
using Sxs.Core.Run;
using Sxs.Core.Updates;
using Sxs.Licensing;
using Sxs.Windows;
using Sxs.Windows.Chat;

namespace Sxs.App;

/// <summary>
/// 창을 띄우지 않고 하는 일 (점검 · 시험용).
///   --version                      버전
///   --info                         버전 · 설치 여부 · 설정 폴더
///   --check-update                 새 버전이 있는지만 확인
///   --self-update                  새 버전이 있으면 받아서 바꿔 끼움 (다시 켜지는 않음)
///   --render 그림.png [--page dungeon|black|homework|gather|map|chat|settings|mini] [--macro 모습] [--state 상태] [--scale 2] [--size 1080x575] [--cycles 150] [--dungeon last] [--notes 글.md] [--map-screen 화면id] [--tier 단계id] [--hw 모습] [--ticks id,id:auto]   창을 그림으로 뽑음 (화면에는 안 뜸)
///   --homework-look [--seconds 30] [--ld-dir 폴더] [--items arena_ticket:1]   일일 숙제 대신 사기를 **누르지 않고** 돌려 봄 (창과 같은 조립 · 잠금 · 점검 · 글자 읽기 뒤 지금 화면과 갈 길만)
///   --look [--seconds 5] [--dungeon id] [--difficulty id]   던전 매크로를 **누르지 않고 보기만** 돌려 봄 (창과 같은 길 · 에뮬레이터 화면은 찍음)
///   --drive [--seconds 5] [--ld-dir 폴더]   화면에 안 뜨는 창의 「시작하기」 → 「멈추기」 단추를 눌러 봄 (**보기만** · 단추가 매크로에 이어져 있는지)
///   --chat-check                   채팅: 이전 버전 입력기 값 · 다시 시작 기다림 · 에뮬레이터 창 · 저장한 발송 버튼 자리 판단 (**누르지 않음** · 키보드 훅 안 걺 · 레지스트리 안 씀)
///   --chat-ime-test                채팅: 입력기 스위치 쓰기 · 읽기 · 지우기를 시험 키(HKCU\Software\SxsHelperTest)에서만 해 봄 (진짜 값은 안 건드림)
///   --map-check 폴더               창을 **진짜로 띄워** 채집 지도 자료를 사이트에서 받아 그리고, 진짜 마우스로 휠 · 끌기 · 누르기를 해 보며 화면을 찍음
///   --window-check 폴더            창을 **진짜로 띄워** 진짜 마우스로 크기 바꾸기 · 최대화 · 작은 창을 해 봄 (매크로는 가짜)
///   --adb-check adb.exe            앱과 같은 길로 adb 서버를 띄우고 끝남 (서버가 앱 폴더를 쥐고 있지 않은지는 밖에서 폴더 이름을 바꿔 보고 안다)
///   --click-chat                   채팅: 화면에 안 뜨는 창의 스위치 · 지정 · 지우기 단추를 가짜 채팅으로 눌러 봄
/// 결과는 표준 출력에, --out 파일 을 주면 그 파일에도 적는다.
/// </summary>
internal static partial class Headless
{
    private static string? _outFile;

    public static bool TryRun(string[] args, out int code)
    {
        code = 0;
        if (args.Length == 0 || !args[0].StartsWith("--")) return false;
        _outFile = Value(args, "--out");
        try
        {
            switch (args[0])
            {
                case "--version": Say(AppInfo.Version); return true;
                case "--info": Info(); return true;
                case "--check-update": code = Update(apply: false).GetAwaiter().GetResult(); return true;
                case "--self-update": code = Update(apply: true).GetAwaiter().GetResult(); return true;
                case "--render": code = Render(args); return true;
                case "--look": code = Look(args); return true;
                case "--drive": code = Drive(args); return true;
                case "--click-black": code = ClickBlack(); return true;
                case "--click-accounts": code = ClickAccounts(); return true;
                case "--homework-look": code = HomeworkLook(args); return true;
                case "--chat-check": code = ChatCheck(); return true;
                case "--chat-ime-test": code = ChatImeTest(); return true;
                case "--click-chat": code = ClickChat(); return true;
                case "--click-key": code = ClickKey(); return true;
                case "--map-check": code = MapCheck(args); return true;
                case "--window-check": code = WindowCheck(args); return true;
                case "--adb-check": code = AdbCheck(args); return true;
#if SXS_TEST_HOST
                case "--keyed-demo": code = KeyedDemo(); return true;
#endif
                default: return false;
            }
        }
        catch (Exception e)
        {
            Say("error " + e.GetType().Name + ": " + e.Message);
            code = 1;
            return true;
        }
    }

    private static void Info()
    {
        var updater = Program.CreateUpdater();
        Say("version " + AppInfo.Version);
        Say("installed " + (updater.CanUpdate ? updater.CurrentVersion : "no"));
        Say("portable " + (updater is VelopackUpdater { IsPortable: true } ? "yes" : "no"));
        Say("data " + AppPaths.DataRoot);
        Say("settings " + (File.Exists(AppPaths.SettingsFile) ? "exists" : "none"));
        var files = GameFiles.Load();
        Say("game-data " + (files.Data is { } data ? $"ok {data.Dungeons.Count} dungeons" : "missing " + files.Problem));
        Say("atlas " + (files.Atlas is { } atlas ? $"ok {atlas.Screens.Count} screens" : "missing " + files.AtlasProblem));
    }

    private static async Task<int> Update(bool apply)
    {
        var updater = Program.CreateUpdater();
        if (!updater.CanUpdate) { Say("unavailable (not installed)"); return 2; }

        var offer = await updater.CheckAsync(CancellationToken.None);
        if (updater is VelopackUpdater checkedBy) Say("source " + checkedBy.Source);
        if (offer is null) { Say("up-to-date " + updater.CurrentVersion); return 0; }
        Say($"offer {updater.CurrentVersion} -> {offer.Version} ({offer.DownloadBytes} bytes)");
        foreach (var line in ReleaseNotes.ToLines(offer.Notes)) Say("note " + line);
        if (!apply) return 0;

        var last = -1;
        await updater.DownloadAsync(p => { if (p / 25 != last) { last = p / 25; Say($"download {p}%"); } }, CancellationToken.None);
        Say("downloaded");
        ((VelopackUpdater)updater).ApplyAfterExit();
        Say("applying after exit");
        return 0;
    }

    /// <summary>
    /// 창을 화면에 띄우지 않고 그림으로 뽑는다.
    ///   --state (업데이트): start · dev · uptodate · checkfailed · offer · downloading · waiting · applying · failed · updated
    ///   --macro (던전 화면): idle · running · break · stopping · stopped · off · busy · nodata
    ///   --hw (일일 숙제 「대신 하기」 카드 · 결투장을 고름): ready · confirm · running · stopping · done · stopped · warn · none (none = 다 꺼짐) — 사기는 가짜
    ///   --ticks (일일 숙제 오늘 한 것): 숙제 id 를 쉼표로 · 「:auto」 를 붙이면 대신 산 것 · 「:3」 이면 3번째까지 한 것 (시각은 16:20 부터 지어냄)
    ///   --accounts two|three|eight[,now=1] (지어낸 계정 둘 · 셋 · 여덟) · --acct acct:remove,… (계정 화면에서 누른 모습)
    /// </summary>
    /// <summary>adb 서버는 앱이 꺼져도 남는다. 앱이 띄우는 것과 같은 길로 띄워만 두고 끝난다.</summary>
    private static int AdbCheck(string[] args)
    {
        var host = new SystemHost();
        Say($"작업 폴더 {Environment.CurrentDirectory}");
        host.StartAsync(args[1], "start-server", 30000).GetAwaiter().GetResult();
        Say("adb 서버를 띄웠어요");
        var answer = host.RunAsync(args[1], "devices", 15000).GetAwaiter().GetResult();
        Say($"adb 답 {answer?.Trim().Split('\n')[0].Trim() ?? "없음"}");
        return answer is null ? 1 : 0;
    }

    private static int Render(string[] args)
    {
        var path = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : null;
        if (path is null) { Say("usage: --render <png> [--page dungeon|settings|key] [--key none|revoked|…] [--macro running] [--state offer] [--scale 2]"); return 2; }
        var state = Value(args, "--state") ?? "start";
        var macro = Value(args, "--macro") ?? "idle";
        var page = Value(args, "--page") ?? "dungeon";
        var scale = double.TryParse(Value(args, "--scale"), out var s) && s is >= 1 and <= 4 ? s : 1;

        // 그림만 뽑는 것이니 진짜 설정 파일은 건드리지 않는다
        var temp = Path.Combine(Path.GetTempPath(), "sxs-render-" + Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(Path.Combine(temp, "settings.json"));
        var settings = new AppSettings { LastRunVersion = state == "updated" ? "0.0.0" : "0.0.1", CheckUpdatesOnStart = state != "dev" };
        // --cycles 150: 바퀴 제한을 「직접」 으로 (직접 입력 줄이 보이는 모습)
        if (int.TryParse(Value(args, "--cycles"), out var cycles)) settings = settings with { Dungeon = settings.Dungeon with { MaxCycles = cycles } };
        // --emulator mumu|bluestacks: 쓰는 에뮬레이터 (왼쪽 판 이름 · 설정 화면)
        if (Value(args, "--emulator") is { } emulator) settings = settings with { Emulator = settings.Emulator with { Kind = emulator } };
        // --notes 파일: 알림 창에 보일 바뀐 점 (릴리스 글이 알림 창에 어떻게 들어가는지 볼 때)
        string? notes = Value(args, "--notes") is { } notesFile ? File.ReadAllText(notesFile) : null;
        string hw = Value(args, "--hw") ?? "";
        // --chat (채팅 화면 · 가짜 채팅): off(기본) · pending(입력기를 켜고 아직 다시 시작 전) · on(켜짐 · 발송 버튼 지정 · 최근 기록) · nospot(엔터만 켬) · error(지정 실패) · old(0.9.0 에서 지정한 자리) · bar(한글 입력칸 켬)
        string chatState = Value(args, "--chat") ?? "off";
        var demoBoot = new DateTimeOffset(DemoNow).AddHours(-5);
        var chat = new DemoChat(oldIme: chatState is "pending" or "on", demoBoot, pickError: chatState == "error" ? "마우스가 게임 창 위에 없었어요 · 다시 해 주세요" : "");
        settings = chatState switch
        {
            "pending" => settings with { Chat = settings.Chat with { ImeChangedBoot = demoBoot, ImeBefore = false } },
            "on" => settings with { Chat = new ChatSettings { EnterSend = true, ImeChangedBoot = demoBoot.AddDays(-1), Spots = new Dictionary<string, SendSpot> { [ChatEmulators.BlueStacks] = DemoChat.DemoSpot } } },
            "bar" => settings with { Chat = new ChatSettings { KoreanBar = true, EnterSend = true, Spots = new Dictionary<string, SendSpot> { [ChatEmulators.BlueStacks] = DemoChat.DemoSpot } } },
            "nospot" => settings with { Chat = settings.Chat with { EnterSend = true } },
            "old" => settings with { Chat = new ChatSettings { EnterSend = true, Spots = new Dictionary<string, SendSpot> { [ChatEmulators.BlueStacks] = DemoChat.OldSpot } } },
            _ => settings,
        };
        // 일일 숙제 체크 시각 · 게임 날짜는 지어낸 때로 (그림마다 같게)
        MainWindow.Clock = () => DemoNow;
        MainWindow.AskEmulator = false;
        if (Value(args, "--ticks") is { Length: > 0 } ticks)
            HomeworkTodo.Save(Path.Combine(temp, HomeworkTodo.FileName), new HomeworkToday(Ledger.GameDay(DemoNow, 8),
                ticks.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select((t, i) => new HomeworkTick(t.Split(':')[0], DemoNow.AddMinutes(-7 * i),
                        t.Split(':') is [_, var n] && int.TryParse(n, out var upTo) ? upTo : 99, t.EndsWith(":auto", StringComparison.Ordinal))).ToList()));

        Program.CreateApp();
        var files = macro == "nodata" ? GameFiles.Load(Path.Combine(temp, "no-data")) : GameFiles.Load();
        // --hw: 「대신 하기」 에서 결투장을 고른 모습 (none 이면 하나도 안 고름)
        if (hw.Length > 0 && hw != "none" && files.Homework is { } hwTable)
            settings = settings with { Homework = HomeworkPlan.SetAutoBuy(hwTable, settings.Homework, "arena_ticket", true) };
        // --dungeon last: 가장 뒤 던전 · 가장 뒤 난이도를 고른 모습 (난이도 칸이 가장 많은 던전이 뒤에 온다)
        if (Value(args, "--dungeon") == "last" && files.Data?.Dungeons is [.., var lastDungeon])
            settings = settings with { Dungeon = settings.Dungeon with { DungeonId = lastDungeon.Id, DifficultyId = lastDungeon.Difficulties[^1].Id } };
        if (Value(args, "--accounts") is { Length: > 0 } accounts)
            settings = DemoAccounts(settings, files, accounts.Replace("two", DemoTwo, StringComparison.Ordinal).Replace("three", DemoThree, StringComparison.Ordinal).Replace("eight", DemoEight, StringComparison.Ordinal));
        using var hold = new ManualResetEventSlim();
        // --map-screen notice: 화면 지도에서 그 화면이 「지금 화면」 인 모습 (도는 중이면 매크로가 그 화면을 본 것처럼)
        string mapScreen = Value(args, "--map-screen") ?? "";
        // 자동 채집 그림 (--gather …,gather:auto,gather:auto): 「auto-hold」 가 있으면 캐는 중인 채로 붙잡아 둔다 (아니면 가짜 채집이 바로 끝난다)
        using var gaHold = new ManualResetEventSlim(!(Value(args, "--gather") ?? "").Contains("auto-hold", StringComparison.Ordinal));
        var host = DemoHost(macro, files, hold, mapScreen, hw, gaHold: gaHold, travel: DemoGather.How(Value(args, "--gather") ?? ""));
        var flow = new UpdateFlow(new DemoUpdater(state, notes)) { IsBusy = () => state == "waiting" };
        // 블랙리스트 · 최근 만난 사람은 지어낸 이름으로 (진짜 장부는 안 읽는다)
        var people = DemoPeople(Path.Combine(temp, "people"));
        // --gather loading|failed|gather:kingdom:14,gather:area:0: 채집 지도 칸의 모습 (지어낸 지도 — 인터넷을 안 쓴다)
        string gather = Value(args, "--gather") ?? "";
        var site = new DemoGather { Down = gather == "failed", Hold = gather == "loading" ? new() : null };
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());      // 기다린 뒤의 일이 창 스레드로 오게 (창을 안 돌리므로)
        var window = new MainWindow(store, settings, flow, host, files, people, animate: false, chat: chat,
            gather: new GatherSource(new GatherStore(Path.Combine(temp, "gather"), site)));
        // --size 1080x575: 화면이 작아서 창이 줄어든 모습 (창을 띄울 때는 화면 크기에 맞춰 스스로 줄인다)
        if (Value(args, "--size") is { } wanted && wanted.Split('x') is [var w, var h]
            && double.TryParse(w, out var width) && double.TryParse(h, out var height))
        {
            window.Width = Math.Clamp(width, 400, 4000);
            window.Height = Math.Clamp(height, 300, 4000);
            window.FitLayout(window.Width - 28, window.Height - 28);        // 둘레 14 는 그림자 자리
        }
        if (page == "settings") window.ShowSettingsPage();
        if (page == "chat")
        {
            window.Press("chat");
            if (chatState == "error") window.Press("chat:pick");
            if (chatState == "on")
            {
                var at = new DateTimeOffset(DemoNow);
                chat.Fire(SendVerdict.Press, at.AddMinutes(-6));
                chat.Fire(SendVerdict.Press, at.AddMinutes(-4));
                chat.Fire(SendVerdict.Different, at.AddMinutes(-2));
                chat.Fire(SendVerdict.Press, at.AddSeconds(-20));
            }
        }
        if (page == "black") window.ShowBlackPage();
        // --page key --key revoked: 키 화면 · --page settings --key ending: 설정 › 키 (서버 없이 지어낸 상태 · 실제 값 없음)
        if (page == "key" || Value(args, "--key") is not null)
        {
            string which = Value(args, "--key") ?? (page == "key" ? "none" : "open");
            window.ShowKeyDemo(KeyDemo.State(which, new DateTimeOffset(DemoNow)), KeyDemo.Device, KeyDemo.IsLocked(which), KeyDemo.SavedTail(which), checking: which == "checking");
            if (page == "key" && Value(args, "--typed") is { } typed) window.TypeKey(typed);
        }
        if (page == "map") window.ShowMapPage(host.Running ? null : mapScreen);
        if (page == "gather") window.Press("map");
        // --calc exp|server|star|tab:star,type:Gear=110: 계산기에 지어낸 값을 적은 모습
        if (page == "calc")
        {
            window.Press("calc");
            string calc = Value(args, "--calc") ?? "";
            foreach (string press in (calc switch { "exp" => CalcDemo.Exp, "server" => CalcDemo.Server, "star" => CalcDemo.Star, _ => calc }).Split(',', StringSplitOptions.RemoveEmptyEntries)) window.Press("calc:" + press);
        }
        // --tier mid: 일일 숙제 화면에서 그 단계를 누른 모습 (설정은 그림용 임시 파일)
        if (page == "homework") window.ShowHomeworkPage(Value(args, "--tier"));
        if (hw is "confirm" or "running" or "stopping" or "done" or "stopped" or "warn")
        {
            if (page != "homework") window.ShowHomeworkPage(null);     // 단추는 숙제 화면에 있다 → 누른 뒤 고른 화면으로 돌아감
            window.Press("hw:go");              // 시작하기 → 확인
            if (hw != "confirm")
            {
                window.Press("hw:go");          // 사기 시작 (가짜 사기)
                var until = DateTime.Now.AddSeconds(5);
                while (DateTime.Now < until && (hw is "running" or "stopping" ? host.Snapshot().TotalLines < 2 : host.Running)) Thread.Sleep(20);
                if (hw == "stopping") host.Stop();
            }
            if (page is "dungeon" or "map" or "settings") window.Press(page);
        }
        // --acct bad: 못 쓰는 이름 · 못 읽는 날짜를 적은 모습 (명령줄에 한글을 안 넘기려고 여기서 풀어 준다)
        string acct = Value(args, "--acct") ?? "";
        foreach (string press in (acct == "bad" ? "acct:open=모름,acct:name=부캐" : acct).Split(',', StringSplitOptions.RemoveEmptyEntries)) window.Press(press);
        window.ShowEmulatorState(macro == "off" ? false : true, "");

        if (state != "start" && state != "updated")
        {
            _ = flow.CheckAsync(manual: true);          // 가짜라 바로 끝난다
            if (state is "downloading" or "waiting" or "applying" or "failed") _ = flow.AcceptAsync();
        }
        window.Refresh();

        Window shown = page == "mini" ? window.MakeMini() : window;
        var root = (FrameworkElement)shown.Content;
        var size = new Size(shown.Width, shown.Height);
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        if (page == "gather")
        {
            Pump(TimeSpan.FromMilliseconds(600), () => false);
            root.UpdateLayout();
            foreach (string press in gather.Split(',').Where(p => p.StartsWith("gather:", StringComparison.Ordinal)))
            {
                window.Press(press);
                Pump(TimeSpan.FromMilliseconds(150), () => false);
                root.UpdateLayout();
            }
            // 자동 채집을 켰으면: 붙잡아 둔 판은 기록이 나올 때까지 · 아니면 끝날 때까지
            if (host.Snapshot().Kind == MacroKind.Gather)
            {
                Pump(TimeSpan.FromSeconds(3), () => gaHold.IsSet ? !host.Running : host.Snapshot().Lines.Count >= 2);
                Pump(TimeSpan.FromMilliseconds(150), () => false);
                root.UpdateLayout();
            }
        }
        if (page == "map")
        {
            window.ScrollMapToNow();
            root.UpdateLayout();
        }

        var bitmap = new RenderTargetBitmap((int)(size.Width * scale), (int)(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using (var file = File.Create(path)) encoder.Save(file);

        hold.Set();
        gaHold.Set();
        host.Idle.Wait(TimeSpan.FromSeconds(5));
        try { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); } catch (IOException) { }
        Say($"rendered {page} macro={macro} state={state}{(hw.Length > 0 ? " hw=" + hw : "")} {bitmap.PixelWidth}x{bitmap.PixelHeight} font={FontOf(window)}");
        return 0;
    }

    /// <summary>지어낸 계정들: 「이름=서버가 열린 날=단계」 를 쉼표로 · 「now=n」 이면 n번째 계정을 쓰는 중.</summary>
    private const string DemoTwo = "본캐=2026-10-05=light,부캐=2026-11-20=free";
    private const string DemoThree = DemoTwo + ",길드원이 맡긴 계정 이름이 김=10/30=heavy";
    private const string DemoEight = DemoThree + ",넷째=10-12=free,다섯째==mid,여섯째=10-28=free,일곱째=10-20=light,여덟째==free";

    private static AppSettings DemoAccounts(AppSettings settings, GameFiles files, string spec)
    {
        int now = 0, at = 0;
        foreach (string part in spec.Split(','))
        {
            if (part.StartsWith("now=", StringComparison.Ordinal))
            {
                now = int.Parse(part[4..], CultureInfo.InvariantCulture);
                continue;
            }
            string[] f = part.Split('=');
            string id = AccountBook.FirstId;
            if (at++ == 0) settings = AccountBook.Rename(settings, id, f[0]).Settings;
            else
            {
                var added = AccountBook.Add(settings, f[0]);
                (settings, id) = (added.Settings, added.Id);
            }
            settings = AccountBook.Switch(settings, id);
            settings = settings with
            {
                Calc = settings.Calc with { Open = f[1] },
                Homework = files.Homework is { } table ? HomeworkPlan.ChooseTier(table, settings.Homework, f[2]) : settings.Homework,
            };
        }
        return AccountBook.Switch(settings, AccountBook.All(settings)[now].Id);
    }

    /// <summary>그림 · 단추 시험의 지어낸 「지금」 (일일 숙제 체크 시각 · 게임 날짜).</summary>
    private static readonly DateTime DemoNow = new(2026, 12, 12, 16, 20, 0);

    /// <summary>
    /// 그림용 가짜 매크로: 정해 둔 기록 · 상태를 내놓고 그 모습에서 멈춰 있는다 (에뮬레이터는 안 건드린다).
    /// 숙제 사기도 가짜만 넘긴다 — 창이 진짜 요청을 만들어 넘겨도 에뮬레이터 · 장부는 안 쓴다.
    /// </summary>
    /// <param name="hw">가짜 숙제 사기가 끝나는 모습: done · stopped · warn (running · stopping 은 hold 까지 붙잡아 둠).</param>
    /// <param name="hwHold">주면 숙제 사기가 이것을 기다렸다 끝난다 (단추 시험에서 「사는 중」 을 볼 때).</param>
    private static MacroHost DemoHost(string macro, GameFiles files, ManualResetEventSlim hold, string screen = "", string hw = "done", ManualResetEventSlim? hwHold = null, ManualResetEventSlim? gaHold = null, string travel = "")
    {
        var start = DateTime.Now.AddMinutes(-83).AddSeconds(-12);
        var reached = new ManualResetEventSlim();
        Task<LiveOutcome> Play(LiveRequest r, CancellationToken ct)
        {
            DateTime at = start;
            void Line(string message) => r.Log.Line(at = at.AddSeconds(7), message);
            RunStatus Status(string name, int cycles, DateTime? until = null) => new(name, "", cycles, 31, true, until, start, DateTime.Now);

            if (macro == "busy")
            {
                Line("다른 매크로가 이미 돌고 있어서 시작하지 않아요");
                reached.Set();
                return Task.FromResult(new LiveOutcome(LiveResult.Busy, 0, []));
            }
            if (macro == "off")
            {
                Line("LD플레이어: 꺼져 있어요 — 시작하지 않아요");
                reached.Set();
                return Task.FromResult(new LiveOutcome(LiveResult.NotReady, 0, ["LD플레이어: 꺼져 있어요"]));
            }
            Line("시작해요 (LD플레이어 · 해신궁 유적 · 어려움 · 최대 200바퀴 · 2시간)");
            Line("저택 → 노트");
            Line("노트 → 일일 던전");
            Line("목록 → 해신궁 유적");
            Line("던전 화면 · 해신궁 유적 · 어려움 → 매칭");
            Line("매칭 기다리는 중 · 해신궁 유적 · 어려움");
            Line("매칭 성공 → 수락");
            Line("전투 준비 → 준비");
            Line("  준비 눌렀어요 (525,1200 · 120ms)");
            Line("로비 맵 → 투표");
            Line("  투표했어요 (513,820 · 130ms)");
            Line("결과 화면 → 나가기");
            Line("  따봉 3명 줬어요");
            Line("한 바퀴 끝 · 27번째");
            Line("던전 화면 · 해신궁 유적 · 어려움 → 매칭");
            Line("매칭 기다리는 중 · 해신궁 유적 · 어려움");
            if (macro == "break")
            {
                Line("쉬는 시간 · 4분 37초 쉬어요");
                r.Log.Status(Status("break", 27, DateTime.Now.AddMinutes(3).AddSeconds(12)));
            }
            else if (screen.Length > 0) r.Log.Status(Status("unknown", 27) with { Screen = screen });
            else r.Log.Status(Status("matching", 27));
            if (macro == "stopped")
            {
                Line("멈춰 달라고 해서 멈춰요");
                r.Log.Status(Status("stopped", 27));
                reached.Set();
                return Task.FromResult(new LiveOutcome(LiveResult.Ran, 27, []));
            }
            reached.Set();
            hold.Wait(ct);
            return Task.FromResult(new LiveOutcome(LiveResult.Ran, 27, []));
        }

        Task<HomeworkRun> Buy(HomeworkRequest r, CancellationToken ct)
        {
            r.Say("결투장 입장권 구매 · 결투장으로 가요");
            r.Say("결투장 입장권 구매 · 구매 창을 열었어요 (1/8 · 다음 15 루나)");
            if (hw == "warn")
            {
                r.Say("다른 매크로가 이미 돌고 있어서 시작하지 않아요");
                return Task.FromResult(new HomeworkRun(HomeworkResult.Busy, null, []));
            }
            if (hw is "running" or "stopping") hold.Wait(ct);
            hwHold?.Wait(ct);
            if (hw == "stopped")
            {
                r.Say("창 대신 모르는 화면이 나와서 멈춰요");
                var stopped = new BuyOutcome([new ItemOutcome("arena_ticket", ItemState.Stopped, 0, 0, "")], 0, "창 대신 모르는 화면이 나와서 멈춰요");
                return Task.FromResult(new HomeworkRun(HomeworkResult.Ran, stopped, []));
            }
            r.Say("결투장 입장권 구매 · 2번 샀어요 (3/8 · 35 루나)");
            var bought = new BuyOutcome([new ItemOutcome("arena_ticket", ItemState.Done, 2, 35, "")], 35, "");
            return Task.FromResult(new HomeworkRun(HomeworkResult.Ran, bought, []));
        }

        // 자동 채집도 가짜: 두 줄 적고, gaHold 가 풀리면 두두베리 네 개를 캔 것으로 끝낸다
        var host = new MacroHost(Play, homework: Buy, gather: (r, ct) => Task.FromResult(DemoGather.Dig(r, () => gaHold?.Wait(ct))),
            trip: (r, stops, ct) => Task.FromResult(DemoGather.Travel(r, stops, () => gaHold?.Wait(ct), travel)));
        if (macro is "idle" or "nodata" || files.Data is null) return host;
        var emulator = Macros.Emulator(new AppSettings());
        host.Start(hooks => new LiveRequest
        {
            Data = files.Data,
            Emulator = EmulatorFactory.Create(emulator, new SystemHost()),
            TakeLock = () => null,
            Clock = new SystemClock(),
            Random = new SystemRandom(1),
            Log = hooks.Log,
            StopRequested = hooks.StopRequested,
        });
        reached.Wait(TimeSpan.FromSeconds(5));
        if (macro == "stopping") host.Stop();
        if (macro is "stopped" or "busy" or "off") host.Idle.Wait(TimeSpan.FromSeconds(5));
        return host;
    }

    /// <summary>
    /// 던전 매크로를 누르지 않고 보기만 돌려 본다: 창이 쓰는 것과 같은 자료 · 같은 조립 · 같은 손잡이(MacroHost)로.
    /// 에뮬레이터 화면은 찍지만 누르기는 보내지 않는다. 설정 파일 · 기록 파일은 건드리지 않는다.
    /// </summary>
    private static int Look(string[] args)
    {
        int seconds = int.TryParse(Value(args, "--seconds"), out var n) && n is >= 1 and <= 600 ? n : 5;
        var files = GameFiles.Load();
        Say("game-data " + (files.Data is { } data ? $"ok {data.Dungeons.Count} dungeons · {files.Dir}" : "missing " + files.Problem));
        Say("atlas " + (files.Atlas is { } atlas ? $"ok {atlas.Screens.Count} screens" : "missing " + files.AtlasProblem));
        var ocr = WindowsOcr.Create();
        Say("ocr " + (ocr.Ready ? "ready" : ocr.Problem));

        var settings = new AppSettings();
        settings = settings with
        {
            LdDir = Value(args, "--ld-dir"),
            Dungeon = settings.Dungeon with
            {
                DungeonId = Value(args, "--dungeon") ?? settings.Dungeon.DungeonId,
                DifficultyId = Value(args, "--difficulty") ?? settings.Dungeon.DifficultyId,
                ClaimReward = args.Contains("--claim"),
            },
        };
        var until = DateTime.Now.AddSeconds(seconds);
        var host = new MacroHost { OnLine = Say };
        // 진짜 장부를 읽기만 한다 (보기만 하는 판은 최근 만난 사람을 남기지 않는다)
        var people = new PeopleStore(AppPaths.PeopleDir);
        Say($"people {people.Black().Count} blacklisted · {people.Dir}");
        host.Start(hooks => Macros.Request(files, settings, people, hooks, press: false, alsoStop: () => DateTime.Now >= until));
        if (!host.Idle.Wait(TimeSpan.FromSeconds(seconds + 120)))
        {
            host.Stop();
            Say("timeout (the macro did not stop)");
            return 1;
        }

        var s = host.Snapshot();
        foreach (string line in s.Outcome?.Checks ?? []) Say("check " + line);
        var view = DungeonViews.Of(s, DateTime.Now, Macros.EmulatorName(new AppSettings()), "", id => files.Atlas?.Get(id)?.Name);
        Say($"view {view.Title} | {view.Sub}");
        if (s.Problem.Length > 0) { Say("problem " + s.Problem); return 1; }
        Say($"result {s.Outcome?.Result} cycles={s.Outcome?.Cycles} lines={s.TotalLines}");
        return s.Outcome?.Result switch
        {
            LiveResult.Ran => 0,
            LiveResult.Busy => 3,
            _ => 1,
        };
    }

    /// <summary>
    /// 화면에 안 뜨는 창을 만들어 「시작하기」 를 누르고, 잠깐 돌린 뒤 「멈추기」 를 눌러 본다.
    /// 단추 → 매크로 → 창에 다시 그리기까지 진짜 창과 같은 길이고, 누르기만 보내지 않는다 (<see cref="MainWindow.LookOnly"/>).
    /// 끝난 값은 --look 과 같다: 돌았으면 0 · 다른 매크로가 도는 중이면 3 · 그 밖에는 1.
    /// </summary>
    private static int Drive(string[] args)
    {
        int seconds = int.TryParse(Value(args, "--seconds"), out var n) && n is >= 1 and <= 120 ? n : 5;
        // 시험이니 진짜 설정 파일은 건드리지 않는다
        var temp = Path.Combine(Path.GetTempPath(), "sxs-drive-" + Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(Path.Combine(temp, "settings.json"));
        var settings = new AppSettings { LastRunVersion = AppInfo.Version, CheckUpdatesOnStart = false, LdDir = Value(args, "--ld-dir") };
        // --collect: 「모르는 화면 모으기」 를 켠 채로 (보기만 하는 판은 그래도 아무것도 안 남겨야 한다 — 밖에서 captures 폴더로 확인)
        if (args.Contains("--collect")) settings = settings with { Dungeon = settings.Dungeon with { CollectUnknown = true } };

        Program.CreateApp();
        var files = GameFiles.Load();
        Say("game-data " + (files.Data is { } data ? $"ok {data.Dungeons.Count} dungeons" : "missing " + files.Problem));
        Say($"collect {(settings.Dungeon.CollectUnknown ? "on" : "off")} · {AppPaths.UnknownDir}");
        var host = new MacroHost { OnLine = Say };
        var flow = new UpdateFlow(new NoUpdater()) { IsBusy = () => host.Running };
        // 장부는 진짜 자리(SXS_DATA_DIR 로 돌릴 수 있음)를 쓴다 — 보기만 하는 판이 아무것도 안 남기는지 밖에서 확인할 수 있게
        var people = new PeopleStore(AppPaths.PeopleDir);
        Say($"people {people.Black().Count} blacklisted · {people.Dir}");
        var window = new MainWindow(store, settings, flow, host, files, people, animate: false) { LookOnly = true };
        try
        {
            Say("before " + window.Describe());
            window.ClickStart();
            Say("click start running=" + host.Running);
            Pump(TimeSpan.FromSeconds(seconds), () => false);
            bool ran = host.Running;
            Say($"during running={ran} " + window.Describe());
            if (ran)
            {
                window.ClickStart();
                Say("click stop");
            }
            Pump(TimeSpan.FromSeconds(120), () => !host.Running);
            Pump(TimeSpan.FromMilliseconds(400), () => false);      // 줄 서 있는 그리기가 끝나게
            if (host.Running)
            {
                host.Stop();
                Say("timeout (the macro did not stop)");
                return 1;
            }
            var s = host.Snapshot();
            Say($"after running={host.Running} " + window.Describe());
            if (s.Problem.Length > 0) { Say("problem " + s.Problem); return 1; }
            Say($"result {s.Outcome?.Result} cycles={s.Outcome?.Cycles} lines={s.TotalLines} runs={s.Runs}");
            return s.Outcome?.Result switch
            {
                LiveResult.Ran => 0,
                LiveResult.Busy => 3,
                _ => 1,
            };
        }
        finally
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); } catch (IOException) { }
        }
    }

    /// <summary>
    /// 화면에 안 뜨는 창에서 블랙리스트 화면 단추를 차례로 눌러 본다 (매크로가 도는 중인 모습 · 지어낸 이름 장부 · 진짜 장부는 안 건드림).
    /// 줄마다 「무엇을 눌렀나 · 창에 보이는 것」 을 적고, 기대와 다르면 「FAIL」. 끝난 값: 다 맞으면 0 · 아니면 1.
    /// </summary>
    /// <summary>
    /// 키 화면 단추 길: 잠김 → 모양이 틀린 키 → 서버가 안 받는 키 → 받은 키 → 열림 → 다시 켜기(저장된 확인 · 서버에 못 닿음 · 서버가 거절).
    /// 가짜 키 서버만 쓴다 (진짜 서버 · 진짜 license.json 에 안 닿는다). 매크로는 못 켜는지만 보고 켜지는 않는다.
    /// </summary>
    private static int ClickKey()
    {
        var temp = Path.Combine(Path.GetTempPath(), "sxs-click-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        var settings = new AppSettings { LastRunVersion = AppInfo.Version, CheckUpdatesOnStart = false };
        MainWindow.Clock = () => DateTime.Now;
        MainWindow.AskEmulator = false;
        // 창을 여러 번 새로 만든다 → 첫 창을 닫아도 앱이 끝나지 않게 (기본은 첫 창이 닫히면 끝남)
        Program.CreateApp().ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var files = GameFiles.Load();
        using var server = new DemoKeyServer();
        var license = new LicenseFile(Path.Combine(temp, "license.json"));
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        int failed = 0;
        MainWindow? window = null;
        MacroHost? host = null;

        MainWindow Open()
        {
            window?.Close();
            host = new MacroHost(Hold) { OnLine = Say };
            var flow = new UpdateFlow(new NoUpdater()) { IsBusy = () => host.Running };
            var gate = new LicenseGate(license, server, server.Trust, KeyDemo.Device, AppInfo.Version, "win");
            window = new MainWindow(new SettingsStore(Path.Combine(temp, "settings.json")), settings, flow, host, files, new PeopleStore(Path.Combine(temp, "people")),
                animate: false, gate: gate) { LookOnly = true };
            return window;
        }
        void Wait(Task task) => Pump(TimeSpan.FromSeconds(10), () => task.IsCompleted);
        void Step(string what, Action act, params string[] want)
        {
            try
            {
                act();
                Pump(TimeSpan.FromMilliseconds(150), () => false);
            }
            catch (Exception e)
            {
                failed++;
                Say($"FAIL {what}: {e}");      // 어디서 났는지까지 (CI 에서만 도는 시험이라)
                return;
            }
            string now = window!.DescribeKey() + $" running={host!.Running} calls={server.Calls}";
            var missing = want.Where(w => !now.Contains(w, StringComparison.Ordinal)).ToList();
            if (missing.Count > 0) failed++;
            Say($"{(missing.Count > 0 ? "FAIL " : "")}{what}: {now}" + (missing.Count > 0 ? " · 기대: " + string.Join(" · ", missing) : ""));
        }

        // 매크로 대신: 멈춰 달라고 할 때까지 그냥 기다린다 (게임에는 아무것도 안 보낸다)
        static Task<LiveOutcome> Hold(LiveRequest request, CancellationToken ct) => Task.Run(async () =>
        {
            while (!request.StopRequested() && !ct.IsCancellationRequested) await Task.Delay(20, CancellationToken.None);
            return new LiveOutcome(LiveResult.Ran, 0, []);
        });

        string good = KeyCode.Format(KeyCode.New()), revoked = KeyCode.Format(KeyCode.New());
        server.Refuse[revoked] = Denial.Revoked;
        try
        {
            Open();
            Step("fresh", () => Wait(window!.CheckKeyAsync()), "locked=True", "page=key", "title=키", "nav=False", "mini=False", "msg=[]", "retry=False", "calls=0");
            Step("menu-locked", () => { window!.Press("settings"); window.Press("dungeon"); }, "locked=True", "page=key");
            Step("start-locked", () => window!.ClickStart(), "running=False", "page=key");
            Step("mistyped", () => Wait(window!.TryKeyAsync("SXS-1234")), "locked=True", "msg=[키 모양이 맞지 않아요", "calls=0");
            Step("revoked", () => Wait(window!.TryKeyAsync(revoked)), "locked=True", "msg=[쓸 수 없게 된 키예요", "retry=False", "calls=1");
            Step("good", () => Wait(window!.TryKeyAsync(good.ToLowerInvariant().Replace("-", " "))), "locked=False", "page=dungeon", "nav=True", "mini=True", "owner=[길드 친구 님의 키]", "calls=2");
            Step("settings", () => window!.Press("settings"), "page=settings", "title=설정", "detail=[끝 " + good[^5..]);
            Step("change-bad", () => Wait(window!.TryKeyAsync(revoked, fromSettings: true)), "locked=False", "page=settings", "change=[쓸 수 없게 된 키예요", "calls=3");

            // 다시 켬: 저장된 확인이 맞으면 묻기 전에 열려 있다 · 서버에 못 닿아도 열린 채
            server.Down = true;
            Open();
            Step("reopen-peek", () => { }, "locked=False", "page=dungeon", "calls=3");
            Step("reopen-offline", () => Wait(window!.CheckKeyAsync()), "locked=False", "calls=4");
            Step("offline-notice", () => window!.Press("settings"), "notice=[키 서버에 닿지 못해서");

            // 다시 켬: 서버가 이 키를 끊었다 → 매크로가 안 돌고 있으면 키 화면으로
            server.Down = false;
            server.Refuse[good] = Denial.Expired;
            Open();
            Step("reopen-refused", () => Wait(window!.CheckKeyAsync()), "locked=True", "page=key", "msg=[저장된 키(끝 " + good[^5..] + ")는 기한이 지난 키예요", "retry=True", "calls=5");
            Step("start-refused", () => window!.ClickStart(), "running=False", "page=key");

            // 다시 켬: 거절된 뒤에는 저장된 확인이 지워져서 처음부터 잠겨 있다 (묻는 동안은 「확인하고 있어요」)
            Open();
            Step("reopen-after-refusal", () => { }, "locked=True", "heading=[키를 확인하고 있어요]", "go=False", "calls=5");
            server.Refuse.Remove(good);
            Step("retry-ok", () => Wait(window!.CheckKeyAsync()), "locked=False", "page=dungeon", "calls=6");

            // 쓰는 중에 끊김 (6시간마다 다시 묻기): 매크로가 안 돌면 바로 키 화면
            string tail = "msg=[저장된 키(끝 " + good[^5..] + ")는 ";
            server.Refuse[good] = Denial.Revoked;
            Step("refresh-refused-idle", () => Wait(window!.RefreshKeyNowAsync()), "locked=True", "page=key", tail + "쓸 수 없게 된 키예요", "retry=True", "calls=7");
            server.Refuse.Remove(good);
            Step("retry-ok-2", () => Wait(window!.CheckKeyAsync()), "locked=False", "page=dungeon", "calls=8");

            // 매크로가 도는 중에 끊김: 끊지 않고 알림만 · 멈추면 그때 키 화면
            Step("start", () => window!.ClickStart(), "running=True", "locked=False");
            server.Refuse[good] = Denial.Revoked;
            Step("refresh-refused-running", () => Wait(window!.RefreshKeyNowAsync()), "locked=False", "running=True", "notice=[이 키가 끊겼어요", "calls=9");
            Step("stopped-locks", () => { window!.ClickStart(); Pump(TimeSpan.FromSeconds(5), () => window.Locked); }, "running=False", "locked=True", "page=key", tail + "쓸 수 없게 된 키예요", "retry=True", "calls=9");

            // 다시 켬 · 저장된 확인으로 바로 열린 사이에 매크로를 켰고, 켤 때 물은 답이 거절: 다음 다시 묻기가 그 알림을 지우지 않는다
            server.Refuse.Remove(good);
            Step("retry-ok-3", () => Wait(window!.CheckKeyAsync()), "locked=False", "calls=10");
            Open();
            Step("reopen-peek-2", () => { }, "locked=False", "page=dungeon", "calls=10");
            Step("start-before-check", () => window!.ClickStart(), "running=True");
            server.Refuse[good] = Denial.Expired;
            Step("check-refused-running", () => Wait(window!.CheckKeyAsync()), "locked=False", "running=True", "notice=[이 키의 기한이 지났어요", "calls=11");
            Step("refresh-keeps-notice", () => Wait(window!.RefreshKeyNowAsync()), "locked=False", "notice=[이 키의 기한이 지났어요", "calls=11");
            Step("stop-locks", () => { window!.ClickStart(); Pump(TimeSpan.FromSeconds(5), () => window.Locked); }, "locked=True", "running=False", tail + "기한이 지난 키예요");
            Step("start-after-lock", () => window!.ClickStart(), "running=False", "page=key");
        }
        finally
        {
            host?.Stop();
            window?.Close();
            try { Directory.Delete(temp, recursive: true); } catch (IOException) { }
        }
        Say(failed == 0 ? "result ok" : $"result failed {failed}");
        return failed == 0 ? 0 : 1;
    }

#if SXS_TEST_HOST
    /// <summary>
    /// CI 의 진짜 키보드 점검(tests/Sxs.BarCheck)이 띄우는 창: 진짜 창 · 진짜 채팅(한글 입력칸 · 엔터로 보내기)인데
    /// 키는 가짜 키 서버로 열고 매크로는 가짜다 (게임에 누르기를 안 보낸다).
    /// <c>-p:SxsTestHost=true</c> 로 만든 판에만 있다 — 내보내는 판에는 이 길이 없어서 키 없이 열 수 없다.
    /// </summary>
    private static int KeyedDemo()
    {
        var app = Program.CreateApp();
        using var server = new DemoKeyServer();
        var gate = new LicenseGate(new LicenseFile(KeyRuntime.LicenseFile), server, server.Trust, KeyDemo.Device, AppInfo.Version, "win");
        var opened = gate.EnterAsync(KeyCode.Format(KeyCode.New())).GetAwaiter().GetResult();
        if (!opened.IsOpen)
        {
            Say("FAIL 가짜 키로 못 열었어요: " + opened.Access);
            return 1;
        }
        var store = new SettingsStore(AppPaths.SettingsFile);
        var files = GameFiles.Load();
        using var chat = new WindowsChat();
        var window = new MainWindow(store, store.Load(), new UpdateFlow(new NoUpdater()), DemoHost("idle", files, new ManualResetEventSlim()), files,
            new PeopleStore(AppPaths.PeopleDir), animate: true, chat: chat, gate: gate);
        return app.Run(window);
    }
#endif

    private static int ClickBlack()
    {
        var temp = Path.Combine(Path.GetTempPath(), "sxs-click-" + Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(Path.Combine(temp, "settings.json"));
        var settings = new AppSettings { LastRunVersion = AppInfo.Version, CheckUpdatesOnStart = false };
        var now = DemoNow;
        MainWindow.Clock = () => now;
        MainWindow.AskEmulator = false;
        Program.CreateApp();
        var files = GameFiles.Load();
        using var hold = new ManualResetEventSlim();
        using var hwHold = new ManualResetEventSlim();
        using var gaHold = new ManualResetEventSlim();
        var host = DemoHost("running", files, hold, hwHold: hwHold, gaHold: gaHold);
        var flow = new UpdateFlow(new NoUpdater()) { IsBusy = () => host.Running };
        var people = DemoPeople(Path.Combine(temp, "people"));
        var site = new DemoGather { Hold = new() };
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());      // 기다린 뒤의 일이 창 스레드로 오게 (창을 안 돌리므로)
        var window = new MainWindow(store, settings, flow, host, files, people, animate: false, gather: new GatherSource(new GatherStore(Path.Combine(temp, "gather"), site)));
        var source = new NoSource();
        int failed = 0;

        void Step(string what, Action act, params string[] want)
        {
            act();
            Pump(TimeSpan.FromMilliseconds(150), () => false);
            string now = window.DescribeBlack();
            var missing = want.Where(w => !now.Contains(w, StringComparison.Ordinal)).ToList();
            if (missing.Count > 0) failed++;
            Say($"{(missing.Count > 0 ? "FAIL " : "")}{what}: {now}" + (missing.Count > 0 ? " · 기대: " + string.Join(" · ", missing) : ""));
        }
        void PressPerson(bool seen, string title, string button, bool enabled = true)
        {
            var b = window.PersonButton(seen, title);
            string got = b is null ? "없음" : $"{b.Content} {(b.IsEnabled ? "켜짐" : "꺼짐")}";
            string want = $"{button} {(enabled ? "켜짐" : "꺼짐")}";
            if (got != want) { failed++; Say($"FAIL {title} 단추: {got} · 기대: {want}"); return; }
            if (enabled) b!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }

        try
        {
            Pump(TimeSpan.FromMilliseconds(300), () => false);
            Step("start", () => { }, "page=dungeon", "row=3명", "rowEnabled=True", "settingsLocked=" + (files.Data is not null));
            Step("open", () => window.Press("black"), "page=black", "back=True", "title=블랙리스트", "blocked=3명", "rows=3", "seen=9");
            Step("add-same", () => { window.TypeName("호떡"); window.Press("add"); }, "blocked=3명", "msg=[「호떡」 님은 이미 있어요]");
            Step("add-empty", () => { window.TypeName("  "); window.Press("add"); }, "blocked=3명", "msg=[이름을 적어 주세요]");
            Step("enter", () => { window.TypeName("식혜"); window.PressKey(Key.Enter, inNameBox: true, source); }, "blocked=4명", "rows=4", "name=[]", "msg=[「식혜」 님을 넣었어요]");
            PressPerson(seen: true, "식혜", "차단됨", enabled: false);         // 이름이 같으면 「차단됨」
            PressPerson(seen: true, "유자차", "차단");
            Step("block", () => { }, "blocked=5명", "rows=5");
            PressPerson(seen: true, "유자차", "차단됨", enabled: false);
            PressPerson(seen: false, "호떡", "빼기");
            Step("remove", () => { }, "blocked=4명", "rows=4");
            Step("back", () => window.Press("back"), "page=dungeon", "back=False", "title=던전", "row=4명");
            Step("reopen", () => window.Press("black"), "page=black");
            Step("esc", () => window.PressKey(Key.Escape, inNameBox: false, source), "page=dungeon", "back=False");
            Step("reopen", () => window.Press("black"), "page=black");
            Step("menu-settings", () => window.Press("settings"), "page=settings", "back=False");
            Step("menu-dungeon", () => window.Press("dungeon"), "page=dungeon");
            Step("reopen", () => window.Press("black"), "page=black");
            Step("menu-dungeon-again", () => window.Press("dungeon"), "page=dungeon", "back=False");

            // 일일 숙제: 단계 → 기본 횟수 · 합계 / 손으로 고치면 「직접」 · 되돌리면 그 단계 / 등급 / 길드 끔 / 끝에서 더 안 늘어남 / 저장 (도는 중에도 바꿀 수 있음 — 게임은 안 누름)
            void Hw(string what, string press, params string[] want)
            {
                if (press.Length > 0) window.Press("hw:" + press);
                Pump(TimeSpan.FromMilliseconds(100), () => false);
                string now = window.DescribeHomework();
                var missing = want.Where(w => !now.Contains(w, StringComparison.Ordinal)).ToList();
                if (missing.Count > 0) failed++;
                Say($"{(missing.Count > 0 ? "FAIL " : "")}{what}: {now}" + (missing.Count > 0 ? " · 기대: " + string.Join(" · ", missing) : ""));
            }
            if (files.Homework is not null)
            {
                Step("reopen", () => window.Press("black"), "page=black");
                Step("menu-homework", () => window.Press("homework"), "page=homework", "back=False", "title=일일 숙제");
                Hw("hw-start", "", "tier=free", "counts=2/2/2/2/2/2/3/0", "total=825", "opt=guild_tool:gold", "guild=True", "dim=0", "freeDim=0", "head=[오늘 0/17 했어요 · 무과금 · 하루 825 루나]",
                    "todo=0/17", "ticks=[]", "noTick=[guild_tool]", "left=[하루 825 루나 · 남은 것 825 루나]", "free=[0/10 했어요]",
                    ",arena_ticket:False,guild_donate:False", "card=blocked", "go=시작하기:False", "cardSub=[던전 매크로가 멈춘 뒤에 할 수 있어요]",
                    "picks=[realm_iron:off:can:시험 중 · 120 루나|realm_gold:off:can:시험 중 · 120 루나|realm_monster:off:can:시험 중 · 120 루나|realm_sand:off:can:시험 중 · 120 루나|dungeon_extra:off:can:시험 중 · 250 루나|arena_ticket:off:can:25 루나|guild_donate:off:can:시험 중 · 70 루나]", "all=none:can:0/7", "cardTitle=[할 숙제를 골라 주세요]");
                Hw("hw-mid", "tier:mid", "tier=mid", "counts=4/2/4/4/2/3/3/1", "total=1,895", "opt=guild_tool:top", "sides=[4/2/4/4 · 1,080 루나|250 루나|45 루나|520 루나]", "head=[오늘 0/18 했어요 · 중과금 · 하루 1,895 루나]", "noTick=[]");
                Hw("hw-plus", "plus:arena_ticket", "tier=custom", "total=1,925", "head=[오늘 0/18 했어요 · 직접 고름 · 하루 1,925 루나]");
                Hw("hw-minus", "minus:arena_ticket", "tier=mid", "total=1,895");
                Hw("hw-option", "opt:guild_tool:gold", "tier=custom", "total=1,595", "opt=guild_tool:gold");
                Hw("hw-guild-off", "guild", "guild=False", "dim=2", "freeDim=1", "total=1,375", "|길드 없음]");
                Hw("hw-guild-locked-plus", "plus:guild_donate", "counts=4/2/4/4/2/3/3/1", "total=1,375");
                Hw("hw-max", "plus:dungeon_extra", "counts=4/2/4/4/2/3/3/1");
                // 대신 하기 고르기: 흐름이 있는 숙제는 다 고름 · 사 본 적 없는 것은 「시험 중」 · 던전이 도는 중엔 「시작하기」 를 못 누름
                Hw("hw-pick-trial", "pick:realm_iron", "picks=[realm_iron:on:can:시험 중 · 320 루나|realm_gold:off:can:시험 중 · 120 루나|realm_monster:off:can:시험 중 · 320 루나|realm_sand:off:can:시험 중 · 320 루나|dungeon_extra:off:can:시험 중 · 250 루나|arena_ticket:off:can:45 루나|guild_donate:off:can:길드 없음]", "all=some:can:1/7", "card=blocked", "go=시작하기:False", "cardTitle=[고른 숙제 1개 · 최대 320 루나]");
                Hw("hw-pickall", "pickall", "picks=[realm_iron:on:can:시험 중 · 320 루나|realm_gold:on:can:시험 중 · 120 루나|realm_monster:on:can:시험 중 · 320 루나|realm_sand:on:can:시험 중 · 320 루나|dungeon_extra:on:can:시험 중 · 250 루나|arena_ticket:on:can:45 루나|guild_donate:on:can:길드 없음]", "all=all:can:7/7",
                    "card=blocked", "go=시작하기:False", "cardTitle=[고른 숙제 6개 · 최대 1,375 루나]");
                Hw("hw-pickall-off", "pickall", ",arena_ticket:False,guild_donate:False", "all=none:can:0/7", "cardTitle=[할 숙제를 골라 주세요]");
                Hw("hw-auto-on", "pick:arena_ticket", ",arena_ticket:True,guild_donate:False", "all=some:can:1/7", "card=blocked", "go=시작하기:False", "cardTitle=[고른 숙제 1개 · 최대 45 루나]");
                Hw("hw-go-blocked", "go", "card=blocked", "cancel=False");

                // 할 일 목록: 체크 · 풀기 · 횟수를 올리면 풀림(내리면 다시) · 길드 없음 줄은 못 누름 · 체크한 숙제는 대신 하기에서 빠짐(고른 채로) · 08시가 지나면 다 풀림
                Hw("todo-tick", "tick:arena_ticket", "ticks=[arena_ticket]", "todo=1/15", "marks=[arena_ticket=했어요 · 16:20]", "head=[오늘 1/15 했어요 · 직접 고름",
                    "left=[하루 1,375 루나 · 남은 것 1,330 루나]");
                Hw("todo-tick-free", "tick:bed_cart", "ticks=[arena_ticket,bed_cart]", "todo=2/15", "free=[1/9 했어요]");
                Hw("todo-guild-locked", "tick:guild_donate", "ticks=[arena_ticket,bed_cart]", "noTick=[guild_donate,guild_tool,guild_raid]");
                Hw("todo-auto-skips", "", "card=blocked", "cardTitle=[고른 숙제를 오늘 다 했어요]", "|arena_ticket:on:can:했어요|", "all=some:can:1/7");
                Hw("todo-raise-unticks", "plus:arena_ticket", "ticks=[bed_cart]", "todo=1/15", "marks=[arena_ticket=3번째까지 했어요 · 16:20|bed_cart=했어요 · 16:20]",
                    "cardTitle=[고른 숙제 1개 · 최대 75 루나]", "|arena_ticket:on:can:75 루나|");
                Hw("todo-lower-reticks", "minus:arena_ticket", "ticks=[arena_ticket,bed_cart]", "todo=2/15");
                Hw("todo-untick", "tick:bed_cart", "ticks=[arena_ticket]", "todo=1/15", "marks=[arena_ticket=했어요 · 16:20]");
                string todayFile = Path.Combine(temp, HomeworkTodo.FileName);
                var savedToday = HomeworkTodo.Load(todayFile, now, files.Homework.ResetHour);
                bool todaySaved = savedToday.Ticks is [{ Id: "arena_ticket", UpTo: 3, Auto: false }] && !File.ReadAllText(Path.Combine(temp, "settings.json")).Contains("ticks", StringComparison.Ordinal);
                if (!todaySaved) failed++;
                Say($"{(todaySaved ? "" : "FAIL ")}saved today {savedToday.Day} {string.Join(",", savedToday.Ticks.Select(t => $"{t.Id}:{t.UpTo}"))}");
                now = new DateTime(2026, 12, 13, 7, 59, 0);
                window.CheckHomeworkDay();
                Hw("todo-before-reset", "", "ticks=[arena_ticket]");
                now = new DateTime(2026, 12, 13, 9, 10, 0);       // 다음 날 08시가 지났다 (창은 켜 둔 채) → 창의 시계가 스스로 풀 때까지 기다린다
                var waited = System.Diagnostics.Stopwatch.StartNew();
                Pump(TimeSpan.FromSeconds(40), () => window.DescribeHomework().Contains("ticks=[]", StringComparison.Ordinal));
                bool emptied = HomeworkTodo.Load(todayFile, now, files.Homework.ResetHour) is { Ticks.Count: 0 } && File.ReadAllText(todayFile).Contains("2026-12-13", StringComparison.Ordinal);
                if (!emptied) failed++;
                Say($"{(emptied ? "" : "FAIL ")}reset by itself after {waited.Elapsed.TotalSeconds:0}s");
                Hw("todo-after-reset", "", "ticks=[]", "todo=0/15", "marks=[]", "card=blocked", "cardTitle=[고른 숙제 1개 · 최대 45 루나]");
                var hw = store.Load().Homework;
                bool hwSaved = !hw.Guild && hw.Options?.GetValueOrDefault("guild_tool") == "gold" && hw.Counts?.GetValueOrDefault("realm_monster") == 4
                               && hw.AutoBuy is ["arena_ticket"];
                if (!hwSaved) failed++;
                Say($"{(hwSaved ? "" : "FAIL ")}saved homework tier={hw.Tier} guild={hw.Guild} tool={hw.Options?.GetValueOrDefault("guild_tool")} auto={string.Join(",", hw.AutoBuy ?? [])}");
                Step("menu-dungeon-from-homework", () => window.Press("dungeon"), "page=dungeon", "title=던전");
            }

            // 화면 지도: 도는 중엔 매크로가 본 화면 · 모으기 스위치는 잠김 · 블랙리스트를 연 채로 메뉴를 옮겨도 닫힘
            void Check(string what, string now, params string[] want)
            {
                var missing = want.Where(w => !now.Contains(w, StringComparison.Ordinal)).ToList();
                if (missing.Count > 0) failed++;
                Say($"{(missing.Count > 0 ? "FAIL " : "")}{what}: {now}" + (missing.Count > 0 ? " · 기대: " + string.Join(" · ", missing) : ""));
            }
            int screens = files.Atlas?.Screens.Count ?? 0;
            int zones = files.Atlas is { } atlas ? MapViews.Zones(atlas).Count : 0;
            Step("reopen", () => window.Press("black"), "page=black");
            Step("menu-map", () => window.Press("map"), "page=map", "back=False", "title=지도");
            // 채집 지도: 받는 중 → 못 받음 → 다시 받기 → 왕국 · 재료 · 구역 고르기 → 사이트가 안 돼도 받아 둔 지도
            var browsed = new List<Uri>();
            MainWindow.Browse = browsed.Add;
            foreach (var (what, press, want) in DemoGather.Script)
            {
                if (press.Length > 0 && !site.Become(press)) window.Press(press);
                Pump(TimeSpan.FromMilliseconds(150), () => false);
                Check(what, window.DescribeMapSite(), want);
            }
            bool gatherOk = browsed is [var to] && to == GatherMap.Page(21) && store.Load() is { GatherKingdom: 21, GatherOff: "gem,rare,legendary,refined" } && site.Asked.Count(a => a.StartsWith("gathermap", StringComparison.Ordinal)) == 3;
            if (!gatherOk) failed++;
            Say($"{(gatherOk ? "" : "FAIL ")}saved kingdom={store.Load().GatherKingdom} off={store.Load().GatherOff} browsed={string.Join(",", browsed)} asked={string.Join(",", site.Asked)}");
            // 계산기: 적기 · 잘못 적기 · 탭 · 달력
            var clock = MainWindow.Clock;
            MainWindow.Clock = () => DemoNow;
            Step("menu-calc", () => window.Press("calc"), "page=calc", "title=계산기");
            foreach (var (what, press, want) in CalcDemo.Script)
            {
                window.Press("calc:" + press);
                Pump(TimeSpan.FromMilliseconds(30), () => false);
                Check(what, window.DescribeCalc(), want);
            }
            window.Press("calc:site");
            bool calcOk = browsed[^1] == CalcViews.Page("star") && store.Load().Calc is { Tab: "star", Level: "95", PerHour: "5.2만", Goal: "110", Open: "2026-11-20", Character: "112", Boost: true };
            if (!calcOk) failed++;
            Say($"{(calcOk ? "" : "FAIL ")}saved calc={store.Load().Calc}");
            MainWindow.Clock = clock;
            Step("menu-map-again", () => window.Press("map"), "page=map", "title=지도");
            window.Press("map-screens");
            Pump(TimeSpan.FromMilliseconds(100), () => false);
            Check("map-running", window.DescribeMap(), "card=[매칭 기다리는 중]", $"sub=[{MapViews.DungeonScreen}]", "now= ", $"zones={zones} chips={screens}", $"count={screens}곳",
                "collect=False", "collectEnabled=False", "unknown=모은 화면 0장", "probe=False", "head=지금 게임 화면이 어디인지");
            window.Press("collect");
            Pump(TimeSpan.FromMilliseconds(100), () => false);
            Check("map-collect-locked", window.DescribeMap(), "collect=False");

            // 쓰는 에뮬레이터: 도는 중엔 잠김 (멈춘 뒤 바꾸기는 아래에서)
            Emu("emu-locked", "mumu", "emu=ld enabled=False", "name=LD플레이어 9", "folder=True", "dir=[LD플레이어 폴더: ");
            void Emu(string what, string pick, params string[] want)
            {
                window.Press("settings");
                window.Press("emu:" + pick);
                Pump(TimeSpan.FromMilliseconds(100), () => false);
                Check(what, window.DescribeEmulator(), want);
            }

            // 옛 판에서 가져오기: 도는 중엔 잠김 → 멈춘 뒤 지어낸 옛 폴더(설정 + 이름 둘 · 하나는 이미 있음)
            string old = Path.Combine(temp, "old-v5");
            Directory.CreateDirectory(old);
            var target = files.Data?.Dungeons.Skip(1).FirstOrDefault() ?? files.Data?.Dungeons.FirstOrDefault();
            var level = target?.Difficulties.FirstOrDefault();
            File.WriteAllText(Path.Combine(old, LegacySettings.FileName),
                $$$"""{"emulator":"mumu","dungeon":"{{{target?.Id}}}","difficulty":"{{{level?.Id}}}","partner":false,"breaks":false,"thumbs":true,"claim":false,"hours":0,"cycles":-1,"custom":"50","page":"dungeon","collect":false,"guild":true,"tier":"heavy","homework":{"realm_iron":6,"realm_gold":6,"realm_monster":6,"realm_sand":6,"dungeon_extra":2,"arena_ticket":5,"guild_donate":5,"guild_tool":1},"homeworkOpt":{"guild_tool":"top"}}""");
            var oldPeople = new PeopleStore(old);
            oldPeople.AddName("단팥죽", DateTime.Now);
            oldPeople.AddName("식혜", DateTime.Now);
            bool running = host.Running;
            Check("import-locked", window.DescribeImport(), running ? "import=False" : "import=True");
            if (running) Check("import-while-running", window.ImportFrom(old), "매크로가 도는 중에는 가져올 수 없어요");
            hold.Set();
            Pump(TimeSpan.FromSeconds(5), () => !host.Running);
            Pump(TimeSpan.FromMilliseconds(300), () => false);
            Check("import-unlocked", window.DescribeImport(), "import=True");

            // 멈춘 뒤의 화면 지도: 「멈췄어요」 · 스위치가 풀리고 누르면 저장 · 「지금 화면 확인」 답이면 그 조각에 색
            window.Press("map");
            Pump(TimeSpan.FromMilliseconds(150), () => false);
            Check("map-stopped", window.DescribeMap(), "card=[멈췄어요]", "now= ", "collectEnabled=True", "probe=True");
            window.Press("collect");
            Pump(TimeSpan.FromMilliseconds(100), () => false);
            Check("map-collect-on", window.DescribeMap(), "collect=True");
            bool collectSaved = store.Load().Dungeon.CollectUnknown;
            if (!collectSaved) failed++;
            Say($"{(collectSaved ? "" : "FAIL ")}saved collect={collectSaved}");
            if (files.Atlas?.Get("notice") is { } notice)
            {
                window.ShowMapPage("notice");
                Pump(TimeSpan.FromMilliseconds(100), () => false);
                Check("map-check-notice", window.DescribeMap(), $"card=[{notice.Name}]", $"sub=[{MapViews.ZoneText(notice)}]", "now=notice");
                window.ShowMapPage("no-such-screen");
                Pump(TimeSpan.FromMilliseconds(100), () => false);
                Check("map-check-gone", window.DescribeMap(), "now= ");
            }
            window.Press("dungeon");
            Pump(TimeSpan.FromMilliseconds(100), () => false);
            // 멈춘 뒤: MuMu · 블루스택 · 다시 LD — 왼쪽 판 이름 · LD 폴더 줄 · 안내 · 설정 파일까지
            Emu("emu-mumu", "mumu", "emu=mumu enabled=True", "name=MuMu", "folder=True", "dir=[MuMu 플레이어 폴더: 저절로 찾아요] auto=False", "foot=[MuMu");
            Kept("mumu");
            Emu("emu-bluestacks", "bluestacks", "emu=bluestacks", "name=블루스택", "folder=True", "dir=[블루스택 폴더: 저절로 찾아요] auto=False", "foot=[블루스택");
            Kept("bluestacks");
            // 폴더 고르기: 블루스택이 없는 폴더 → 안 바뀜 · 있는 폴더의 한 단계 위 → 맞춰서 저장 · 저절로 찾기로 되돌리기
            string fake = Path.Combine(temp, "BlueStacks_nxt");
            Directory.CreateDirectory(fake);
            Dir("emu-dir-wrong", fake, "dir=[블루스택 폴더: 저절로 찾아요] auto=False", "foot=[고른 폴더에 HD-Adb.exe 가 없어요");
            File.WriteAllText(Path.Combine(fake, "HD-Adb.exe"), "");
            Dir("emu-dir", temp, $"dir=[블루스택 폴더: {fake}] auto=True", "foot=[블루스택 설정");
            if (store.Load().Emulator.BlueStacksDir != fake) { failed++; Say("FAIL saved folder"); }
            Dir("emu-dir-auto", "", "dir=[블루스택 폴더: 저절로 찾아요] auto=False", "foot=[블루스택 설정");
            if (store.Load().Emulator.BlueStacksDir is not null) { failed++; Say("FAIL cleared folder"); }
            void Dir(string what, string dir, params string[] want)
            {
                window.Press("emudir:" + dir);
                Pump(TimeSpan.FromMilliseconds(100), () => false);
                Check(what, window.DescribeEmulator(), want);
            }
            Emu("emu-nox", "nox", "emu=nox", "name=녹스", "folder=True", "dir=[녹스 폴더: ", "foot=[녹스");
            Kept("nox");
            Emu("emu-ld", "ld", "emu=ld", "name=LD플레이어 9", "folder=True", "foot=[LD플레이어 9");
            Kept("ld");
            void Kept(string want)
            {
                string? now = store.Load().Emulator.Kind;
                if (now != want) failed++;
                Say($"{(now == want ? "" : "FAIL ")}saved emulator={now}");
            }
            window.Press("dungeon");
            window.ImportFrom(old);
            Check("import-emulator", window.DescribeEmulator(), "emu=mumu", "name=MuMu 플레이어 12", "folder=True");
            Kept("mumu");
            Pump(TimeSpan.FromMilliseconds(200), () => false);
            string label = target is null ? "" : $"{target.Name} · {level?.Name}";
            Check("import-collect", window.DescribeMap(), "collect=False");     // 옛 판 collect:false 가 방금 켠 스위치를 끔
            Check("import", window.DescribeImport(), $"dungeon={label}", "hours=0", "cycles=x50", "breaks=False", "thumbs=True", "partner=False", "claim=False",
                $"head=일일 던전 · {label}", $"foot=[설정을 가져왔어요 ({label}{(files.Homework is null ? "" : " · 일일 숙제 핵과금")})", "에뮬레이터도 바꿨어요 (MuMu 플레이어)", "블랙리스트 1명을 가져왔어요 (1명은 이미 있어요)", "옛 폴더는 그대로 뒀어요.]");
            var saved = store.Load().Dungeon;
            bool kept = saved.DungeonId == target?.Id && saved.MaxCycles == 50 && saved.MaxHours == 0 && !saved.Breaks && !saved.Partner;
            if (!kept) failed++;
            Say($"{(kept ? "" : "FAIL ")}saved dungeon={saved.DungeonId} difficulty={saved.DifficultyId} cycles={saved.MaxCycles} hours={saved.MaxHours}");
            if (files.Homework is not null) Hw("import-homework", "", "tier=heavy", "counts=6/6/6/6/2/5/5/1", "total=3,665", "guild=True", "opt=guild_tool:top", "dim=0");
            Check("import-empty-folder", window.ImportFrom(Path.Combine(temp, "nothing")), "blacklist.json 이 없어요");

            // 대신 하기 (던전이 멈춘 뒤 · 옛 판 가져오기는 고른 것을 그대로 둠 · 사기는 가짜)
            if (files.Homework is not null)
            {
                window.Press("homework");
                Pump(TimeSpan.FromMilliseconds(100), () => false);
                Hw("auto-ready", "", ",arena_ticket:True,guild_donate:False", "card=ready", "cardTitle=[고른 숙제 1개 · 최대 115 루나]", "go=시작하기:True", "cancel=False", "results=0", "locked=False");
                // 전체 선택 → 확인 글: 루나가 맨 앞 · 시험 중이라고 알림 → 다 풂 → 결투장만 → 확인 글에는 결투장만
                Hw("auto-pickall-on", "pickall", "picks=[realm_iron:on:can:시험 중 · 620 루나|realm_gold:on:can:시험 중 · 620 루나|realm_monster:on:can:시험 중 · 620 루나|realm_sand:on:can:시험 중 · 620 루나|dungeon_extra:on:can:시험 중 · 250 루나|arena_ticket:on:can:115 루나|guild_donate:on:can:시험 중 · 370 루나]", "card=ready", "all=all:can:7/7", "cardTitle=[고른 숙제 7개 · 최대 3,215 루나]");
                Hw("auto-confirm-trial", "go", "card=confirm", "cardSub=[최대 3,215 루나 · ", " · 시험 중인 숙제가 있으니 지켜봐 주세요]");
                Hw("auto-pickall-off", "pickall", ",arena_ticket:False,guild_donate:False", "card=none", "go=시작하기:False", "all=none:can:0/7");
                Hw("auto-pick-arena", "pick:arena_ticket", ",arena_ticket:True,guild_donate:False", "card=ready", "all=some:can:1/7");
                Hw("auto-confirm", "go", "card=confirm", "cardTitle=[정말 살까요?]", "go=사기 시작:True", "cancel=True", "pill=확인",
                    "cardSub=[최대 115 루나 · 결투장 입장권 구매 5번째까지 · 사는 동안 게임 화면을 건드리지 말아 주세요]");
                Hw("auto-pick-closes", "pick:arena_ticket", "card=none", "cancel=False");       // 고르기를 바꾸면 확인은 닫힘
                Hw("auto-pick-back", "pick:arena_ticket", "card=ready", ",arena_ticket:True,guild_donate:False");
                Hw("auto-cancel", "cancel", "card=ready", "cancel=False");
                Hw("auto-confirm-again", "go", "card=confirm");
                Hw("auto-edit-closes", "minus:arena_ticket", "card=ready", "cardTitle=[고른 숙제 1개 · 최대 75 루나]");     // 고치면 확인은 닫힘
                Hw("auto-confirm-esc", "go", "card=confirm");
                window.PressKey(Key.Escape, inNameBox: false, source);
                Hw("auto-esc", "", "card=ready", "cancel=False");
                Hw("auto-confirm-start", "go", "card=confirm");
                window.Press("hw:go");      // 사기 시작
                Pump(TimeSpan.FromSeconds(3), () => host.Snapshot().TotalLines >= 2);
                Pump(TimeSpan.FromMilliseconds(150), () => false);
                Hw("auto-running", "", "card=running", "pill=사는 중", "go=멈추기:True", "locked=True", "cardSub=[결투장 입장권 구매 · 구매 창을 열었어요 (1/8 · 다음 15 루나)]");
                Hw("auto-locked-switch", "pick:arena_ticket", ",arena_ticket:True,guild_donate:False", "picks=[realm_iron:off:no:시험 중 · 620 루나|realm_gold:off:no:시험 중 · 620 루나|realm_monster:off:no:시험 중 · 620 루나|realm_sand:off:no:시험 중 · 620 루나|dungeon_extra:off:no:시험 중 · 250 루나|arena_ticket:on:no:75 루나|guild_donate:off:no:시험 중 · 370 루나]", "all=some:no:1/7");      // 사는 동안엔 못 바꿈
                Hw("auto-locked-all", "pickall", ",arena_ticket:True,guild_donate:False", "all=some:no:1/7");
                Check("update-waits", $"busy={flow.IsBusy()}", "busy=True");
                window.Press("dungeon");
                Pump(TimeSpan.FromMilliseconds(100), () => false);
                Check("dungeon-while-buying", window.Describe(), "button=멈추기", "pill=숙제 사는 중", "title=일일 숙제를 사는 중이에요");
                window.Press("homework");
                hwHold.Set();
                Pump(TimeSpan.FromSeconds(5), () => !host.Running);
                Pump(TimeSpan.FromMilliseconds(200), () => false);
                // 끝까지 산 숙제는 저절로 체크 (대신 산 것) → 더 살 것이 없어 단추는 꺼짐
                Hw("auto-done", "", "card=done", "pill=끝났어요", "cardTitle=[다 샀어요 · 35 루나 썼어요]", "results=1", "locked=False", "go=시작하기:False",
                    "ticks=[arena_ticket]", "marks=[arena_ticket=대신 샀어요 · 09:10]", "|arena_ticket:on:can:했어요|");
                window.Press("dungeon");
                Pump(TimeSpan.FromMilliseconds(100), () => false);
                Check("dungeon-after-buying", window.Describe(), "button=시작하기", "enabled=True", "pill=멈춰 있어요", "sub=", "cycles=");
                if (window.Describe().Contains("샀어요", StringComparison.Ordinal)) { failed++; Say("FAIL dungeon-after-buying: 던전 띠에 숙제 결과가 남음"); }
                window.Press("homework");
                Hw("auto-after-edit", "plus:arena_ticket", "card=ready", "results=1", "ticks=[]", "marks=[arena_ticket=4번째까지 대신 샀어요 · 09:10]");     // 고치면 제목은 다시 「고른 숙제」 · 아래 줄은 그대로 · 올린 만큼은 다시 삼

                // 08시 전에 시작해 08시를 넘겨 끝난 대신 사기: 산 것은 그 전날 숙제 → 새 날에는 체크하지 않고 체크는 다 풀림
                now = new DateTime(2026, 12, 14, 7, 58, 0);         // 아직 12-13 게임 날짜
                hwHold.Reset();
                Hw("auto-cross-confirm", "go", "card=confirm", "marks=[arena_ticket=4번째까지 대신 샀어요 · 09:10]");
                window.Press("hw:go");
                Pump(TimeSpan.FromSeconds(3), () => host.Running);
                Pump(TimeSpan.FromMilliseconds(150), () => false);
                now = new DateTime(2026, 12, 14, 8, 1, 0);          // 사는 동안 08시를 넘김
                hwHold.Set();
                Pump(TimeSpan.FromSeconds(5), () => !host.Running);
                Pump(TimeSpan.FromMilliseconds(200), () => false);
                Hw("auto-cross-reset", "", "card=done", "results=1", "ticks=[]", "marks=[]", "todo=0/18", "cardTitle=[다 샀어요 · 35 루나 썼어요]");
                bool crossSaved = HomeworkTodo.Load(Path.Combine(temp, HomeworkTodo.FileName), now, 8) is { Ticks.Count: 0 } crossDay && crossDay.Day == new DateOnly(2026, 12, 14);
                if (!crossSaved) failed++;
                Say($"{(crossSaved ? "" : "FAIL ")}cross-reset no tick on the new day");
                Hw("auto-off", "pick:arena_ticket", ",arena_ticket:False,guild_donate:False", "card=none", "go=시작하기:False", "cardTitle=[할 숙제를 골라 주세요]");
            }

            // 자동 채집 카드: 고른 자리 → 확인 → 캐는 중(던전 띠에도) → 결과 → 고른 것을 바꾸면 접힘
            foreach (var (what, press, want) in DemoGather.AutoScript)
            {
                string seen;
                if (press.StartsWith("page:", StringComparison.Ordinal))
                {
                    window.Press(press[5..]);
                    Pump(TimeSpan.FromMilliseconds(100), () => false);
                    seen = window.Describe();
                    window.Press("map");
                }
                else
                {
                    if (press == "wait:running")
                    {
                        gaHold.Reset();
                        window.Press("gather:auto");
                        Pump(TimeSpan.FromSeconds(3), () => host.Snapshot() is { Running: true, Kind: MacroKind.Gather, Lines: [.., var last] } && last.Contains("칸에 보여요", StringComparison.Ordinal));
                    }
                    else if (press == "wait:done")
                    {
                        gaHold.Set();
                        Pump(TimeSpan.FromSeconds(5), () => !host.Running);
                    }
                    else window.Press(press);
                    Pump(TimeSpan.FromMilliseconds(150), () => false);
                    seen = window.DescribeMapSite();
                }
                Check(what, seen, want);
            }

            // 장부 자체가 그렇게 바뀌었나
            string names = string.Join(",", people.Black().Select(p => p.Name.Length > 0 ? p.Name : "(그림만)"));
            bool ledger = names == "꿀떡,(그림만),식혜,유자차,단팥죽";
            if (!ledger) failed++;
            Say($"{(ledger ? "" : "FAIL ")}ledger {names}");
            Say(failed == 0 ? "result ok" : $"result failed {failed}");
            return failed == 0 ? 0 : 1;
        }
        finally
        {
            hold.Set();
            hwHold.Set();
            gaHold.Set();
            host.Idle.Wait(TimeSpan.FromSeconds(5));
            window.Close();
            try { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); } catch (IOException) { }
        }
    }

    /// <summary>
    /// 화면에 안 뜨는 창의 계정 단추를 차례로 눌러 본다 (맥 판 --selftest 의 계정 차례와 같은 줄 · 같은 기대 · 설정은 임시 폴더).
    /// --click-black 과 따로 도는 까닭: 화면에 안 뜬 창끼리는 같은 이름의 고르기 단추 묶음(GroupName)을 나눠 쓴다
    /// (WPF 는 묶음을 「같은 화면 뿌리」 로 가르는데, 안 뜬 창은 뿌리가 없어서 다 한 묶음이 된다).
    /// 다른 창이 살아 있다가 다시 그리면 이 창의 고른 것이 풀리므로, 살아 있는 창을 하나씩만 두는 새 프로세스에서 돈다. 진짜 창(화면에 뜬 창)에는 없는 일이다.
    /// </summary>
    private static int ClickAccounts()
    {
        var temp = Path.Combine(Path.GetTempPath(), "sxs-click-acct-" + Guid.NewGuid().ToString("N"));
        MainWindow.AskEmulator = false;
        // 창을 만들었다 닫고 또 만든다 — 첫 창을 닫아도 앱이 끝나지 않게
        Program.CreateApp().ShutdownMode = ShutdownMode.OnExplicitShutdown;
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());      // 기다린 뒤의 일이 창 스레드로 오게 (창을 안 돌리므로)
        try
        {
            int failed = AccountChecks(GameFiles.Load(), temp);
            Say(failed == 0 ? "result ok" : $"result failed {failed}");
            return failed == 0 ? 0 : 1;
        }
        finally
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); } catch (IOException) { }
        }
    }

    /// <summary>
    /// 계정: 더하기 · 이름 · 서버가 열린 날 · 단계 · 바꾸기(왼쪽 메뉴 · 설정의 줄) · 지우기 · 도는 중 잠금.
    /// 계정을 바꾸면 던전 · 일일 숙제 · 계산기가 그 계정 것으로 바뀌고, 오늘 한 숙제는 계정마다 다른 파일에 적히는지 본다. 이름 · 날짜는 지어낸 것.
    /// </summary>
    private static int AccountChecks(GameFiles files, string temp)
    {
        int failed = 0;
        MainWindow.Clock = () => DemoNow;
        var store = new SettingsStore(Path.Combine(temp, "settings.json"));
        using var idle = new ManualResetEventSlim();
        var window = new MainWindow(store, new AppSettings { LastRunVersion = AppInfo.Version, CheckUpdatesOnStart = false }, new UpdateFlow(new NoUpdater()),
            DemoHost("idle", files, idle), files, DemoPeople(Path.Combine(temp, "people")), animate: false);
        void Look(string what, string press, Func<string> describe, params string[] want)
        {
            // 사람은 한 번에 하나씩 누른다 (맥 판과 같은 차례 · 같은 기대)
            foreach (string one in press.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                window.Press(one);
                Pump(TimeSpan.FromMilliseconds(40), () => false);
            }
            Pump(TimeSpan.FromMilliseconds(100), () => false);
            string now = describe();
            var missing = want.Where(w => !now.Contains(w, StringComparison.Ordinal)).ToList();
            if (missing.Count > 0) failed++;
            Say($"{(missing.Count > 0 ? "FAIL " : "")}acct {what}: {now}" + (missing.Count > 0 ? " · 기대: " + string.Join(" · ", missing) : ""));
        }
        void Check(string what, bool ok, string now)
        {
            if (!ok) failed++;
            Say($"{(ok ? "" : "FAIL ")}acct {what}: {now}");
        }
        string Today(string id) => AccountFiles.Today(temp, id);
        string Ticks(string id) => File.Exists(Today(id)) ? string.Join(",", HomeworkTodo.Load(Today(id), DemoNow, 8).Ticks.Select(t => t.Id)) : "(없음)";
        try
        {
            // 계정을 안 만든 사람: 「기본 계정」 하나 · 왼쪽 메뉴에는 안 보이고 제목에도 이름을 안 붙인다
            Look("first", "", window.DescribeAccounts, "menu=False[", "rows=[기본 계정|서버가 열린 날 없음 · 무과금|쓰는 중]", "count=1개", "remove=-", "add=True", "head=[일일 던전", "saved=기본 계정//free/");
            Look("name", "settings,acct:name=본캐", window.DescribeAccounts, "rows=[본캐|", "name=[본캐] hint=[]", "saved=본캐/");
            Look("open", "acct:open=2026-10-05", window.DescribeAccounts, "본캐|10/5 열림 · 69일째 · 무과금|쓰는 중", "openHint=[2026년 10월 5일]", "saved=본캐/2026-10-05/");
            Look("open bad", "acct:open=모름", window.DescribeAccounts, "본캐|서버가 열린 날 없음 · 무과금|", "openHint=[날짜로 읽지 못했어요", "saved=본캐/모름/");
            Look("open again", "acct:open=2026-10-05", window.DescribeAccounts, "openHint=[2026년 10월 5일]");
            Look("tier", "acct:tier:light", window.DescribeAccounts, "· 소과금|쓰는 중", "tier=light", "saved=본캐/2026-10-05/light/");
            // 본캐에 적어 두는 것: 난이도 · 레벨 · 오늘 한 숙제
            Look("main fills", "dungeon,set:difficulty:normal,calc,calc:type:level=120,homework,hw:tick:bed_cart,settings", window.DescribeAccounts, "saved=본캐/2026-10-05/light/normal");
            Check("main today", Ticks(AccountBook.FirstId) == "bed_cart", Ticks(AccountBook.FirstId));

            // 더하기: 새 계정으로 바뀌고 · 설정 화면의 이름 칸으로 · 숙제와 계산기는 처음 값
            Look("add", "dungeon,acct:add", window.DescribeAccounts, "menu=True[본캐,계정 2*]", "rows=[본캐|10/5 열림 · 69일째 · 소과금|[이 계정으로] / 계정 2|서버가 열린 날 없음 · 무과금|쓰는 중]", "count=2개",
                "name=[계정 2]", "open=[] openHint=[]", "tier=free", "remove=지우기", "saved=계정 2//free/normal");
            Look("add page", "", window.DescribeBlack, "page=settings");
            Look("add homework", "homework", window.DescribeHomework, "tier=free", "ticks=[]", "head=[계정 2 · ");
            Look("add calc", "calc,calc:tab:exp", window.DescribeCalc, "saved=//1");
            Look("alt name", "settings,acct:name=부캐,acct:open=11-20,dungeon,set:difficulty:hard,homework,hw:tick:mail_vault,settings", window.DescribeAccounts,
                "menu=True[본캐,부캐*]", "부캐|11/20 열림 · 23일째 · 무과금|쓰는 중", "saved=부캐/11-20/free/hard");
            Check("alt today", Ticks("a2") == "mail_vault" && Ticks(AccountBook.FirstId) == "bed_cart", $"a2={Ticks("a2")} main={Ticks(AccountBook.FirstId)} file={Path.GetRelativePath(temp, Today("a2"))}");

            // 못 쓰는 이름: 까닭만 보이고 적어 둔 이름은 그대로 · 칸을 떠나면 되돌아온다
            Look("name taken", "acct:name=본캐", window.DescribeAccounts, "name=[본캐] hint=[같은 이름의 계정이 있어요]", "saved=부캐/");
            Look("name empty", "acct:name=  ", window.DescribeAccounts, "hint=[이름을 적어 주세요]", "saved=부캐/");
            Look("name back", "acct:blur", window.DescribeAccounts, "name=[부캐] hint=[]", "saved=부캐/");

            // 바꾸기: 왼쪽 메뉴 · 설정의 줄 — 던전 · 숙제 · 계산기가 통째로 그 계정 것으로
            Look("menu main", "acct:menu:0", window.DescribeAccounts, "menu=True[본캐*,부캐]", "본캐|10/5 열림 · 69일째 · 소과금|쓰는 중 / 부캐|11/20 열림 · 23일째 · 무과금|[이 계정으로]",
                "name=[본캐]", "open=[2026-10-05]", "tier=light", "saved=본캐/2026-10-05/light/normal");
            Look("main homework", "homework", window.DescribeHomework, "tier=light", "ticks=[bed_cart]", "head=[본캐 · ");
            Look("main calc", "calc", window.DescribeCalc, "saved=120/2026-10-05/1");
            Look("main dungeon", "dungeon", () => window.DescribeAccounts() + " " + window.DescribeDungeonPick(), "head=[본캐 · 일일 던전", "difficulty=normal");
            Look("same again", "acct:menu:0", window.DescribeAccounts, "menu=True[본캐*,부캐]", "saved=본캐/");
            Look("row alt", "settings,acct:row:1", window.DescribeAccounts, "menu=True[본캐,부캐*]", "name=[부캐]", "open=[11-20]", "tier=free", "saved=부캐/11-20/free/hard");
            Look("alt homework", "homework", window.DescribeHomework, "tier=free", "ticks=[mail_vault]", "head=[부캐 · ");
            Look("alt dungeon", "dungeon", window.DescribeDungeonPick, "difficulty=hard");

            // 계산기에서 적은 열린 날이 설정 화면에도 · 설정에서 적은 것이 계산기에도 (한 값)
            Look("calc to settings", "calc,calc:tab:server,calc:type:open=2026-10-20,settings", window.DescribeAccounts, "open=[2026-10-20]", "부캐|10/20 열림 · 54일째 · 무과금|쓰는 중");
            Look("settings to calc", "acct:open=2026-10-25,calc", () => window.DescribeCalc() + " box=" + window.CalcOpenText, "/2026-10-25/", "box=2026-10-25");
            // 일일 숙제에서 단계를 바꾸면 설정의 단계도
            Look("homework to settings", "homework,hw:tier:mid,settings", window.DescribeAccounts, "tier=mid", "· 중과금|쓰는 중");

            // 지우기: 한 번 누르면 묻고 · 기다리면 물러나고 · 두 번 누르면 지운다 (그 계정의 기록 파일도 · 다른 계정 것은 그대로)
            Look("remove ask", "acct:remove", window.DescribeAccounts, "remove=정말 지우기", "count=2개");
            Look("remove wait", "acct:forget", window.DescribeAccounts, "remove=지우기", "count=2개");
            Look("remove", "acct:remove,acct:remove", window.DescribeAccounts, "menu=False[", "rows=[본캐|10/5 열림 · 69일째 · 소과금|쓰는 중]", "count=1개", "remove=-", "name=[본캐]", "saved=본캐/2026-10-05/light/normal");
            Check("remove files", !Directory.Exists(AccountFiles.Dir(temp, "a2")) && Ticks(AccountBook.FirstId) == "bed_cart", $"a2={Directory.Exists(AccountFiles.Dir(temp, "a2"))} main={Ticks(AccountBook.FirstId)}");
            var saved = new SettingsStore(store.FilePath).Load();
            Check("remove saved", saved.Accounts!.Count == 1 && saved.AccountId == AccountBook.FirstId && saved.Calc.Level == "120", $"accounts={saved.Accounts!.Count} now={saved.AccountId} level={saved.Calc.Level}");

            // 지운 계정의 id 를 물려받아도 옛 기록을 잇지 않는다 · 여덟 개까지
            HomeworkTodo.Save(Today("a2"), new HomeworkToday(Ledger.GameDay(DemoNow, 8), [new HomeworkTick("stairs", DemoNow, 1, false)]));
            Look("add again", "acct:add,homework", window.DescribeHomework, "ticks=[]", "head=[계정 2 · ");
            Look("add many", "settings,acct:add,acct:add,acct:add,acct:add,acct:add,acct:add", window.DescribeAccounts, "count=8개", "add=False", "saved=계정 8/");
            Look("add full", "acct:add", window.DescribeAccounts, "count=8개", "addSub=[계정은 8개까지 둘 수 있어요]");
        }
        finally
        {
            idle.Set();
            window.Close();
        }

        // 매크로가 도는 동안: 바꾸기 · 더하기 · 이름 · 지우기가 다 잠긴다 · 멈추면 풀린다
        using var hold = new ManualResetEventSlim();
        var running = DemoHost("running", files, hold);
        var busy = new MainWindow(new SettingsStore(Path.Combine(temp, "busy", "settings.json")), DemoAccounts(new AppSettings { LastRunVersion = AppInfo.Version, CheckUpdatesOnStart = false }, files, DemoTwo),
            new UpdateFlow(new NoUpdater()), running, files, DemoPeople(Path.Combine(temp, "busy", "people")), animate: false);
        try
        {
            void Busy(string what, string press, params string[] want)
            {
                foreach (string one in press.Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    busy.Press(one);
                    Pump(TimeSpan.FromMilliseconds(40), () => false);
                }
                Pump(TimeSpan.FromMilliseconds(100), () => false);
                string now = busy.DescribeAccounts();
                var missing = want.Where(w => !now.Contains(w, StringComparison.Ordinal)).ToList();
                if (missing.Count > 0) failed++;
                Say($"{(missing.Count > 0 ? "FAIL " : "")}acct {what}: {now}" + (missing.Count > 0 ? " · 기대: " + string.Join(" · ", missing) : ""));
            }
            Busy("locked", "settings,acct:menu:1,acct:row:1,acct:add,acct:name=딴이름,acct:open=1-1,acct:tier:heavy,acct:remove,acct:remove", "menu=True[본캐*,부캐]", "부캐|11/20 열림 · 23일째 · 무과금|[잠김]", "count=2개",
                "name=[본캐]", "open=[2026-10-05]", "tier=light", "add=False", "addSub=[매크로가 도는 동안에는 계정을 바꿀 수 없어요]", "locked=True", "saved=본캐/2026-10-05/light/");
            hold.Set();
            Pump(TimeSpan.FromSeconds(5), () => !running.Running);
            Busy("unlocked", "", "add=True", "addSub=[키우는 계정마다 하나씩 등록해요]", "locked=False", "[이 계정으로]");
            Busy("then switch", "acct:menu:1", "menu=True[본캐,부캐*]", "saved=부캐/2026-11-20/free/");
        }
        finally
        {
            hold.Set();
            running.Idle.Wait(TimeSpan.FromSeconds(5));
            busy.Close();
        }
        return failed;
    }

    /// <summary>
    /// 일일 숙제 대신 사기를 **누르지 않고** 돌려 본다: 창과 같은 조립(Macros.Homework) · 진짜 손잡이 · 진짜 세션.
    /// 잠금 → 점검(900 x 1600) → 글자 읽기 → 자료 확인 뒤 지금 화면과 첫 숙제까지 갈 길만 적는다. 장부 · 설정 파일은 안 건드린다.
    /// </summary>
    private static int HomeworkLook(string[] args)
    {
        int seconds = int.TryParse(Value(args, "--seconds"), out var n) && n is >= 5 and <= 120 ? n : 30;
        var files = GameFiles.Load();
        if (files.Homework is null)
        {
            Say("homework-table missing " + files.HomeworkProblem);
            return 2;
        }
        var items = new List<BuyRequest>();
        foreach (var part in (Value(args, "--items") ?? "arena_ticket:1").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var kv = part.Split(':');
            if (kv.Length != 2 || !int.TryParse(kv[1], NumberStyles.None, CultureInfo.InvariantCulture, out int want) || files.Homework.Item(kv[0]) is null)
            {
                Say("bad --items " + part);
                return 2;
            }
            items.Add(new BuyRequest(kv[0], want));
        }
        var settings = new AppSettings { LastRunVersion = AppInfo.Version, CheckUpdatesOnStart = false, LdDir = Value(args, "--ld-dir") };
        var host = new MacroHost(homework: HomeworkSession.RunAsync) { OnLine = line => Say("line " + line) };
        host.StartHomework(hooks => Macros.Homework(files, settings, hooks, items, press: false));
        if (!host.Idle.Wait(TimeSpan.FromSeconds(seconds)))
        {
            host.Stop();
            host.Idle.Wait(TimeSpan.FromSeconds(10));
        }
        var s = host.Snapshot();
        Say($"result {s.Homework?.Result.ToString() ?? "none"}{(s.Problem.Length > 0 ? " problem=" + s.Problem : "")}");
        return s.Homework?.Result == HomeworkResult.Looked ? 0 : 1;
    }

    /// <summary>창 없이 키 누르기를 만들 때 쓰는 빈 입력 출처 (KeyEventArgs 가 출처를 요구한다).</summary>
    // ───── 채팅 ─────

    /// <summary>
    /// 이 PC 의 채팅 쪽 모습만 읽는다: 이전 버전 입력기 값 · 다시 시작 기다림 · 켜진 에뮬레이터 창 · 저장한 발송 버튼 자리의 지금 판단.
    /// 누르지 않고, 키보드 훅을 걸지 않고, 레지스트리 · 설정에 쓰지 않는다 (게임 화면 · 발송 버튼 둘레만 찍어서 비교하고 버린다).
    /// </summary>
    private static int ChatCheck()
    {
        var chat = new WindowsChat();
        Say("old-ime " + (chat.ReadOldIme() is { } on ? (on ? "on" : "off") : "unreadable"));
        Say($"boot {chat.BootTime:yyyy-MM-dd HH:mm:ss zzz} build {chat.WindowsBuild} checked-on {OldIme.CheckedOn(chat.WindowsBuild)}");
        var settings = new SettingsStore(AppPaths.SettingsFile).Load();
        Say($"settings {AppPaths.SettingsFile} enter-send {settings.Chat.EnterSend} spots [{string.Join(",", settings.Chat.Spots.Select(p => $"{p.Key}:v{p.Value.Version}:{p.Value.Width}x{p.Value.Height}@{p.Value.X:0.000},{p.Value.Y:0.000}"))}]");
        Say("restart-pending " + OldIme.RestartPending(settings.Chat.ImeChangedBoot, chat.BootTime, settings.Chat.ImeBefore, chat.ReadOldIme())
            + (settings.Chat.ImeChangedBoot is { } at ? $" (바꾼 때 부팅 {at:yyyy-MM-dd HH:mm:ss} · 그 전 값 {settings.Chat.ImeBefore?.ToString() ?? "모름"})" : ""));
        var windows = WindowsChat.EmulatorWindows();
        if (windows.Count == 0) Say("windows none");
        foreach (var (emu, _, box, host) in windows)
        {
            Say($"window {emu} {box.Left},{box.Top} {box.Width}x{box.Height} host " + (host is { } h ? $"{h.Left},{h.Top} {h.Width}x{h.Height}" : "none"));
            if (host is { } scanHost)
                Say("  scan " + (WindowsChat.ScanScreen(scanHost) is { } c ? $"{c.Left},{c.Top} {c.Width}x{c.Height} ({GameArea.AspectLabel((double)c.Width / c.Height)})" : "너무 어두움"));
            if (!settings.Chat.Spots.TryGetValue(emu, out var spot)) continue;
            if (host is { } hb && spot.Aspect > 0)
            {
                var fit = GameArea.Fit(hb, spot.Aspect);
                Say($"  screen {fit.Left},{fit.Top} {fit.Width}x{fit.Height} ({GameArea.AspectLabel(spot.Aspect)} · 지정 때 {spot.Width}x{spot.Height})");
            }
            var check = WindowsChat.Judge(spot, host);
            Say($"  judge {check.Verdict} diff {check.Diff:0.0} at {check.X},{check.Y} — 누르지 않음 · {check.Note(emu)}");
        }
        return 0;
    }

    /// <summary>입력기 스위치 쓰기 · 읽기 · 끄기를 시험 키에서만 해 보고 시험 키를 지운다 (진짜 값 자리는 안 건드림).</summary>
    private static int ChatImeTest()
    {
        var chat = new WindowsChat(@"Software\SxsHelperTest\Tsf3Override\{A028AE76-01B1-46C2-99C4-ACD9858AE02F}");
        int failed = 0;
        void Want(string what, bool? got, bool? want)
        {
            if (got != want) failed++;
            Say($"{(got != want ? "FAIL " : "")}{what}: {got?.ToString() ?? "null"}");
        }
        try
        {
            Want("start", chat.ReadOldIme(), false);
            chat.WriteOldIme(true);
            Want("after-on", chat.ReadOldIme(), true);
            chat.WriteOldIme(true);
            Want("after-on-again", chat.ReadOldIme(), true);
            chat.WriteOldIme(false);
            Want("after-off", chat.ReadOldIme(), false);
            chat.WriteOldIme(false);
            Want("after-off-again", chat.ReadOldIme(), false);
        }
        finally
        {
            chat.DeleteTestKey();
        }
        Want("cleaned", chat.ReadOldIme(), false);
        Say(failed == 0 ? "ok" : $"failed {failed}");
        return failed == 0 ? 0 : 1;
    }

    /// <summary>가짜 채팅으로 채팅 화면 단추를 눌러 본다: 입력기 켜기 → 다시 시작 안내 · 엔터 켜기 · 지정 · 최근 · 지우기 · 저장 · 다시 시작한 뒤.</summary>
    private static int ClickChat()
    {
        var temp = Path.Combine(Path.GetTempPath(), "sxs-click-chat-" + Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(Path.Combine(temp, "settings.json"));
        var settings = new AppSettings { LastRunVersion = AppInfo.Version, CheckUpdatesOnStart = false };
        MainWindow.Clock = () => DemoNow;
        MainWindow.AskEmulator = false;
        // 창을 여럿 만들었다 닫는다 — 첫 창을 닫아도 앱이 끝나지 않게
        Program.CreateApp().ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var files = GameFiles.Load();
        using var hold = new ManualResetEventSlim();
        var host = DemoHost("idle", files, hold);
        var flow = new UpdateFlow(new NoUpdater());
        var people = DemoPeople(Path.Combine(temp, "people"));
        var boot = new DateTimeOffset(DemoNow).AddHours(-5);
        var chat = new DemoChat(oldIme: false, boot);
        var window = new MainWindow(store, settings, flow, host, files, people, animate: false, chat: chat);
        int failed = 0;
        void Step(MainWindow w, string what, Action act, params string[] want)
        {
            act();
            Pump(TimeSpan.FromMilliseconds(120), () => false);
            string now = w.DescribeChat();
            var missing = want.Where(x => !now.Contains(x, StringComparison.Ordinal)).ToList();
            if (missing.Count > 0) failed++;
            Say($"{(missing.Count > 0 ? "FAIL " : "")}{what}: {now}" + (missing.Count > 0 ? " · 기대: " + string.Join(" · ", missing) : ""));
        }
        void Check(string what, bool ok, string detail)
        {
            if (!ok) failed++;
            Say($"{(ok ? "" : "FAIL ")}{what}: {detail}");
        }
        try
        {
            var at = new DateTimeOffset(DemoNow);
            Step(window, "open", () => window.Press("chat"), "ime=False", "restart=False", "enter=False", "spot=[아직 지정하지 않았어요]", "spotBtn=지정하기", "clear=False",
                "count=[보냄 0 · 안 누름 0]", "last=[꺼져 있어요]", "head=[한글 밀림 고치기 · 한글 입력칸 · 엔터로 채팅 보내기]");
            Step(window, "ime-on", () => window.Press("chat:ime"), "ime=True", "restart=True", "imeSub=[켰어요 · 다시 시작하면 적용돼요]");
            Check("ime-write", chat.Writes == 1 && chat.OldImeValue, $"writes={chat.Writes} value={chat.OldImeValue}");
            Step(window, "enter-on", () => window.Press("chat:enter"), "enter=True", "enterSub=[발송 버튼 자리를 먼저 지정해 주세요]", "last=[아직 엔터를 누르지 않았어요]");
            Check("hook-on", chat.EnterSendRunning, $"running={chat.EnterSendRunning}");
            Step(window, "pick", () => window.Press("chat:pick"), "spot=[블루스택 발송 버튼을 지정했어요 · 블루스택 · 16:9 화면]", "spotBtn=다시 지정", "clear=True",
                "enterSub=[켜져 있어요 · 에뮬레이터 창에서 엔터를 누르면 보내요]");
            Step(window, "sent", () => chat.Fire(SendVerdict.Press, at), "count=[보냄 1 · 안 누름 0]", "last=[16:20:00 · 보냈어요]");
            Step(window, "skipped", () => chat.Fire(SendVerdict.Different, at.AddSeconds(5)), "count=[보냄 1 · 안 누름 1]", "last=[16:20:05 · 채팅창이 안 열려 있어서 안 눌렀어요]");
            Step(window, "no-screen", () => chat.Fire(SendVerdict.NoScreen, at.AddSeconds(9)), "count=[보냄 1 · 안 누름 2]", "last=[16:20:09 · 게임 화면을 못 찾아서 안 눌렀어요]");
            var saved = new SettingsStore(store.FilePath).Load();
            Check("saved", saved.Chat.EnterSend && saved.Chat.Spots.ContainsKey(ChatEmulators.BlueStacks) && saved.Chat.ImeChangedBoot == boot && saved.Chat.ImeBefore == false,
                $"enter={saved.Chat.EnterSend} spots={string.Join(",", saved.Chat.Spots.Keys)} boot={saved.Chat.ImeChangedBoot:HH:mm:ss}");
            // 한글 입력칸: 켜기 → Alt+Enter → 쓰고 Enter → 게임으로 · 보내는 중에 또 누르면 다 보낸 뒤에 · Esc · 못 들어간 글은 되살림
            Step(window, "bar-key-before-on", () => chat.PressBarKey(), "bar=False", "barOpen=False", "barSub=[게임에서 한글이 안 써지거나 겹칠 때 켜요]");
            Step(window, "bar-on", () => window.Press("chat:bar"), "bar=True", "barSub=[켜져 있어요 · 게임 창에서 Alt + Enter 를 누르면 떠요]");
            Check("bar-key-on", chat.BarKeyRunning, $"running={chat.BarKeyRunning}");
            Step(window, "bar-problem", () => chat.BarProblem("Alt + Enter 를 다른 프로그램이 쓰고 있어요"), "barSub=[Alt + Enter 를 다른 프로그램이 쓰고 있어요]");
            Step(window, "bar-problem-gone", () => chat.BarProblem(""), "barSub=[켜져 있어요 · 게임 창에서 Alt + Enter 를 누르면 떠요]");
            Step(window, "bar-open", () => chat.PressBarKey(), "barOpen=True", "barText=[]");
            Step(window, "bar-empty", () => window.Press("chat:say:   "), "barOpen=False", "count=[보냄 1 · 안 누름 2]");
            Step(window, "bar-esc", () => { chat.PressBarKey(); Pump(TimeSpan.FromMilliseconds(60), () => false); window.Press("chat:esc"); }, "barOpen=False");
            Check("bar-nothing-sent", chat.Asked.All(x => x == "focus"), string.Join(",", chat.Asked));
            chat.Asked.Clear();
            Step(window, "bar-say", () => { chat.PressBarKey(); Pump(TimeSpan.FromMilliseconds(60), () => false); window.Press("chat:say: 안녕하세요 "); }, "barOpen=False");
            Check("bar-asked", string.Join(",", chat.Asked) == "copy:안녕하세요,focus,paste:자리있음", string.Join(",", chat.Asked));
            Step(window, "bar-while-sending", () => chat.PressBarKey(), "barOpen=False");
            Step(window, "bar-sent-then-open", () => chat.FinishSend(SendVerdict.Press, at.AddSeconds(12)), "count=[보냄 2 · 안 누름 2]", "last=[16:20:12 · 한글 입력칸에서 보냈어요]", "barOpen=True", "barText=[]");
            Step(window, "bar-not-landed", () => { window.Press("chat:say:다시 쓸 말"); chat.FinishSend(SendVerdict.NotFront, at.AddSeconds(15)); }, "count=[보냄 2 · 안 누름 3]", "last=[16:20:15 · 게임 창이 앞에 없어서 안 넣었어요]");
            Step(window, "bar-draft-back", () => chat.PressBarKey(), "barOpen=True", "barText=[다시 쓸 말]");
            Step(window, "bar-off", () => window.Press("chat:bar"), "bar=False", "barOpen=False");
            Check("bar-key-off", !chat.BarKeyRunning && !new SettingsStore(store.FilePath).Load().Chat.KoreanBar, $"running={chat.BarKeyRunning}");
            Step(window, "clear", () => window.Press("chat:clear"), "spot=[아직 지정하지 않았어요]", "clear=False", "spotBtn=지정하기", "enterSub=[발송 버튼 자리를 먼저 지정해 주세요]");
            Step(window, "enter-off", () => window.Press("chat:enter"), "enter=False", "enterSub=[게임 채팅에서 엔터를 누르면 발송 버튼을 대신 눌러요]");
            Check("hook-off", !chat.EnterSendRunning, $"running={chat.EnterSendRunning}");
            // 켰다가 다시 끄면 부팅 때 값(꺼짐)으로 돌아온 것 → 다시 시작할 일 없음
            Step(window, "ime-off", () => window.Press("chat:ime"), "ime=False", "restart=False", "imeSub=[블루스택에서 한글이 「안녀녕하」처럼 겹칠 때 켜요]");
            Step(window, "ime-on-again", () => window.Press("chat:ime"), "ime=True", "restart=True", "imeSub=[켰어요 · 다시 시작하면 적용돼요]");
            Step(window, "menu-settings", () => window.Press("settings"), "head=[계정 · 업데이트 · 에뮬레이터 · 저장 위치 · 옛 판에서 가져오기]");
            window.Close();

            // 다시 시작한 뒤: 부팅 시각이 바뀌면 안내가 사라진다 (설정은 그대로)
            var after = new DemoChat(oldIme: true, boot.AddHours(3));
            var window2 = new MainWindow(store, new SettingsStore(store.FilePath).Load(), flow, host, files, people, animate: false, chat: after);
            Step(window2, "after-restart", () => window2.Press("chat"), "ime=True", "restart=False", "imeSub=[켜져 있어요 · 블루스택 한글이 밀리지 않게]", "enter=False");
            window2.Close();

            // 지정 실패 · 입력기를 못 읽는 PC · 윈도우 10
            var bad = new DemoChat(oldIme: false, boot, build: 19045, pickError: "마우스가 게임 창 위에 없었어요 · 다시 해 주세요");
            var window3 = new MainWindow(new SettingsStore(Path.Combine(temp, "s3.json")), new AppSettings(), flow, host, files, people, animate: false, chat: bad);
            Step(window3, "pick-fail", () => { window3.Press("chat"); window3.Press("chat:pick"); }, "spot=[마우스가 게임 창 위에 없었어요 · 다시 해 주세요]", "clear=False", "윈도우 10 에서는 아직 확인해 보지 않았어요.]");
            window3.Close();
            // 0.9.0 에서 지정한 자리 (창 크기에 묶인 옛 꼴) → 다시 지정해 달라고
            var oldSpots = new AppSettings { Chat = new ChatSettings { Spots = new Dictionary<string, SendSpot> { [ChatEmulators.BlueStacks] = DemoChat.OldSpot } } };
            var window5 = new MainWindow(new SettingsStore(Path.Combine(temp, "s5.json")), oldSpots, flow, host, files, people, animate: false, chat: new DemoChat(oldIme: true, boot));
            Step(window5, "old-spot", () => window5.Press("chat"), "spot=[블루스택 · 다시 지정해 주세요]", "spotBtn=다시 지정", "clear=True");
            Step(window5, "old-spot-repick", () => window5.Press("chat:pick"), "spot=[블루스택 발송 버튼을 지정했어요 · 블루스택 · 16:9 화면]");
            window5.Close();
            var none = new MainWindow(new SettingsStore(Path.Combine(temp, "s4.json")), new AppSettings(), flow, host, files, people, animate: false);
            Step(none, "no-platform", () => none.Press("chat"), "imeEnabled=False", "imeSub=[이 PC에서는 입력기 설정을 읽지 못했어요]");
            Step(none, "no-platform-enter", () => none.Press("chat:enter"), "enter=False", "enterSub=[켜지 못했어요 · 이 창에서는 켤 수 없어요]");
            Step(none, "no-platform-bar", () => none.Press("chat:bar"), "bar=False", "barSub=[켜지 못했어요 · 이 창에서는 켤 수 없어요]");
            none.Close();
        }
        finally
        {
            hold.Set();
            try { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); } catch (IOException) { }
        }
        Say(failed == 0 ? "ok" : $"failed {failed}");
        return failed == 0 ? 0 : 1;
    }

    private sealed class NoSource : PresentationSource
    {
        private Visual? _root;
        public override Visual? RootVisual { get => _root; set => _root = value; }
        public override bool IsDisposed => false;
        protected override CompositionTarget? GetCompositionTargetCore() => null;
    }

    /// <summary>
    /// 그림용 장부: 지어낸 이름(먹을 것 이름)으로 최근 만난 사람 세 판 · 블랙리스트 셋.
    /// 이름 그림도 그 이름을 그려서 만든다 — 진짜 닉네임 · 진짜 이름 그림은 그림에 안 들어간다.
    /// </summary>
    private static PeopleStore DemoPeople(string dir)
    {
        var store = new PeopleStore(dir);
        var at = new DateTime(2026, 12, 11, 9, 40, 0, DateTimeKind.Local);
        string[][] rounds = [["유자차", "붕어빵", ""], ["호박죽", "군고구마", "꿀떡"], ["단팥빵", "식혜", "약과"]];     // "" = 글자를 못 읽은 사람
        for (int r = 0; r < rounds.Length; r++)
            store.AddSeen(rounds[r].Select((name, k) => new MetPerson(k, name, name.Length > 0 ? [name] : [], FakeSig(name.Length > 0 ? name : "떡볶이"))), at.AddMinutes(r * 4));
        var seen = store.Seen();
        store.AddFromSeen(seen.First(p => p.Read == "꿀떡"), at);
        store.AddFromSeen(seen.First(p => p.Read.Length == 0), at);
        store.AddName("호떡", at);
        return store;
    }

    /// <summary>글자를 그려서 이름 그림처럼 (흰 바탕 · 검은 점 · 둘레 2점) 만든다.</summary>
    private static NameSig FakeSig(string text)
    {
        const int W = 220, H = 40;
        var font = Application.Current?.TryFindResource("UiFont") as FontFamily ?? new FontFamily("Segoe UI");
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, W, H));
            var face = new Typeface(font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
            dc.DrawText(new FormattedText(text, CultureInfo.GetCultureInfo("ko-KR"), FlowDirection.LeftToRight, face, 17, Brushes.Black, 1.0), new Point(6, 8));
        }
        var bitmap = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var px = new byte[W * H * 4];
        bitmap.CopyPixels(px, W * 4, 0);
        int left = W, top = H, right = -1, bottom = -1;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                if (px[(y * W + x) * 4 + 1] < 128)
                {
                    left = Math.Min(left, x); right = Math.Max(right, x);
                    top = Math.Min(top, y); bottom = Math.Max(bottom, y);
                }
        if (right < 0) return new NameSig(1, 1, [false]);
        left = Math.Max(0, left - 2); top = Math.Max(0, top - 2);
        right = Math.Min(W - 1, right + 2); bottom = Math.Min(H - 1, bottom + 2);
        int w = right - left + 1, h = bottom - top + 1;
        var ink = new bool[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                ink[y * w + x] = px[((top + y) * W + left + x) * 4 + 1] < 128;
        return new NameSig(w, h, ink);
    }

    /// <summary>창 스레드의 줄 선 일을 돌린다 — 시간이 다 되거나 done 이 참이 될 때까지.</summary>
    private static void Pump(TimeSpan time, Func<bool> done)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        var until = DateTime.UtcNow + time;
        var timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(50),
        };
        timer.Tick += (_, _) => { if (done() || DateTime.UtcNow >= until) frame.Continue = false; };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    /// <summary>진짜 창 · 진짜 사이트 · 진짜 마우스로 채집 지도를 본다 (설정 · 받은 것은 임시 폴더).</summary>
    private static int MapCheck(string[] args)
    {
        var dir = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : null;
        if (dir is null) { Say("usage: --map-check <폴더>"); return 2; }
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(Path.GetTempPath(), "sxs-map-" + Guid.NewGuid().ToString("N"));
        MainWindow.AskEmulator = false;
        var app = Program.CreateApp();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        int code = 1;
        app.Startup += async (_, _) =>
        {
            try { code = await MapCheckAsync(temp, dir); }
            catch (Exception e) { Say($"error {e.GetType().Name}: {e.Message}"); }
            app.Shutdown();
        };
        app.Run();
        try { Directory.Delete(temp, recursive: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return code;
    }

    private static async Task<int> MapCheckAsync(string temp, string dir)
    {
        int failed = 0;
        void Check(string what, bool ok, string now)
        {
            if (!ok) failed++;
            Say($"{(ok ? "" : "FAIL ")}{what}: {now}");
        }
        async Task<bool> Until(Func<bool> done)
        {
            for (var until = DateTime.UtcNow.AddSeconds(30); DateTime.UtcNow < until; await Task.Delay(50)) if (done()) return true;
            return done();
        }
        var source = new GatherSource(new GatherStore(Path.Combine(temp, "gather"), new GatherWeb()));
        int icons = 0;
        source.IconArrived += _ => icons++;
        var settings = new AppSettings { LastRunVersion = AppInfo.Version, CheckUpdatesOnStart = false };
        // 매크로는 가짜 (키 없이 뜨는 창이라 진짜 누르기 길을 안 넘긴다) · 누르기도 안 보낸다
        var files = GameFiles.Load();
        var window = new MainWindow(new SettingsStore(Path.Combine(temp, "settings.json")), settings, new UpdateFlow(new NoUpdater()), DemoHost("idle", files, new ManualResetEventSlim()), files, new PeopleStore(Path.Combine(temp, "people")), animate: false,
            gather: source) { Topmost = true, WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0, LookOnly = true };
        window.Show();
        window.Activate();
        window.Press("map");
        await Until(() => source.State is GatherState.Ready or GatherState.Failed);
        if (source.Atlas is not { } atlas) { Say($"FAIL map {source.State}"); return 1; }
        var problems = GatherViews.Problems(atlas);
        Check("map", problems.Count == 0, $"{source.State} kingdoms={atlas.Kingdoms.Count} spots={atlas.Kingdoms.Sum(k => k.Layers.Sum(l => l.Spots.Count))} problems=[{string.Join(" · ", problems)}]");
        foreach (int id in new[] { 11, 14, 21 })
        {
            int want = icons + atlas.Kingdoms.First(k => k.Id == id).Layers.Count(l => l.Icon is not null && source.Icon(l.Icon) is null);
            window.Press("gather:kingdom:" + id);
            Check("icons", await Until(() => icons >= want), $"{icons}/{want}");
            await Task.Delay(300);
            int colors = Capture(window, Path.Combine(dir, $"gather-live-{id}.png"));
            Check("drawn", colors >= 12, $"{id} colors={colors}");
            Say(window.DescribeMapSite());
        }
        // 진짜 마우스: 휠로 크게 → 끌기 → 구역 누르기
        var slot = window.GatherOnScreen();
        int x = (int)(slot.X + slot.Width / 2), y = (int)(slot.Y + slot.Height / 2);
        async Task Mouse(int dx, int dy, uint flag, int data = 0)
        {
            SetCursorPos(x + dx, y + dy);
            await Task.Delay(60);
            if (flag != 0) mouse_event(flag, 0, 0, data, UIntPtr.Zero);
            await Task.Delay(120);
        }
        string before = window.DescribeBoard();
        await Mouse(0, 0, 0x0800, 120);
        await Mouse(0, 0, 0x0800, 240);
        string zoomed = window.DescribeBoard();
        Check("wheel", zoomed != before, $"{before} → {zoomed}");
        await Mouse(0, 0, 0x0002);
        await Mouse(30, 20, 0);
        await Mouse(90, 60, 0);
        await Mouse(90, 60, 0x0004);
        string dragged = window.DescribeBoard();
        Check("drag", dragged != zoomed && dragged.Split(' ')[..2].SequenceEqual(zoomed.Split(' ')[..2]), $"{zoomed} → {dragged}");       // 옮겨지기만 (크기 · 구역은 그대로)
        Capture(window, Path.Combine(dir, "gather-live-zoom.png"));
        // 채집 자리가 아닌 땅을 찾아 누른다
        string tapped = dragged;
        for (int i = 0; i < 12 && tapped == dragged; i++)
        {
            await Mouse(-120 + i * 23, -90 + i * 17, 0x0002);
            await Mouse(-120 + i * 23, -90 + i * 17, 0x0004);
            tapped = window.DescribeBoard();
        }
        Check("tap", !tapped.Contains("/-1 ", StringComparison.Ordinal), $"{dragged} → {tapped}");
        window.Press("gather:hover");
        await Task.Delay(200);
        Capture(window, Path.Combine(dir, "gather-live-area.png"));
        Say(window.DescribeMapSite());
        window.Close();
        Say(failed == 0 ? "result ok" : $"result {failed} failed");
        return failed == 0 ? 0 : 1;
    }

    /// <summary>화면에 보이는 창을 찍고, 지도 자리에 몇 가지 색이 있나 센다 (빈 칸으로 남은 것과 구별).</summary>
    private static int Capture(MainWindow window, string path)
    {
        var dpi = VisualTreeHelper.GetDpi(window);
        var slot = window.GatherOnScreen();
        int left = (int)(window.Left * dpi.DpiScaleX), top = (int)(window.Top * dpi.DpiScaleY);
        using var bitmap = new System.Drawing.Bitmap((int)(window.ActualWidth * dpi.DpiScaleX), (int)(window.ActualHeight * dpi.DpiScaleY));
        using (var g = System.Drawing.Graphics.FromImage(bitmap)) g.CopyFromScreen(left, top, 0, 0, bitmap.Size);
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        var colors = new HashSet<int>();
        for (int i = 0; i < 2500; i++)
            colors.Add(bitmap.GetPixel(Math.Clamp((int)(slot.X - left + slot.Width * (i % 50 + 0.5) / 50), 0, bitmap.Width - 1), Math.Clamp((int)(slot.Y - top + slot.Height * (i / 50 + 0.5) / 50), 0, bitmap.Height - 1)).ToArgb());
        return colors.Count;
    }

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, int data, UIntPtr extra);

    /// <summary>굵은 글씨가 실제로 어느 글꼴 파일에서 나오는지 (같이 든 Pretendard 가 쓰였는지 확인용).</summary>
    private static string FontOf(Window window)
    {
        var face = new Typeface(window.FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        return face.TryGetGlyphTypeface(out var glyph) ? Path.GetFileName(glyph.FontUri.LocalPath) : "?";
    }

    private static string? Value(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static void Say(string line)
    {
        if (_outFile is not null) File.AppendAllText(_outFile, line + Environment.NewLine);
        try
        {
            // 창 프로그램이라 콘솔이 없다. 명령 창에서 켰으면 그 창에 붙어서 적는다
            if (!_attached) { _attached = true; AttachConsole(-1); }
            Console.Out.WriteLine(line);
            Console.Out.Flush();
        }
        catch (IOException) { }
    }

    private static bool _attached;

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);
}
