using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Sxs.Core;
using Sxs.Core.Accounts;
using Sxs.Core.Calc;
using Sxs.Core.Emulators;
using Sxs.Core.Homework;
using Sxs.Core.Licensing;
using Sxs.Core.Maps;
using Sxs.Core.Mac;
using Sxs.Core.People;
using Sxs.Core.Run;
using Sxs.Core.Screens;
using Sxs.Core.Updates;
using Sxs.Licensing;
using Sxs.Core.Vision;

namespace Sxs.Desktop;

/// <summary>
/// 창을 화면에 띄우지 않고 하는 일 — 리눅스 · CI 에서도 된다 (Avalonia 의 창 없는 바탕 · 그리기는 진짜 Skia).
///   --version · --info            버전 · 같이 든 것이 다 있나
///   --render &lt;폴더&gt;            화면마다 폭 셋으로 그림 (지어낸 자료)
///   --selftest                    단추를 하나씩 눌러 보고 기대와 맞춰 봄 (에뮬레이터 · 인터넷 · 진짜 설정은 안 건드림)
///   --ocr &lt;png&gt;              맥 글자 읽기로 한 장 읽기
///   --self-update &lt;주소&gt;       그 릴리스 목록으로 업데이트를 끝까지 (받기 · 맞춰 보기 · 바꿔 끼우기 · 새 앱 켜기 — CI 가 사본으로)
///   --map-check &lt;폴더&gt;       채집 지도 자료를 **진짜 사이트**에서 받아 읽히는지 · 끌기와 휠이 먹는지 보고 왕국마다 그림을 남김 (창 없이)
///   --check-update [버전]          새 버전 확인을 진짜로 한 번 (인터넷 · 버전을 주면 그 버전을 쓰는 것처럼)
/// </summary>
internal static class Headless
{
    public static bool TryRun(string[] args, out int code)
    {
        code = 0;
        if (args.Length == 0) return false;
        try
        {
            switch (args[0])
            {
                case "--version": Say(AppInfo.Version); return true;
                case "--info": code = Info(); return true;
                case "--render": code = Render(args); return true;
                case "--selftest": code = SelfTest(); return true;
                case "--click-key": code = ClickKey(); return true;
                case "--ocr": code = Read(args); return true;
                case "--self-update": code = SelfUpdate(args); return true;
                case "--map-check": code = MapCheck(args); return true;
                case "--check-update": code = CheckUpdate(args.Length > 1 ? args[1] : AppInfo.Version); return true;
                default: return false;
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            code = 1;
            return true;
        }
    }

    private static void Say(string line) => Console.WriteLine(line);

    private static void Setup() =>
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();

    /// <summary>앱 묶음에 같이 든 것: 화면 자료 · 숙제 표 · 맥 일꾼.</summary>
    private static int Info()
    {
        var files = GameFiles.Load(AppInfo.DataDir);
        bool helper = File.Exists(AppInfo.HelperFile);
        Say($"version={AppInfo.Version}");
        Say($"bundle={AppInfo.BundlePath ?? "-"}");
        Say($"dungeons={files.Data?.Dungeons.Count ?? 0} screens={files.Atlas?.Screens.Count ?? 0} homework={files.Homework?.Paid.Count ?? 0} shop={files.Shop is not null}");
        Say($"helper={helper}");
        return files.Data is not null && files.Atlas is not null && files.Homework is not null && (helper || !OperatingSystem.IsMacOS()) ? 0 : 1;
    }

    /// <summary>진짜 사이트의 자료로 창(안 뜨는)을 열어 본다 (설정 · 받은 것은 임시 폴더).</summary>
    private static int MapCheck(string[] args)
    {
        if (args.Length < 2) { Say("usage: --map-check <폴더>"); return 2; }
        Directory.CreateDirectory(args[1]);
        Setup();
        string temp = Path.Combine(Path.GetTempPath(), "sxs-map-" + Guid.NewGuid().ToString("N"));
        MainWindow.AskEmulator = false;
        int failed = 0;
        void Check(string what, bool ok, string now)
        {
            if (!ok) failed++;
            Say($"{(ok ? "" : "FAIL ")}{what}: {now}");
        }
        try
        {
            var source = new GatherSource(new GatherStore(Path.Combine(temp, "gather"), new GatherWeb()));
            int icons = 0;
            source.IconArrived += _ => icons++;
            var settings = new AppSettings { LastRunVersion = AppInfo.Version, CheckUpdatesOnStart = false };
            var window = new MainWindow(new SettingsStore(Path.Combine(temp, "settings.json")), settings, new UpdateFlow(new DemoUpdater("start")), new MacroHost(),
                GameFiles.Load(AppInfo.DataDir), new PeopleStore(Path.Combine(temp, "people")), animate: false, chat: new NoChat(), gather: source) { Width = 1080, Height = 820 };
            window.Show();
            window.Press("map");
            Pump(TimeSpan.FromSeconds(30), () => source.State is GatherState.Ready or GatherState.Failed);
            if (source.Atlas is not { } atlas) { Say($"FAIL map {source.State}"); return 1; }
            Check("map", GatherViews.Problems(atlas) is [], $"{source.State} kingdoms={atlas.Kingdoms.Count} spots={atlas.Kingdoms.Sum(k => k.Layers.Sum(l => l.Spots.Count))} problems=[{string.Join(" · ", GatherViews.Problems(atlas))}]");
            foreach (var kingdom in atlas.Kingdoms)
            {
                int want = icons + kingdom.Layers.Count(l => l.Icon is not null && source.Icon(l.Icon) is null);
                window.Press("gather:kingdom:" + kingdom.Id);
                Pump(TimeSpan.FromSeconds(20), () => icons >= want);
                Check("icons", icons >= want, $"{icons}/{want}");
                Save(window, Path.Combine(args[1], $"gather-{kingdom.Id}.png"));
                Say(window.DescribeMapSite());
            }
            // 진짜 마우스 길로: 휠로 크게 → 끌기 → 구역 누르기
            var spot = window.GatherMiddle();
            string before = window.DescribeBoard();
            window.MouseWheel(spot, new Vector(0, 3));
            string zoomed = window.DescribeBoard();
            Check("wheel", zoomed != before, $"{before} → {zoomed}");
            window.MouseDown(spot, MouseButton.Left);
            window.MouseMove(spot + new Vector(60, 40));
            window.MouseMove(spot + new Vector(90, 60));
            window.MouseUp(spot + new Vector(90, 60), MouseButton.Left);
            string dragged = window.DescribeBoard();
            Check("drag", dragged != zoomed && dragged.Split(' ')[..2].SequenceEqual(zoomed.Split(' ')[..2]), $"{zoomed} → {dragged}");       // 옮겨지기만 (크기 · 구역은 그대로)
            Save(window, Path.Combine(args[1], "gather-zoom.png"));
            foreach (string press in new[] { "gather:kingdom:14", "gather:area:0", "gather:hover" }) window.Press(press);
            Save(window, Path.Combine(args[1], "gather-area.png"));
            window.Close();
        }
        finally { try { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); } catch (IOException) { } }
        Say(failed == 0 ? "result ok" : $"result {failed} failed");
        return failed == 0 ? 0 : 1;
    }

    private static void Save(MainWindow window, string path)
    {
        Pump(TimeSpan.FromMilliseconds(120), () => false);
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("그림을 못 뽑았어요");
        frame.Save(path);
    }

    private static int CheckUpdate(string current)
    {
        var offer = new ReleaseUpdater(current).CheckAsync(CancellationToken.None).GetAwaiter().GetResult();
        Say(offer is null ? $"{current}: 새 버전 없음" : $"{current}: {offer.Version} 나옴 · {offer.DownloadBytes} bytes");
        return 0;
    }

    /// <summary>창의 「지금 업데이트」 와 같은 길로 끝까지: 확인 → 받기 → 맞춰 보기 → 바꿔 끼우기 → 이 프로그램이 끝나면 새 앱이 켜진다.</summary>
    private static int SelfUpdate(string[] args)
    {
        if (args.Length < 2) { Say("usage: --self-update <릴리스 목록 주소>"); return 2; }
        var flow = new UpdateFlow(new HereUpdater(new ReleaseUpdater(api: args[1])));
        flow.CheckAsync(manual: true).GetAwaiter().GetResult();
        Say($"{flow.CurrentVersion}: {flow.Phase} {flow.Offer?.Version} replace={flow.CanReplace} {flow.Error}");
        if (flow.Phase != UpdatePhase.Offer || !flow.CanReplace) return 3;
        int last = -1;
        flow.Changed += () => { if (flow.Phase == UpdatePhase.Downloading && flow.Percent / 25 != last) Say($"{flow.Percent}%"); last = flow.Percent / 25; };
        flow.AcceptAsync().GetAwaiter().GetResult();
        Say($"{flow.Phase} {flow.Error}");
        return flow.Phase == UpdatePhase.Applying ? 0 : 1;
    }

    /// <summary>버전이 0.0.0 인 묶음(CI)도 업데이트해 볼 수 있게.</summary>
    private sealed class HereUpdater(IUpdater real) : IUpdater
    {
        public bool CanUpdate => true;
        public bool CanReplace => real.CanReplace;
        public string CurrentVersion => real.CurrentVersion;
        public Task<UpdateOffer?> CheckAsync(CancellationToken ct) => real.CheckAsync(ct);
        public Task DownloadAsync(Action<int> progress, CancellationToken ct) => real.DownloadAsync(progress, ct);
        public void ApplyAndRestart() => real.ApplyAndRestart();
    }

    private static int Read(string[] args)
    {
        if (args.Length < 2) { Say("usage: --ocr <png>"); return 2; }
        Setup();      // 그림을 푸는 부품(Skia)은 앱을 차려야 있다
        using var engine = new MacTextEngine(AppInfo.HelperFile);
        using var bitmap = WriteableBitmap.Decode(File.OpenRead(args[1]));
        var lines = engine.ReadLines(ToPicture(bitmap));
        foreach (var line in lines) Say($"{line.X},{line.Y}\t{line.Text}");
        if (engine.Problem.Length > 0) Say("problem=" + engine.Problem);
        return engine.Problem.Length == 0 ? 0 : 1;
    }

    private static Picture ToPicture(WriteableBitmap bitmap)
    {
        int w = bitmap.PixelSize.Width, h = bitmap.PixelSize.Height;
        var rgb = new byte[w * h * 3];
        using var buffer = bitmap.Lock();
        bool bgra = buffer.Format == PixelFormat.Bgra8888;
        var row = new byte[buffer.RowBytes];
        for (int y = 0; y < h; y++)
        {
            System.Runtime.InteropServices.Marshal.Copy(buffer.Address + y * buffer.RowBytes, row, 0, row.Length);
            for (int x = 0; x < w; x++)
                (rgb[(y * w + x) * 3], rgb[(y * w + x) * 3 + 1], rgb[(y * w + x) * 3 + 2]) = bgra ? (row[x * 4 + 2], row[x * 4 + 1], row[x * 4]) : (row[x * 4], row[x * 4 + 1], row[x * 4 + 2]);
        }
        return new Picture(w, h, rgb);
    }

    /// <summary>그림 하나의 모습.</summary>
    private sealed record Shot(string Name, string Page, string Macro = "idle", string Hw = "", string State = "start", string Ticks = "", string Emulator = "mumu", string MapScreen = "", string Gather = "", string Calc = "", MacChatState? Chat = null, string ChatProblem = "", string? Tier = null, bool? Emu = true, string Accounts = "", string Acct = "", string Key = "", string Typed = "", bool LastDungeon = false);

    private static readonly MacChatSpot AirSpot = new("BlueStacks Air", "BlueStacks Air · 16:9 화면", true);

    private static IEnumerable<Shot> Shots()
    {
        // 키 화면 · 설정 › 키 (서버 없이 지어낸 상태 · 실제 값 없음)
        yield return new("key", "key", Key: "none");
        yield return new("key-checking", "key", Key: "checking");
        yield return new("key-mistyped", "key", Key: "mistyped", Typed: "SXS-7KQ2M-ABCDE-1234");
        yield return new("key-revoked", "key", Key: "revoked");
        yield return new("key-devices", "key", Key: "devices");
        yield return new("key-unreachable", "key", Key: "unreachable");
        yield return new("settings-key", "settings", Key: "open");
        yield return new("settings-key-ending", "settings", Key: "ending");
        yield return new("settings-key-later", "settings", Key: "later");
        yield return new("dungeon", "dungeon");
        yield return new("dungeon-last", "dungeon", LastDungeon: true);
        yield return new("dungeon-running", "dungeon", "running");
        yield return new("dungeon-break", "dungeon", "break");
        yield return new("dungeon-off", "dungeon", "off", Emu: false);
        yield return new("dungeon-bluestacks", "dungeon", Emulator: "bluestacks", Emu: null);
        yield return new("black", "black");
        yield return new("homework", "homework", Ticks: "arena_ticket,bed_cart:auto", Hw: "ready", Tier: "mid");
        yield return new("homework-confirm", "homework", Hw: "confirm");
        yield return new("homework-running", "homework", Hw: "running");
        yield return new("gather", "gather");
        yield return new("gather-area", "gather", Gather: "gather:kingdom:14,gather:layer:refined,gather:area:0,gather:hover");
        yield return new("gather-one", "gather", Gather: "gather:kingdom:19,gather:layer:gem,gather:layer:rare,gather:layer:epic,gather:layer:refined");
        yield return new("gather-loading", "gather", Gather: "hold");
        yield return new("gather-failed", "gather", Gather: "down");
        yield return new("gather-auto-confirm", "gather", Gather: "gather:auto");
        yield return new("gather-auto-running", "gather", Gather: "auto-hold,gather:auto,gather:auto");
        yield return new("gather-auto-done", "gather", Gather: "gather:layer:refined,gather:auto,gather:auto");
        yield return new("gather-route", "gather", Gather: "gather:mode:route,gather:route:12:epic,gather:route:13:rare");
        yield return new("gather-route-none", "gather", Gather: "gather:mode:route,gather:route:11:legendary,gather:route:12:legendary,gather:route:13:legendary");
        yield return new("gather-route-confirm", "gather", Gather: "gather:mode:route,gather:auto");
        yield return new("gather-route-running", "gather", Gather: "auto-hold,gather:mode:route,gather:auto,gather:auto");
        yield return new("gather-route-hand", "gather", Gather: "auto-hold,by-hand,gather:mode:route,gather:auto,gather:auto");
        yield return new("gather-route-done", "gather", Gather: "gather:mode:route,gather:auto,gather:auto");
        yield return new("gather-route-lost", "gather", Gather: "by-lost,gather:mode:route,gather:auto,gather:auto");
        yield return new("map", "map", MapScreen: "notice");
        yield return new("calc-exp", "calc", Calc: CalcDemo.Exp);
        yield return new("calc-exp-empty", "calc", Calc: "tab:exp");
        yield return new("calc-exp-bad", "calc", Calc: "type:level=95,type:exp=99999999,type:rate=12000");
        yield return new("calc-server", "calc", Calc: CalcDemo.Server);
        yield return new("calc-server-empty", "calc", Calc: "tab:server");
        yield return new("calc-star", "calc", Calc: CalcDemo.Star);
        yield return new("calc-star-empty", "calc", Calc: "tab:star,season:calcstar=2");
        yield return new("chat-first", "chat", Chat: new());
        yield return new("chat-asked", "chat", Chat: new() { Asked = true, EnterSend = true });
        yield return new("chat-on", "chat", Chat: new() { Accessibility = true, Screen = true, EnterSend = true, KoreanBar = true, Spots = [AirSpot], Last = "21:04:09 · 한글 입력칸에서 보냈어요", LastSent = true, Sent = 12, Skipped = 1 });
        yield return new("chat-count", "chat", Chat: new() { Accessibility = true, Screen = true, EnterSend = true, Countdown = 2 });
        yield return new("chat-long", "chat", Chat: new() { Accessibility = true, Screen = true, EnterSend = true, Spots = [new("MuMu", "MuMuPlayer Pro — 소드 x 스태프 아주 긴 창 이름이 붙은 에뮬레이터 · 16:9 화면", true), new("x", "com.example.long · 다시 지정해 주세요", false)], Last = "21:04:09 · MuMuPlayer Pro — 소드 x 스태프 아주 긴 창 이름 · 버튼 모습이 달라서 안 눌렀어요", Skipped = 56, Sent = 1234 });
        yield return new("chat-dead", "chat", ChatProblem: "채팅 도우미가 꺼졌어요 · 앱을 껐다 켜 주세요");
        yield return new("settings", "settings");
        yield return new("accounts", "settings", Accounts: DemoTwo);
        yield return new("accounts-alt", "settings", Accounts: DemoThree + ",now=1");
        yield return new("accounts-ask", "settings", Accounts: DemoTwo, Acct: "acct:remove");
        yield return new("accounts-bad", "settings", Accounts: DemoTwo, Acct: "acct:open=모름,acct:name=부캐");
        yield return new("accounts-running", "settings", "running", Accounts: DemoTwo);
        yield return new("accounts-dungeon", "dungeon", Accounts: DemoThree);
        yield return new("accounts-homework", "homework", Accounts: DemoTwo + ",now=1", Tier: "free");
        yield return new("accounts-full", "settings", Accounts: DemoEight + ",now=6");
        yield return new("mini-idle", "mini");
        yield return new("mini-running", "mini", "running");
        yield return new("mini-break", "mini", "break");
        yield return new("mini-off", "mini", "off");
        yield return new("mini-stopped", "mini", "stopped");
        yield return new("mini-homework", "mini", Hw: "running");
        yield return new("settings-bluestacks", "settings", Emulator: "bluestacks");
        yield return new("update-offer", "settings", State: "offer");
        yield return new("update-manual", "settings", State: "manual");
        yield return new("update-downloading", "settings", State: "downloading");
        yield return new("update-failed", "settings", State: "failed");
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

    /// <summary>폭 셋: 가장 좁게(창 최소) · 기본 · 넓게. --only 이름 으로 하나만.</summary>
    private static int Render(string[] args)
    {
        if (args.Length < 2) { Say("usage: --render <폴더> [--only dungeon]"); return 2; }
        string dir = args[1];
        string only = args.SkipWhile(a => a != "--only").Skip(1).FirstOrDefault() ?? "";
        Directory.CreateDirectory(dir);
        Setup();
        MainWindow.Clock = () => DemoNow;
        MainWindow.AskEmulator = false;
        int made = 0;
        foreach (var shot in Shots())
        {
            if (only.Length > 0 && shot.Name != only) continue;
            foreach (var (w, h) in shot.Page == "mini" ? [(1052, 792)] : Sizes(args))
            {
                string path = Path.Combine(dir, $"{shot.Name}-{w}.png");
                string title = RenderOne(shot, w, h, path);
                Say($"{Path.GetFileName(path)} title=[{title}]");
                made++;
            }
        }
        Say($"made {made}");
        return made > 0 ? 0 : 1;
    }

    /// <summary>좁게(한 줄) · 아이콘 메뉴 · 낮게 · 기본 · 넓게. --sizes 480x460,1920x1080 으로 바꾼다.</summary>
    private static (int, int)[] Sizes(string[] args) =>
        args.SkipWhile(a => a != "--sizes").Skip(1).FirstOrDefault() is { } list
            ? [.. list.Split(',').Select(s => s.Split('x')).Select(s => (int.Parse(s[0], CultureInfo.InvariantCulture), int.Parse(s[1], CultureInfo.InvariantCulture)))]
            : [(480, 640), (760, 600), (900, 600), (1080, 820), (1440, 900)];

    private static string RenderOne(Shot shot, int width, int height, string path)
    {
        string temp = Path.Combine(Path.GetTempPath(), "sxs-render-" + Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(Path.Combine(temp, "settings.json"));
        var settings = new AppSettings { LastRunVersion = DemoUpdater.Version, CheckUpdatesOnStart = false, Emulator = new() { Kind = shot.Emulator } };
        if (shot.Ticks.Length > 0)
            HomeworkTodo.Save(Path.Combine(temp, HomeworkTodo.FileName), new HomeworkToday(Ledger.GameDay(DemoNow, 8),
                shot.Ticks.Split(',').Select((t, i) => new HomeworkTick(t.Split(':')[0], DemoNow.AddMinutes(-7 * i), 99, t.EndsWith(":auto", StringComparison.Ordinal))).ToList()));
        var files = GameFiles.Load(AppInfo.DataDir);
        if (shot.Hw.Length > 0 && files.Homework is { } table)
            settings = settings with { Homework = HomeworkPlan.SetAutoBuy(table, settings.Homework, "arena_ticket", true) };
        // 가장 뒤 던전 · 가장 뒤 난이도를 고른 모습 (난이도 칸이 가장 많은 던전이 뒤에 온다)
        if (shot.LastDungeon && files.Data?.Dungeons is [.., var lastDungeon])
            settings = settings with { Dungeon = settings.Dungeon with { DungeonId = lastDungeon.Id, DifficultyId = lastDungeon.Difficulties[^1].Id } };
        if (shot.Accounts.Length > 0) settings = DemoAccounts(settings, files, shot.Accounts);
        using var hold = new ManualResetEventSlim();
        // 자동 채집 그림: 「auto-hold」 면 캐는 중인 채로 붙잡아 둔다 (아니면 가짜 채집이 바로 끝난다)
        using var gaHold = new ManualResetEventSlim(!shot.Gather.Contains("auto-hold", StringComparison.Ordinal));
        var host = DemoHost(shot.Macro, files, hold, shot.Macro == "idle" ? "" : shot.MapScreen, shot.Hw.Length > 0 ? shot.Hw : "done", gaHold: gaHold, travel: DemoGather.How(shot.Gather));
        var flow = new UpdateFlow(new DemoUpdater(shot.State));
        var people = DemoPeople(Path.Combine(temp, "people"));
        var chat = new NoChat(shot.Chat, shot.ChatProblem);
        var site = new DemoGather { Down = shot.Gather == "down", Hold = shot.Gather == "hold" ? new() : null };
        var window = new MainWindow(store, settings, flow, host, files, people, animate: false, chat: chat,
            gather: new GatherSource(new GatherStore(Path.Combine(temp, "gather"), site))) { Width = width, Height = height };
        window.Show();
        switch (shot.Page)
        {
            case "black": window.ShowBlackPage(); break;
            case "map": window.ShowMapPage(host.Running ? null : shot.MapScreen); break;
            case "gather":
                window.Press("map");
                Pump(TimeSpan.FromMilliseconds(400), () => false);
                foreach (string press in shot.Gather.Split(',').Where(p => p.StartsWith("gather:", StringComparison.Ordinal)))
                {
                    window.Press(press);
                    Pump(TimeSpan.FromMilliseconds(120), () => false);
                }
                // 자동 채집을 켰으면: 붙잡아 둔 판은 기록이 나올 때까지 · 아니면 끝날 때까지
                if (host.Snapshot().Kind == MacroKind.Gather)
                    Pump(TimeSpan.FromSeconds(3), () => gaHold.IsSet ? !host.Running : host.Snapshot().Lines.Count >= 2);
                break;
            case "calc":
                window.Press("calc");
                foreach (string press in shot.Calc.Split(',')) window.Press("calc:" + press);
                break;
            case "homework": window.ShowHomeworkPage(shot.Tier); break;
            case "settings": window.ShowSettingsPage(); break;
            case "chat": window.Press("chat"); break;
        }
        if (shot.Key.Length > 0)
        {
            window.ShowKeyDemo(KeyDemo.State(shot.Key, new DateTimeOffset(DemoNow)), KeyDemo.Device, KeyDemo.IsLocked(shot.Key), KeyDemo.SavedTail(shot.Key), checking: shot.Key == "checking");
            if (shot.Typed.Length > 0) window.TypeKey(shot.Typed);
        }
        if (shot.Hw is "confirm" or "running")
        {
            window.Press("hw:go");
            if (shot.Hw == "running")
            {
                window.Press("hw:go");
                Pump(TimeSpan.FromSeconds(5), () => host.Snapshot().TotalLines >= 2);
            }
        }
        foreach (string press in shot.Acct.Split(',', StringSplitOptions.RemoveEmptyEntries)) window.Press(press);
        window.ShowEmulatorState(shot.Emu, "");
        if (shot.State != "start") _ = flow.CheckAsync(manual: true);
        if (shot.State is "downloading" or "failed") window.Press("sheet:go");
        window.Refresh();
        Pump(TimeSpan.FromMilliseconds(120), () => false);
        if (shot.Page == "map") window.ScrollMapToNow();
        Pump(TimeSpan.FromMilliseconds(80), () => false);
        if (shot.Page == "mini")
        {
            window.Press("mini");
            Pump(TimeSpan.FromMilliseconds(80), () => false);
        }
        using (var frame = (shot.Page == "mini" ? window.Mini! : (TopLevel)window).CaptureRenderedFrame() ?? throw new InvalidOperationException("그림을 못 뽑았어요"))
            frame.Save(path);
        string title = window.PageName;
        hold.Set();
        gaHold.Set();
        host.Idle.Wait(TimeSpan.FromSeconds(5));
        window.Close();
        try { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); } catch (IOException) { }
        return title;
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
                Line("MuMu 플레이어 Pro: 꺼져 있어요 — 시작하지 않아요");
                reached.Set();
                return Task.FromResult(new LiveOutcome(LiveResult.NotReady, 0, ["MuMu 플레이어 Pro: 꺼져 있어요"]));
            }
            Line("시작해요 (MuMu 플레이어 Pro · 해신궁 유적 · 어려움 · 최대 200바퀴 · 2시간)");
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
    /// 키 화면 단추 길 (윈도우 판 --click-key 와 같은 차례 · 같은 기대 + 채팅 일꾼이 잠긴 동안 꺼져 있나).
    /// 가짜 키 서버만 쓴다 (진짜 서버 · 진짜 license.json 에 안 닿는다). 매크로는 못 켜는지만 보고 켜지는 않는다.
    /// </summary>
    private static int ClickKey()
    {
        var temp = Path.Combine(Path.GetTempPath(), "sxs-click-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        var settings = new AppSettings { LastRunVersion = DemoUpdater.Version, CheckUpdatesOnStart = false };
        MainWindow.Clock = () => DateTime.Now;
        MainWindow.AskEmulator = false;
        Setup();
        var files = GameFiles.Load(AppInfo.DataDir);
        using var server = new DemoKeyServer();
        var license = new LicenseFile(Path.Combine(temp, "license.json"));
        int failed = 0;
        MainWindow? window = null;
        MacroHost? host = null;

        void Open()
        {
            window?.Close();
            host = new MacroHost(Hold) { OnLine = Say };
            var flow = new UpdateFlow(new DemoUpdater("start")) { IsBusy = () => host.Running };
            var gate = new LicenseGate(license, server, server.Trust, KeyDemo.Device, AppInfo.Version, "mac");
            window = new MainWindow(new SettingsStore(Path.Combine(temp, "settings.json")), settings, flow, host, files, new PeopleStore(Path.Combine(temp, "people")),
                animate: false, chat: new NoChat(), gate: gate) { LookOnly = true };
        }
        void Wait(Task task) => Pump(TimeSpan.FromSeconds(10), () => task.IsCompleted);
        void Step(string what, Action act, params string[] want)
        {
            act();
            Pump(TimeSpan.FromMilliseconds(150), () => false);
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
            Step("fresh", () => Wait(window!.CheckKeyAsync()), "locked=True", "page=key", "title=키", "nav=False", "mini=False", "msg=[]", "retry=False", "chat=asleep", "calls=0");
            Step("menu-locked", () => { window!.Press("settings"); window.Press("dungeon"); }, "locked=True", "page=key");
            Step("start-locked", () => window!.ClickStart(), "running=False", "page=key");
            Step("mistyped", () => Wait(window!.TryKeyAsync("SXS-1234")), "locked=True", "msg=[키 모양이 맞지 않아요", "calls=0");
            Step("revoked", () => Wait(window!.TryKeyAsync(revoked)), "locked=True", "msg=[쓸 수 없게 된 키예요", "retry=False", "chat=asleep", "calls=1");
            Step("good", () => Wait(window!.TryKeyAsync(good.ToLowerInvariant().Replace("-", " "))), "locked=False", "page=dungeon", "nav=True", "mini=True", "owner=[길드 친구 님의 키]", "chat=awake", "calls=2");
            Step("settings", () => window!.Press("settings"), "page=settings", "title=설정", "detail=[끝 " + good[^5..]);
            Step("change-bad", () => Wait(window!.TryKeyAsync(revoked, fromSettings: true)), "locked=False", "page=settings", "change=[쓸 수 없게 된 키예요", "chat=awake", "calls=3");

            server.Down = true;
            Open();
            Step("reopen-peek", () => { }, "locked=False", "page=dungeon", "chat=awake", "calls=3");
            Step("reopen-offline", () => Wait(window!.CheckKeyAsync()), "locked=False", "calls=4");
            Step("offline-notice", () => window!.Press("settings"), "notice=[키 서버에 닿지 못해서");

            server.Down = false;
            server.Refuse[good] = Denial.Expired;
            Open();
            Step("reopen-refused", () => Wait(window!.CheckKeyAsync()), "locked=True", "page=key", "msg=[저장된 키(끝 " + good[^5..] + ")는 기한이 지난 키예요", "retry=True", "chat=asleep", "calls=5");
            Step("start-refused", () => window!.ClickStart(), "running=False", "page=key");

            Open();
            Step("reopen-after-refusal", () => { }, "locked=True", "heading=[키를 확인하고 있어요]", "go=False", "chat=asleep", "calls=5");
            server.Refuse.Remove(good);
            Step("retry-ok", () => Wait(window!.CheckKeyAsync()), "locked=False", "page=dungeon", "chat=awake", "calls=6");

            // 쓰는 중에 끊김 (6시간마다 다시 묻기): 매크로가 안 돌면 바로 키 화면
            string tail = "msg=[저장된 키(끝 " + good[^5..] + ")는 ";
            server.Refuse[good] = Denial.Revoked;
            Step("refresh-refused-idle", () => Wait(window!.RefreshKeyNowAsync()), "locked=True", "page=key", tail + "쓸 수 없게 된 키예요", "retry=True", "chat=asleep", "calls=7");
            server.Refuse.Remove(good);
            Step("retry-ok-2", () => Wait(window!.CheckKeyAsync()), "locked=False", "page=dungeon", "calls=8");

            // 매크로가 도는 중에 끊김: 끊지 않고 알림만 · 멈추면 그때 키 화면
            Step("start", () => window!.ClickStart(), "running=True", "locked=False");
            server.Refuse[good] = Denial.Revoked;
            Step("refresh-refused-running", () => Wait(window!.RefreshKeyNowAsync()), "locked=False", "running=True", "notice=[이 키가 끊겼어요", "calls=9");
            Step("stopped-locks", () => { window!.ClickStart(); Pump(TimeSpan.FromSeconds(5), () => window.Locked); }, "running=False", "locked=True", "page=key", tail + "쓸 수 없게 된 키예요", "retry=True", "chat=asleep", "calls=9");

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

    /// <summary>창을 화면에 띄우지 않고 단추를 하나씩 눌러 본다 (윈도우 판 --click-black 과 같은 차례 · 같은 기대 + 맥에만 있는 것).</summary>
    private static int SelfTest()
    {
        var temp = Path.Combine(Path.GetTempPath(), "sxs-click-" + Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(Path.Combine(temp, "settings.json"));
        var settings = new AppSettings { LastRunVersion = DemoUpdater.Version, CheckUpdatesOnStart = false };
        var now = DemoNow;
        MainWindow.Clock = () => now;
        MainWindow.AskEmulator = false;
        Setup();
        var files = GameFiles.Load(AppInfo.DataDir);
        using var hold = new ManualResetEventSlim();
        using var hwHold = new ManualResetEventSlim();
        using var gaHold = new ManualResetEventSlim();
        var host = DemoHost("running", files, hold, hwHold: hwHold, gaHold: gaHold);
        var flow = new UpdateFlow(new DemoUpdater("start")) { IsBusy = () => host.Running };
        var people = DemoPeople(Path.Combine(temp, "people"));
        var chat = new NoChat();
        var site = new DemoGather { Hold = new() };
        var window = new MainWindow(store, settings, flow, host, files, people, animate: false, chat: chat, gather: new GatherSource(new GatherStore(Path.Combine(temp, "gather"), site)));
        window.Show();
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
            if (enabled) b!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        try
        {
            Pump(TimeSpan.FromMilliseconds(300), () => false);
            Step("start", () => { }, "page=dungeon", "row=3명", "rowEnabled=True", "settingsLocked=" + (files.Data is not null));
            Step("open", () => window.Press("black"), "page=black", "back=True", "title=블랙리스트", "blocked=3명", "rows=3", "seen=9");
            Step("add-same", () => { window.TypeName("호떡"); window.Press("add"); }, "blocked=3명", "msg=[「호떡」 님은 이미 있어요]");
            Step("add-empty", () => { window.TypeName("  "); window.Press("add"); }, "blocked=3명", "msg=[이름을 적어 주세요]");
            Step("enter", () => { window.TypeName("식혜"); window.PressKey(Key.Enter, inNameBox: true); }, "blocked=4명", "rows=4", "name=[]", "msg=[「식혜」 님을 넣었어요]");
            PressPerson(seen: true, "식혜", "차단됨", enabled: false);         // 이름이 같으면 「차단됨」
            PressPerson(seen: true, "유자차", "차단");
            Step("block", () => { }, "blocked=5명", "rows=5");
            PressPerson(seen: true, "유자차", "차단됨", enabled: false);
            PressPerson(seen: false, "호떡", "빼기");
            Step("remove", () => { }, "blocked=4명", "rows=4");
            Step("back", () => window.Press("back"), "page=dungeon", "back=False", "title=던전", "row=4명");
            Step("reopen", () => window.Press("black"), "page=black");
            Step("esc", () => window.PressKey(Key.Escape, inNameBox: false), "page=dungeon", "back=False");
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
                now = new DateTime(2026, 12, 13, 9, 10, 0);       // 다음 날 08시가 지났다 (창은 켜 둔 채)
                window.CheckHomeworkDay();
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

            Emu("emu-locked", "bluestacks", "emu=mumu enabled=False", "name=MuMu 플레이어 Pro");
            hold.Set();
            Pump(TimeSpan.FromSeconds(5), () => !host.Running);
            Pump(TimeSpan.FromMilliseconds(300), () => false);

            // 쓰는 에뮬레이터: 블루스택 에어로 바꾸면 왼쪽 판 이름 · 안내 · 설정 파일 · 매크로 쪽 이름까지
            Emu("emu-pick", "bluestacks", "emu=bluestacks enabled=True", "name=블루스택 에어", "foot=[블루스택 에어");
            bool emuSaved = store.Load().Emulator.Kind == "bluestacks";
            if (!emuSaved) failed++;
            Say($"{(emuSaved ? "" : "FAIL ")}saved emulator={store.Load().Emulator.Kind}");
            // 앱 고르기: 블루스택이 아닌 것 → 안 바뀜 · 맞는 앱 → 저장 · 저절로 찾기로 되돌리기
            string fakeApp = Path.Combine(temp, "BlueStacks.app");
            Directory.CreateDirectory(Path.Combine(fakeApp, "Contents", "MacOS"));
            Dir("emu-dir-wrong", fakeApp, "dir=[블루스택 에어 앱: 저절로 찾아요] auto=False", "foot=[고른 앱은 블루스택 에어가 아니에요");
            File.WriteAllText(Path.Combine(fakeApp, "Contents", "MacOS", "hd-adb"), "");
            Dir("emu-dir", fakeApp, $"dir=[블루스택 에어 앱: {fakeApp}] auto=True", "foot=[블루스택 에어");
            if (store.Load().Emulator.BlueStacksDir != fakeApp) { failed++; Say("FAIL saved app"); }
            Dir("emu-dir-auto", "", "dir=[블루스택 에어 앱: 저절로 찾아요] auto=False", "foot=[블루스택 에어");
            if (store.Load().Emulator.BlueStacksDir is not null) { failed++; Say("FAIL cleared app"); }
            void Dir(string what, string dir, params string[] want)
            {
                window.Press("emudir:" + dir);
                Pump(TimeSpan.FromMilliseconds(100), () => false);
                Check(what, window.DescribeEmulator(), want);
            }
            Emu("emu-back", "mumu", "emu=mumu", "name=MuMu 플레이어 Pro", "foot=[MuMu 플레이어 Pro");
            void Emu(string what, string pick, params string[] want)
            {
                window.Press("settings");
                window.Press("emu:" + pick);
                Pump(TimeSpan.FromMilliseconds(100), () => false);
                Check(what, window.DescribeEmulator(), want);
            }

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
            // 던전 · 난이도 고르기: 뒤 칸 → 앞 칸 → 뒤 칸 (고른 것이 하나로 저장되는지 — 앞뒤 어느 쪽으로 옮겨도)
            foreach (var d in files.Data is { } all ? new[] { all.Dungeons[^1], all.Dungeons[0], all.Dungeons[^1] } : [])
            {
                var f = d.Difficulties[^1];
                window.Press("set:dungeon:" + d.Id);
                window.Press("set:difficulty:" + f.Id);
                Pump(TimeSpan.FromMilliseconds(60), () => false);
                Check("dungeon-pick", $"{window.DescribeDungeon()} saved={store.Load().Dungeon.DungeonId}/{store.Load().Dungeon.DifficultyId}", $"dungeon={d.Name} · {f.Name} ", $"head=일일 던전 · {d.Name} · {f.Name}", $"saved={d.Id}/{f.Id}");
            }
            window.Press("set:hours:4");
            Check("dungeon-hours", $"{window.DescribeDungeon()} saved={store.Load().Dungeon.MaxHours}", "hours=4", "saved=4");
            window.Press("set:hours:1");
            Check("dungeon-hours-back", $"{window.DescribeDungeon()} saved={store.Load().Dungeon.MaxHours}", "hours=1", "saved=1");
            // 던전 칸: 직접 50바퀴 · 시간 제한 없음 · 스위치 · 저장
            window.Press("set:hours:0");
            window.Press("set:cycles:50");
            foreach (string t in new[] { "breaks", "thumbs", "partner" }) window.Press("set:" + t);
            Pump(TimeSpan.FromMilliseconds(200), () => false);
            Check("dungeon-set", window.DescribeDungeon(), "hours=0", "cycles=x50", "breaks=False", "thumbs=False", "partner=False", "claim=False");
            var saved = store.Load().Dungeon;
            bool kept = saved.MaxCycles == 50 && saved.MaxHours == 0 && !saved.Breaks && !saved.Partner && !saved.Thumbs;
            if (!kept) failed++;
            Say($"{(kept ? "" : "FAIL ")}saved dungeon={saved.DungeonId} difficulty={saved.DifficultyId} cycles={saved.MaxCycles} hours={saved.MaxHours}");
            if (files.Homework is not null)
            {
                window.Press("homework");
                Hw("hw-guild-on", "guild", "guild=True");
                Hw("hw-heavy", "tier:heavy", "tier=heavy", "counts=6/6/6/6/2/5/5/1", "total=3,665", "opt=guild_tool:top", "dim=0");
            }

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
                window.PressKey(Key.Escape, inNameBox: false);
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

            // 채팅: 일꾼 상태 그대로 그리고, 단추는 일꾼에게 시키기만
            void Chat(string what, string press, params string[] want)
            {
                if (press.Length > 0) window.Press("chat:" + press);
                Pump(TimeSpan.FromMilliseconds(100), () => false);
                Check(what, window.DescribeChat(), want);
            }
            window.Press("chat");
            Chat("chat-start", "", "ax=False screen=False relaunch=False", "enter=False:True", "btn=지정하기:True clear=False", "last=[아직 엔터를 누르지 않았어요]");
            Chat("chat-ask", "ax", "relaunch=True");
            Chat("chat-enter", "enter", "enter=True:True", "enterSub=[손쉬운 사용을 허용해야 움직여요]");
            chat.Set(chat.State with { Accessibility = true, Screen = true });
            Chat("chat-bar", "bar", "bar=True:True", "barSub=[켜져 있어요 · 게임 창에서 ⌥ Enter 를 누르면 떠요]", "enter=True:True");
            chat.Set(chat.State with { BarError = "⌥ Enter 를 다른 프로그램이 쓰고 있어요" });
            Chat("chat-bar-taken", "", "barSub=[⌥ Enter 를 다른 프로그램이 쓰고 있어요]");
            chat.Set(chat.State with { BarError = "" });
            Chat("chat-bar-off", "bar", "bar=False:True", "barSub=[게임에서 한글이 안 써지거나 겹칠 때 켜요]");
            Chat("chat-need-spot", "", "ax=True screen=True relaunch=False", "enterSub=[켜져 있어요 · 발송 버튼을 먼저 지정해 주세요]");
            Chat("chat-pick", "spot", "spot=[3초 뒤에 지정해요 · 마우스를 발송 버튼 위에 올려 두세요]", "btn=취소:True");
            Chat("chat-cancel", "spot", "btn=지정하기:True");
            chat.Set(chat.State with { Spots = [new("블루스택 에어", "블루스택 에어 · 16:9 화면", true)], PickDone = "블루스택 에어 발송 버튼을 지정했어요", Last = "21:04:09 · 블루스택 에어 · 보냈어요", LastSent = true, Sent = 1 });
            Chat("chat-picked", "", "spot=[블루스택 에어 발송 버튼을 지정했어요]", "btn=다시 지정:True clear=True", "enterSub=[켜져 있어요 · 게임 창에서 엔터를 누르면 보내요]", "count=[보냄 1 · 안 누름 0]");
            Chat("chat-clear", "clear", "btn=지정하기:True clear=False");
            string asked = string.Join(",", chat.Asked);
            bool askedOk = asked == "ax,enter:True,bar:True,bar:False,pick,cancel,clear";
            if (!askedOk) failed++;
            Say($"{(askedOk ? "" : "FAIL ")}chat asked {asked}");
            chat.Problem = "맥 도우미 파일을 못 찾았어요 · 앱을 다시 받아 주세요";
            chat.Set(chat.State);
            Chat("chat-dead", "", "enter=True:False", "enterSub=[맥 도우미 파일을 못 찾았어요");

            // 업데이트 알림 창: 누르면 받아서 바꿔 끼움 · 스스로 못 바꾸면 받는 곳만 · 실패하면 다시 / 직접 받기 · 받는 중 취소
            void Update(string state, params (string Press, string[] Want)[] steps)
            {
                var updater = new DemoUpdater(state);
                var updates = new UpdateFlow(updater);
                var w = new MainWindow(new SettingsStore(Path.Combine(temp, state + ".json")), settings, updates, host, files, people, animate: false, chat: new NoChat());
                w.Show();
                _ = updates.CheckAsync(manual: true);
                foreach (var (press, want) in steps)
                {
                    if (press.Length > 0) w.Press("sheet:" + press);
                    Pump(TimeSpan.FromMilliseconds(80), () => false);
                    Check($"update-{state}{(press.Length > 0 ? "-" + press : "")}", $"{w.DescribeSheet()} applied={updater.Applied}", want);
                }
                w.Close();
            }
            Update("offer", ("", ["sheet=True", "go=지금 업데이트 back=나중에", "applied=0"]), ("go", ["phase=Applying", "title=[다시 켜는 중이에요]", "go=- back=-", "applied=1"]));
            Update("manual", ("", ["sheet=True", "go=받는 곳 열기 back=나중에"]), ("go", ["phase=Offer", "sheet=False", "applied=0"]));
            Update("downloading", ("go", ["phase=Downloading", "go=- back=취소", "progress=True:42%"]), ("back", ["phase=Offer", "go=지금 업데이트", "applied=0"]));
            Update("failed", ("go", ["phase=DownloadFailed", "title=[업데이트하지 못했어요]", "go=다시 시도 back=직접 받기", "applied=0"]), ("back", ["sheet=False", "applied=0"]));

            // 창 폭마다 칸이 다시 놓이나 · 크기를 기억하나 · 작은 창
            void Look(string what, Action act, Func<string> read, params string[] want)
            {
                act();
                Pump(TimeSpan.FromMilliseconds(200), () => false);
                string now = read();
                var missing = want.Where(w => !now.Contains(w, StringComparison.Ordinal)).ToList();
                if (missing.Count > 0) failed++;
                Say($"{(missing.Count > 0 ? "FAIL " : "")}{what}: {now}" + (missing.Count > 0 ? " · 기대: " + string.Join(" · ", missing) : ""));
            }
            void Resize(double w, double h) { window.Width = w; window.Height = h; }
            window.Press("dungeon");
            Look("wide", () => Resize(1500, 900), window.DescribeLayout, "rail=False narrow=False wide=True", "columns=3/3", "page=Disabled inner=Auto");
            Look("two", () => Resize(1000, 700), window.DescribeLayout, "rail=False narrow=False wide=False", "side=204", "columns=3/0");
            Look("rail", () => Resize(800, 700), window.DescribeLayout, "rail=True narrow=False", "side=76");
            Look("narrow", () => Resize(480, 460), window.DescribeLayout, "rail=True narrow=True", "columns=0/0", "page=Auto inner=Disabled");
            // (저장을 미뤄 두는 타이머는 창 없이는 안 돌 때가 있다 → 바로 적게 한다 · 타이머는 click-check.swift 가 진짜 창에서 본다)
            Look("kept", window.KeepPlace, () => store.Load().Window.ToString(), "Width = 480, Height = 460", "Maximized = False", "MiniOnMinimize = False");
            Look("two again", () => Resize(1000, 700), window.DescribeLayout, "columns=3/0", "page=Disabled inner=Auto");
            Look("minimize", () => window.WindowState = WindowState.Minimized, window.DescribeMini, "mini=none");
            Look("restore", () => window.WindowState = WindowState.Normal, window.DescribeMini, "mini=none");
            Look("mini", () => window.Press("mini"), window.DescribeMini, "mini=True", "main=Minimized", "toggle=False");
            Look("mini close", () => window.Mini!.Press("hide"), window.DescribeMini, "mini=False", "main=Minimized");
            Look("dock", window.Reopen, window.DescribeMini, "mini=False", "main=Normal");
            Look("switch", () => { window.Press("mini-toggle"); window.WindowState = WindowState.Minimized; }, window.DescribeMini, "mini=True", "main=Minimized", "toggle=True");
            Look("mini open", () => window.Mini!.Press("open"), window.DescribeMini, "mini=False", "main=Normal");
            Look("max", () => { window.WindowState = WindowState.Maximized; window.Press("mini"); }, window.DescribeMini, "mini=True", "main=Minimized");
            Look("max again", () => window.Mini!.Press("open"), window.DescribeMini, "mini=False", "main=Maximized");
            Look("kept all", () => { window.WindowState = WindowState.Normal; Pump(TimeSpan.FromMilliseconds(100), () => false); window.KeepPlace(); }, () => store.Load().Window.ToString(), "Width = 1000, Height = 700", "MiniOnMinimize = True");
            {
                // 작은 창의 멈추기가 매크로에 이어져 있나
                using var keep = new ManualResetEventSlim();
                var running = DemoHost("running", files, keep);
                var w = new MainWindow(new SettingsStore(Path.Combine(temp, "mini", "settings.json")), settings, new UpdateFlow(new DemoUpdater("start")), running, files, people, animate: false, chat: new NoChat(), gather: new GatherSource(new GatherStore(Path.Combine(temp, "gather"), site)));
                w.Show();
                Look("mini running", () => w.Press("mini"), w.DescribeMini, "mini=True tone=Run", "sub=[27바퀴", "button=[멈추기] enabled=True");
                Look("mini stop", () => w.Mini!.Press("act"), w.DescribeMini, "tone=Warn title=[멈추는 중이에요]", "enabled=False");
                keep.Set();     // 가짜 매크로가 하던 동작을 끝냄
                Look("mini stopped", () => Pump(TimeSpan.FromSeconds(5), () => !running.Running), w.DescribeMini, "button=[던전 시작하기] enabled=True");
                var small = w.Mini!;
                Look("close", w.Close, () => $"mini={small.IsVisible}", "mini=False");
            }

            // 장부 자체가 그렇게 바뀌었나
            string names = string.Join(",", people.Black().Select(p => p.Name.Length > 0 ? p.Name : "(그림만)"));
            bool ledger = names == "꿀떡,(그림만),식혜,유자차";
            if (!ledger) failed++;
            Say($"{(ledger ? "" : "FAIL ")}ledger {names}");
            failed += AccountChecks(files, Path.Combine(temp, "acct"));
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
    /// 계정: 더하기 · 이름 · 서버가 열린 날 · 단계 · 바꾸기(왼쪽 메뉴 · 설정의 줄) · 지우기 · 도는 중 잠금.
    /// 계정을 바꾸면 던전 · 일일 숙제 · 계산기가 그 계정 것으로 바뀌고, 오늘 한 숙제는 계정마다 다른 파일에 적히는지 본다. 이름 · 날짜는 지어낸 것.
    /// </summary>
    private static int AccountChecks(GameFiles files, string temp)
    {
        int failed = 0;
        MainWindow.Clock = () => DemoNow;       // 앞의 시험이 날짜를 넘겨 뒀다
        var store = new SettingsStore(Path.Combine(temp, "settings.json"));
        using var idle = new ManualResetEventSlim();
        var window = new MainWindow(store, new AppSettings { LastRunVersion = DemoUpdater.Version, CheckUpdatesOnStart = false }, new UpdateFlow(new DemoUpdater("start")),
            DemoHost("idle", files, idle), files, DemoPeople(Path.Combine(temp, "people")), animate: false, chat: new NoChat());
        window.Show();
        void Look(string what, string press, Func<string> describe, params string[] want)
        {
            // 사람은 한 번에 하나씩 누른다: 글자 칸은 적은 뒤 조금 있다가 알리므로(TextChanged) 누를 때마다 그만큼 기다린다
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
        var busy = new MainWindow(new SettingsStore(Path.Combine(temp, "busy", "settings.json")), DemoAccounts(new AppSettings { LastRunVersion = DemoUpdater.Version, CheckUpdatesOnStart = false }, files, DemoTwo),
            new UpdateFlow(new DemoUpdater("start")), running, files, DemoPeople(Path.Combine(temp, "busy", "people")), animate: false, chat: new NoChat());
        busy.Show();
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

    /// <summary>지어낸 사람들 (진짜 장부는 안 읽는다).</summary>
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

    /// <summary>글자 자리에 줄무늬를 그려 이름 그림처럼 (글자 모양은 안 중요하다 — 맞추기 · 그림 칸만 본다).</summary>
    private static NameSig FakeSig(string text)
    {
        int cell = 15, w = Math.Max(1, text.Length) * cell + 4, h = 20;
        var ink = new bool[w * h];
        for (int c = 0; c < text.Length; c++)
            for (int y = 3; y < h - 3; y++)
                for (int x = 0; x < cell - 3; x++)
                {
                    // 글자마다 다른 무늬 (한글 글자 번호의 비트로)
                    int bit = (y / 3 * 4 + x / 3) % 15;
                    if ((text[c] >> bit & 1) == 1) ink[y * w + 2 + c * cell + x] = true;
                }
        return new NameSig(w, h, ink);
    }

    /// <summary>창 스레드의 줄 선 일을 돌린다 — 시간이 다 되거나 done 이 참이 될 때까지.</summary>
    private static void Pump(TimeSpan time, Func<bool> done)
    {
        var until = DateTime.UtcNow + time;
        do
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            if (done()) return;
            Thread.Sleep(10);
        }
        while (DateTime.UtcNow < until);
    }
}

/// <summary>그림 · 단추 점검용 (인터넷에 안 나간다).</summary>
internal sealed class DemoUpdater(string state) : IUpdater
{
    public bool CanUpdate => state != "dev";
    public const string Version = "0.10.0";
    public string CurrentVersion => Version;

    public bool CanReplace => state != "manual";
    public int Applied { get; private set; }

    public Task<UpdateOffer?> CheckAsync(CancellationToken ct) => Task.FromResult<UpdateOffer?>(state is not ("start" or "dev" or "uptodate")
        ? new UpdateOffer("0.10.1", "- 채팅: 창 크기를 바꿔도 발송 버튼을 다시 지정하지 않아요\n- 던전: 블루스택 에어에서도 돌아가요", 61_000_000)
        : null);

    public Task DownloadAsync(Action<int> progress, CancellationToken ct)
    {
        if (state == "failed") return Task.FromException(new InvalidDataException("받은 파일이 올라온 것과 달라요"));
        if (state != "downloading") return Task.CompletedTask;
        progress(42);
        return Task.Delay(Timeout.Infinite, ct);
    }

    public void ApplyAndRestart() => Applied++;
}
