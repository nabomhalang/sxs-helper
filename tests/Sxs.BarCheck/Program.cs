// 한글 입력칸을 진짜 키보드 · 마우스 신호로 끝까지 해 본다 (CI 전용 — 쓰고 있는 PC 에서는 돌리지 않는다: 마우스를 움직이고 클립보드를 바꾼다).
//   HD-Player.exe <SxsHelper.exe> <그림 폴더> [--unicode]
// 이 프로그램이 가짜 게임이다: 무늬 있는 화면 · 아래에 입력칸과 발송 버튼. 앱의 스위치 · 단추도 사람처럼 마우스로 누른다 (자리만 UI 자동화로 찾는다).
// 보는 것: 꺼져 있으면 안 뜨나 → Alt+Enter 로 뜨나 → 한글로 쓰고 Enter → 게임 입력칸에 들어가나 → 발송 버튼 지정 → 보내지나
//          → 창 크기를 바꿔도 → 다른 곳을 누르면 쓰던 글이 남나 → Esc → 게임이 아닌 창에서는 안 뜨나
// 못 보는 것: 진짜 에뮬레이터가 Ctrl+V 를 받아 주는지
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using Timer = System.Threading.Timer;

namespace Sxs.BarCheck;

internal static class Program
{
    private static string _shots = "";
    private static int _failed;
    private static Process _app = null!;
    private static Game _game = null!;

    // 안 떴을 때 까닭을 보려고: 맨 앞 창이 바뀐 순서 · 입력칸이 뜨고 닫힌 때
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly List<string> Events = [];
    private static readonly WinEventProc Seen = OnEvent;

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length < 2) { Console.WriteLine("쓰는 법: HD-Player <SxsHelper.exe> <그림 폴더> [--unicode] [--expect-locked]"); return 2; }
        _shots = Directory.CreateDirectory(args[1]).FullName;
        System.Windows.Forms.Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        _game = new Game();
        int code = 1;
        // 어디선가 멈춰도 CI 가 끝없이 기다리지 않게
        using var limit = new Timer(_ => { Console.WriteLine("FAIL 4분이 지나도 안 끝났어요"); Shot("timeout"); Kill(); Environment.Exit(1); }, null, TimeSpan.FromMinutes(4), Timeout.InfiniteTimeSpan);
        _game.Shown += (_, _) =>
        {
            SetWinEventHook(3, 3, IntPtr.Zero, Seen, 0, 0, 0);
            SetWinEventHook(0x8002, 0x8003, IntPtr.Zero, Seen, 0, 0, 0);
        };
        _game.Shown += (_, _) => new Thread(() =>
        {
            try { Drive(args[0], args.Contains("--unicode"), args.Contains("--expect-locked")); }
            catch (Exception e) { Check("점검 자체", false, e.ToString()); Shot("error"); }
            Kill();
            Console.WriteLine(_failed == 0 ? "result ok" : $"result FAIL {_failed}");
            code = _failed == 0 ? 0 : 1;
            _game.BeginInvoke(_game.Close);
        })
        { IsBackground = true }.Start();
        System.Windows.Forms.Application.Run(_game);
        return code;
    }

    private static void Kill()
    {
        try { if (_app is { HasExited: false }) _app.Kill(); } catch (InvalidOperationException) { }
    }

    private static void Check(string what, bool ok, string detail = "")
    {
        if (!ok) _failed++;
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}{(detail.Length > 0 ? " — " + detail : "")}");
    }

    private static bool Wait(double seconds, Func<bool> done)
    {
        var end = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < end)
        {
            if (done()) return true;
            Thread.Sleep(50);
        }
        return done();
    }

    private static T Ui<T>(Func<T> get) => _game.Invoke(get);

    // ───── 순서 ─────

    /// <param name="locked">
    /// 내보내는 판(키 없음)을 띄워서 잠겨 있는지만 본다. 아니면 CI 만 쓰는 판(<c>-p:SxsTestHost=true</c>)을
    /// <c>--keyed-demo</c> 로 띄운다 — 가짜 키 서버로 연 진짜 창 · 진짜 채팅 · 가짜 매크로.
    /// </param>
    private static void Drive(string exe, bool unicode, bool locked)
    {
        string data = Path.Combine(Path.GetTempPath(), "sxs-bar-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(data);
        // 잠김을 볼 때는 한글 입력칸을 켜 둔 설정으로 — 키가 없어서 안 뜨는 것이지 꺼 둬서 안 뜨는 것이 아니게
        File.WriteAllText(Path.Combine(data, "settings.json"), locked ? """{"checkUpdatesOnStart":false,"chat":{"koreanBar":true}}""" : """{"checkUpdatesOnStart":false}""");
        var start = new ProcessStartInfo(exe) { UseShellExecute = false };
        if (!locked) start.ArgumentList.Add("--keyed-demo");
        start.Environment["SXS_DATA_DIR"] = data;
        _app = Process.Start(start)!;
        Check("앱 창이 뜸", Wait(20, () => { _app.Refresh(); return _app.MainWindowHandle != IntPtr.Zero; }));
        var root = AutomationElement.FromHandle(_app.MainWindowHandle);
        if (locked)
        {
            LockedChecks(root);
            return;
        }
        ((SelectionItemPattern)Find(root, "NavChat").GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
        Wait(3, () => Text(root, "BarSub").Length > 0);

        FrontGame();
        Check("맨 앞이 가짜 게임", FrontIsGame());
        Check("꺼져 있으면 안 뜬다", !OpenBar());
        FrontGame();

        Press(root, "BarToggle");
        Check("스위치", Wait(3, () => Text(root, "BarSub").StartsWith("켜져 있어요", StringComparison.Ordinal)), Text(root, "BarSub"));
        FrontGame();
        Thread.Sleep(1300);      // 맨 앞 창을 다시 보는 사이

        // 1) 발송 버튼을 아직 지정 안 함 → 붙여 넣기까지만 (그 전에 복사해 둔 글이 있다)
        Ui(() => { Clipboard.SetText("이전에 복사한 글"); return 0; });
        Check("Alt+Enter 로 뜬다", OpenBar(), $"입력칸 {Rect(Bar())} · 게임 {Ui(() => _game.Bounds)} · 맨 앞 {Front()}");
        Check("입력칸이 키보드를 받는다", Wait(1, () => GetForegroundWindow() == Bar()), Front());
        Console.WriteLine("입력기: " + Ime());
        string want = Write(ref unicode);
        Thread.Sleep(300);
        Shot("typing");
        Check("쓰는 동안 게임 입력칸은 그대로", Ui(() => _game.Field.Text) == "");
        Key(Return);
        Check("게임 입력칸에 들어감", Wait(4, () => Ui(() => _game.Field.Text) == want), $"[{Ui(() => _game.Field.Text)}] 기대 [{want}]");
        Check("입력칸이 닫힘", Bar() == IntPtr.Zero);
        Check("게임이 다시 맨 앞", FrontIsGame(), Front());
        Check("최근 줄", Wait(3, () => Text(root, "SendLast").Contains("붙여 넣었어요", StringComparison.Ordinal)), Text(root, "SendLast"));
        Shot("pasted");

        // 2) 발송 버튼 지정 → 이제 보내기까지 · 창 크기 셋
        Press(root, "SpotBtn");
        Ui(() => { _game.TopMost = true; _game.TopMost = false; return 0; });      // 앱이 게임을 가리지 않게
        var at = Ui(() => _game.Send.PointToScreen(new Point(_game.Send.Width / 2, _game.Send.Height / 2)));
        SetCursorPos(at.X, at.Y);
        bool picked = Wait(8, () => Text(root, "SpotText").Contains("지정했어요", StringComparison.Ordinal));
        Check("발송 버튼 지정", picked, $"{Text(root, "SpotText")} · 마우스 {at} 아래 {Under(at)}");
        if (!picked) Shot("pick-fail");

        SendOnce(root, "보내기", ref unicode);
        Ui(() => { _game.Fit(10, 20, 976); return 0; });
        Thread.Sleep(500);
        SendOnce(root, "창을 키운 뒤", ref unicode);
        Shot("big");
        Ui(() => { _game.Fit(240, 120, 560); return 0; });
        Thread.Sleep(500);
        SendOnce(root, "창을 줄인 뒤", ref unicode);

        // 3) 보내는 중에 바로 눌러도 (다 보낸 뒤에) 뜬다 · 게임을 누르면 닫히고 쓰던 글은 남는다 · Esc 는 지운다
        Ui(() => { _game.Field.Text = ""; _game.Field.Focus(); return 0; });
        Check("한 번 더 뜬다", OpenBar());
        want = Write(ref unicode);
        int before = Ui(() => _game.Sent.Count);
        Key(Return);
        Thread.Sleep(120);
        Check("보내자마자 눌러도 뜬다", OpenBar(4));
        Check("그 글은 한 번만 보내짐", Wait(2, () => Ui(() => _game.Sent.Count) == before + 1) && Ui(() => _game.Sent[^1]) == want, Ui(() => string.Join(",", _game.Sent)));
        want = Write(ref unicode);
        Thread.Sleep(200);
        FrontGame(0);
        long first = HeldAfter();
        Check("게임을 누르면 닫힌다", Wait(2, () => Bar() == IntPtr.Zero));
        // 게임이 다시 앞에 온 뒤 Alt + Enter 를 맡기까지 (같은 키를 우리가 맡아 보면 안다 — 앱이 이미 맡았으면 거절된다)
        var waits = new List<long> { first };
        for (int i = 0; i < 12; i++)
        {
            if (!OpenBar()) { waits.Add(-1); FrontGame(); continue; }
            Thread.Sleep(150 + i * 7);
            FrontGame(0);
            waits.Add(HeldAfter());
            Thread.Sleep(300);
        }
        Check("게임이 앞에 오면 바로 맡는다 (0.2초 안)", waits.TrueForAll(w => w is >= 0 and <= 200), $"ms {string.Join(" ", waits)}");
        Check("다시 열면", OpenBar());
        Check("쓰던 글이 남아 있다", Wait(1, () => BarText() == want), $"[{BarText()}] 기대 [{want}]");
        Key(Escape);
        Check("Esc 로 닫힌다", Wait(2, () => Bar() == IntPtr.Zero));
        Check("Esc 뒤 게임이 맨 앞", Wait(1, FrontIsGame), Front());
        Check("Esc 뒤에는 비어 있다", OpenBar() && BarText() == "", $"[{BarText()}]");
        Key(Escape);
        Wait(2, () => Bar() == IntPtr.Zero);

        // 앱과 게임을 오가며 여러 번 (가끔 안 뜨는 일이 없나)
        var app = Rect(_app.MainWindowHandle);
        int opened = 0;
        for (int i = 0; i < 20; i++)
        {
            Ui(() => { _game.SendToBack(); return 0; });
            Thread.Sleep(100);
            Click(app.Left + app.Width / 2, app.Top + 14);
            Thread.Sleep(150 + i * 23);
            FrontGame(60 + i * 12);
            if (OpenBar()) opened++;
            Key(Escape);
            Wait(1, () => Bar() == IntPtr.Zero && FrontIsGame());
        }
        Check("앱과 게임을 오가며 스무 번", opened == 20, $"{opened}번 뜸");

        // 4) 게임이 아닌 창에서는 안 뜬다
        var box = Rect(_app.MainWindowHandle);
        Ui(() => { _game.WindowState = FormWindowState.Minimized; return 0; });
        Thread.Sleep(400);
        Click(box.Left + box.Width / 2, box.Top + 14);
        Thread.Sleep(600);
        Check("게임이 아닌 창에서는 안 뜬다", !OpenBar() && !FrontIsGame(), Front());
        string crash = Path.Combine(data, "crash.log");
        Check("앱에 적힌 오류 없음", !File.Exists(crash), File.Exists(crash) ? File.ReadAllText(crash) : "");
    }

    private static void SendOnce(AutomationElement root, string what, ref bool unicode)
    {
        Ui(() => { _game.Field.Text = ""; Clipboard.SetText("이전에 복사한 글"); return 0; });
        FrontGame();
        int before = Ui(() => _game.Sent.Count);
        Check($"{what}: 뜬다", OpenBar(), $"입력칸 {Rect(Bar())} · 게임 {Ui(() => _game.Bounds)}");
        string want = Write(ref unicode);
        Key(Return);
        bool sent = Wait(5, () => Ui(() => _game.Sent.Count) > before);
        Check($"{what}: 보냄", sent && Ui(() => _game.Sent.Count) == before + 1 && Ui(() => _game.Sent[^1]) == want, Ui(() => string.Join(",", _game.Sent)));
        Check($"{what}: 최근 줄", Wait(3, () => Text(root, "SendLast").Contains("한글 입력칸에서 보냈어요", StringComparison.Ordinal)), Text(root, "SendLast"));
    }

    /// <summary>두벌식으로 「안녕」 을 쳐 본다 (마지막 글자는 조합 중인 채로). 한글이 안 나오는 컴퓨터면 글자를 바로 넣는다.</summary>
    private static string Write(ref bool unicode)
    {
        if (!unicode)
        {
            foreach (byte k in "DKSSUD"u8) Key(k);
            if (Wait(1, () => BarText() == "안녕")) return "안녕";
            Console.WriteLine($"::warning::한글 입력기로 못 쳐서 글자를 바로 넣어요 (친 것 [{BarText()}] · {Ime()})");
            Shot("no-ime");
            unicode = true;
            foreach (int _ in Enumerable.Range(0, 8)) Key(Back);
        }
        foreach (char c in "안녕하세요")
            foreach (uint up in (uint[])[0, 2])
            {
                var input = new Input { Type = 1, Scan = c, Flags = 4 | up };
                SendInput(1, [input], Marshal.SizeOf<Input>());
                Thread.Sleep(15);
            }
        Wait(1, () => BarText() == "안녕하세요");
        return "안녕하세요";
    }

    // ───── 앱 들여다보기 ─────

    /// <summary>키 없이 켠 내보내는 판: 키 화면만 보이고 메뉴가 잠기고, 켜 둔 한글 입력칸 단축키도 안 걸린다.</summary>
    private static void LockedChecks(AutomationElement root)
    {
        Check("키 칸이 보임", Wait(5, () => !Find(root, "KeyBox").Current.IsOffscreen));
        Check("메뉴가 잠김 (채팅)", !Find(root, "NavChat").Current.IsEnabled);
        Check("메뉴가 잠김 (던전)", !Find(root, "NavDungeon").Current.IsEnabled);
        Shot("locked");
        FrontGame();
        Check("맨 앞이 가짜 게임", FrontIsGame());
        Check("한글 입력칸이 안 뜬다 (키 없음 · 스위치는 켜 둠)", !OpenBar());
    }

    private static AutomationElement Find(AutomationElement root, string id)
    {
        AutomationElement? found = null;
        Wait(5, () => (found = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id))) is not null);
        return found ?? throw new InvalidOperationException("창에서 못 찾았어요: " + id);
    }

    /// <summary>앱을 앞으로 꺼내서 그 단추를 마우스로 누른다.</summary>
    private static void Press(AutomationElement root, string id)
    {
        Ui(() => { _game.SendToBack(); return 0; });
        Thread.Sleep(200);
        var box = Find(root, id).Current.BoundingRectangle;
        Click((int)(box.X + box.Width / 2), (int)(box.Y + box.Height / 2));
        Thread.Sleep(200);
    }

    private static string Text(AutomationElement root, string id)
    {
        try { return Find(root, id).Current.Name.Replace("⁠", "", StringComparison.Ordinal); }
        catch (ElementNotAvailableException) { return ""; }
    }

    /// <summary>떠 있는 한글 입력칸 창 (없으면 0).</summary>
    private static IntPtr Bar()
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out uint pid);
            if (pid != _app.Id || !IsWindowVisible(h) || Title(h) != "한글 입력칸") return true;
            found = h;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    private static string BarText()
    {
        var bar = Bar();
        if (bar == IntPtr.Zero) return "(닫힘)";
        return Find(AutomationElement.FromHandle(bar), "Box").GetCurrentPattern(ValuePattern.Pattern) is ValuePattern box ? box.Current.Value : "?";
    }

    private static void OnEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (ev != 3 && (idObject != 0 || Title(hwnd) != "한글 입력칸")) return;
        Log($"{(ev == 3 ? "맨 앞" : ev == 0x8002 ? "뜸" : "닫힘")} {Name(hwnd)}");
    }

    private static void Log(string what)
    {
        lock (Events) Events.Add($"{Clock.ElapsedMilliseconds} {what}");
    }

    private static string LastEvents()
    {
        lock (Events) return string.Join(" / ", Events.TakeLast(14));
    }

    private static bool OpenBar(double seconds = 2)
    {
        Log($"Alt+Enter 누름 · 맨 앞 {Front()} · {(Held() ? "맡아 둠" : "안 맡음")}");
        Down(Alt);
        Key(Return);
        Up(Alt);
        bool open = Wait(seconds, () => Bar() != IntPtr.Zero && GetForegroundWindow() == Bar());
        Thread.Sleep(200);
        if (!open && FrontIsGame()) Console.WriteLine($"     안 떴어요: {LastEvents()}");
        return open;
    }

    /// <summary>앱이 Alt + Enter 를 맡고 있나 (같은 키를 맡아 보면 거절된다).</summary>
    private static bool Held()
    {
        if (!RegisterHotKey(IntPtr.Zero, 1, 0x4001, Return)) return true;
        UnregisterHotKey(IntPtr.Zero, 1);
        return false;
    }

    private static string Ime()
    {
        uint thread = GetWindowThreadProcessId(Bar(), out _);
        _app.Refresh();
        var names = _app.Modules.Cast<ProcessModule>().Select(m => m.ModuleName).Where(n => n.Contains("IMKR", StringComparison.OrdinalIgnoreCase) || n.Contains("InputService", StringComparison.OrdinalIgnoreCase) || n.Contains("TextInput", StringComparison.OrdinalIgnoreCase));
        return $"자판 {GetKeyboardLayout(thread).ToInt64():x} · {string.Join(",", names)}";
    }

    // ───── 게임 창 ─────

    private static void FrontGame(int settle = 300)
    {
        Ui(() => { _game.TopMost = true; _game.TopMost = false; return 0; });
        // 사람처럼 게임 입력칸을 눌러서 앞으로 가져온다
        var at = Ui(() => _game.Field.PointToScreen(new Point(_game.Field.Width / 2, _game.Field.Height / 2)));
        Click(at.X, at.Y);
        Wait(2, FrontIsGame);
        Thread.Sleep(settle);
    }

    private static bool FrontIsGame() => GetForegroundWindow() == Ui(() => _game.Handle);

    /// <summary>게임이 맨 앞이 된 때부터 앱이 Alt + Enter 를 맡을 때까지 (ms · 3초 안에 안 맡으면 -2).</summary>
    private static long HeldAfter()
    {
        if (!Wait(2, FrontIsGame)) return -3;
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < 3000)
        {
            if (Held()) return clock.ElapsedMilliseconds;
            Thread.Sleep(15);
        }
        return -2;
    }

    private static string Front() => Name(GetForegroundWindow());

    private static string Under(Point at) => Name(GetAncestor(WindowFromPoint(new Spot { X = at.X, Y = at.Y }), 2));

    private static string Name(IntPtr h)
    {
        GetWindowThreadProcessId(h, out uint pid);
        return $"[{Title(h)}] pid {pid}{(pid == _app.Id ? " (앱)" : pid == Environment.ProcessId ? " (게임)" : "")}";
    }

    private static void Shot(string name)
    {
        try
        {
            var screen = Screen.PrimaryScreen!.Bounds;
            using var bitmap = new Bitmap(screen.Width, screen.Height);
            using (var g = Graphics.FromImage(bitmap)) g.CopyFromScreen(screen.Location, Point.Empty, screen.Size);
            bitmap.Save(Path.Combine(_shots, $"bar-{name}.png"));
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or ExternalException) { Console.WriteLine("그림을 못 찍었어요: " + e.Message); }
    }

    // ───── 윈도우 부품 ─────

    private const byte Return = 0x0D, Escape = 0x1B, Alt = 0x12, Back = 0x08;

    private static void Down(byte key) { keybd_event(key, (byte)MapVirtualKey(key, 0), 0, UIntPtr.Zero); Thread.Sleep(30); }
    private static void Up(byte key) { keybd_event(key, (byte)MapVirtualKey(key, 0), 2, UIntPtr.Zero); Thread.Sleep(30); }
    private static void Key(byte key) { Down(key); Up(key); Thread.Sleep(30); }

    private static void Click(int x, int y)
    {
        SetCursorPos(x, y);
        Thread.Sleep(40);
        mouse_event(2, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(40);
        mouse_event(4, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(120);
    }

    private static Rectangle Rect(IntPtr window) => GetWindowRect(window, out var r) ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) : default;

    private static string Title(IntPtr window)
    {
        var text = new StringBuilder(128);
        _ = GetWindowText(window, text, text.Capacity);
        return text.ToString();
    }

    [StructLayout(LayoutKind.Sequential)] private struct Spot { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)] private struct Box { public int Left, Top, Right, Bottom; }

    /// <summary>INPUT (64비트 · 키보드 칸만 이름 붙임).</summary>
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Vk;
        [FieldOffset(10)] public ushort Scan;
        [FieldOffset(12)] public uint Flags;
    }

    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc fn, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc fn, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Spot p);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Box rect);
    [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int size);
}

/// <summary>가짜 게임: 어디나 색이 조금씩 다른 화면(빈 단색이면 자리 비교가 뜻이 없다) 안에 입력칸과 발송 버튼.</summary>
internal sealed class Game : Form
{
    public GuestField Field { get; } = new() { Font = new Font("Segoe UI", 11) };
    public Panel Send { get; } = new();
    public List<string> Sent { get; } = [];
    private readonly Scene _scene = new() { Dock = DockStyle.Fill };

    public Game()
    {
        Text = "가짜 게임";
        StartPosition = FormStartPosition.Manual;
        Fit(60, 60, 800);
        Controls.Add(_scene);
        _scene.Controls.Add(Field);
        _scene.Controls.Add(Send);
        Send.Paint += (_, e) =>
        {
            e.Graphics.Clear(Color.WhiteSmoke);
            using var blue = new SolidBrush(Color.FromArgb(10, 132, 255));
            e.Graphics.FillRectangle(blue, Send.Width * 0.3f, Send.Height * 0.25f, Send.Width * 0.4f, Send.Height * 0.5f);
        };
        Send.MouseDown += (_, _) =>
        {
            Sent.Add(Field.Text);
            Field.Text = "";
            Field.Focus();
        };
        _scene.Resize += (_, _) => Place();
        Place();
    }

    /// <summary>게임 화면은 늘 16:9 (진짜 에뮬레이터처럼).</summary>
    public void Fit(int left, int top, int width)
    {
        Location = new Point(left, top);
        ClientSize = new Size(width, width * 9 / 16);
    }

    private void Place()
    {
        int w = _scene.ClientSize.Width, h = _scene.ClientSize.Height;
        Field.SetBounds((int)(w * 0.05), (int)(h * 0.86), (int)(w * 0.8), 28);
        Send.SetBounds((int)(w * 0.88), (int)(h * 0.85), (int)(w * 0.08), (int)(h * 0.08));
        Send.Invalidate();
        _scene.Invalidate();
    }

    /// <summary>
    /// LD플레이어처럼 클립보드를 다루는 입력칸: 키보드 초점을 받는 순간에만 윈도우 클립보드를 가져가고(조금 늦게 안드로이드에 들어간다),
    /// Ctrl+V 는 그때 가져간 글을 붙인다. 앱이 게임을 앞으로 보낸 뒤에 복사하면 이전에 복사한 글이 붙는다.
    /// </summary>
    public sealed class GuestField : TextBox
    {
        private string _guest = "";

        protected override async void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            string now = Clipboard.GetText();
            await Task.Delay(150);
            _guest = now;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData != (Keys.Control | Keys.V)) return base.ProcessCmdKey(ref msg, keyData);
            SelectedText = _guest;
            return true;
        }
    }

    private sealed class Scene : Panel
    {
        public Scene() => DoubleBuffered = true;

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            using var brush = new LinearGradientBrush(ClientRectangle, Color.FromArgb(40, 52, 72), Color.FromArgb(128, 102, 76), 35f);
            e.Graphics.FillRectangle(brush, ClientRectangle);
        }
    }
}
