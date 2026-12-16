using System.ComponentModel;
using System.Runtime.InteropServices;
using Sxs.Core.Chat;

namespace Sxs.Windows.Chat;

/// <summary>
/// 한글 입력칸이 윈도우에 닿는 곳: Alt + Enter 맡기(게임이 맨 앞일 때만) · 게임 창으로 돌아가기 · 클립보드에 쓰기 · Ctrl+V.
/// 단축키는 윈도우에 맡겨 둔 것(RegisterHotKey)이라 다른 키는 보지 않는다. 클립보드는 쓰기만 하고 읽지 않는다.
/// </summary>
public sealed partial class WindowsChat
{
    private Thread? _barThread;
    private uint _barThreadId;

    public void StartBarKey(Action<BarGame> pressed, Action<string> problem)
    {
        if (_barThread is not null) return;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() => BarKeyLoop(pressed, problem, ready)) { IsBackground = true, Name = "sxs-korean-bar" };
        thread.Start();
        ready.Wait(TimeSpan.FromSeconds(3));
        _barThread = thread;
    }

    public void StopBarKey()
    {
        var thread = _barThread;
        if (thread is null) return;
        _barThread = null;
        PostThreadMessage(_barThreadId, WmQuit, IntPtr.Zero, IntPtr.Zero);
        thread.Join(TimeSpan.FromSeconds(2));
    }

    /// <summary>맨 앞 창이 바뀔 때마다 게임이면 Alt + Enter 를 맡고, 아니면 놓는다 (다른 프로그램에서는 원래대로 쓰게).</summary>
    private void BarKeyLoop(Action<BarGame> pressed, Action<string> problem, ManualResetEventSlim ready)
    {
        _barThreadId = GetCurrentThreadId();
        PeekMessage(out _, IntPtr.Zero, 0, 0, 0);      // 멈추기 신호가 올 메시지 줄을 먼저 만든다
        ready.Set();
        bool held = false;
        string said = "";

        void Refresh()
        {
            var front = GetForegroundWindow();
            if (front == IntPtr.Zero) return;      // 창이 바뀌는 사이에는 「맨 앞 없음」 이다 → 그대로 두고 조금 뒤에 다시 본다
            bool want = EmulatorOf(front) is not null;
            if (want && !held) held = RegisterHotKey(IntPtr.Zero, BarKeyId, ModAlt | ModNoRepeat, EnterFilter.VkReturn);
            else if (!want && held)
            {
                UnregisterHotKey(IntPtr.Zero, BarKeyId);
                held = false;
            }
            string now = want && !held ? "Alt + Enter 를 다른 프로그램이 쓰고 있어요" : "";
            // 게임이 앞에 없을 때는 모르는 것 → 마지막으로 알게 된 까닭을 그대로 둔다
            if (!want || now == said) return;
            said = now;
            problem(now);
        }

        // 신호를 놓쳐도 1초 안에는 맞춘다. 바뀐 신호는 다 바뀌기 전에 올 때가 있어서(그때 물으면 옛 창이거나 없음) 잠깐은 촘촘히 다시 본다
        var timer = SetTimer(IntPtr.Zero, UIntPtr.Zero, SlowLookMs, IntPtr.Zero);
        int quick = 0;
        WinEventProc changed = (_, _, _, _, _, _, _) =>
        {
            Refresh();
            quick = QuickLooks;
            timer = SetTimer(IntPtr.Zero, timer, QuickLookMs, IntPtr.Zero);
        };
        var hook = SetWinEventHook(EventSystemForeground, EventSystemForeground, IntPtr.Zero, changed, 0, 0, 0);
        try
        {
            Refresh();
            while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                if (msg.Message == WmTimer)
                {
                    Refresh();
                    if (quick > 0 && --quick == 0) timer = SetTimer(IntPtr.Zero, timer, SlowLookMs, IntPtr.Zero);
                }
                else if (msg.Message == WmHotKey)
                {
                    var front = GetForegroundWindow();
                    if (EmulatorOf(front) is { } emu) pressed(new BarGame(front, emu));
                }
                else
                {
                    TranslateMessage(ref msg);
                    DispatchMessage(ref msg);
                }
            }
        }
        finally
        {
            if (held) UnregisterHotKey(IntPtr.Zero, BarKeyId);
            KillTimer(IntPtr.Zero, timer);
            if (hook != IntPtr.Zero) UnhookWinEvent(hook);
            GC.KeepAlive(changed);
        }
    }

    public (WindowBox Game, WindowBox Work) BarPlace(BarGame game)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfo(MonitorFromWindow(game.Window, MonitorDefaultToNearest), ref info);
        var w = info.Work;
        return (Box(game.Window), new WindowBox(w.Left, w.Top, w.Right - w.Left, w.Bottom - w.Top));
    }

    public void FocusGame(BarGame game) => SetForegroundWindow(game.Window);

    /// <summary>입력칸 창을 Alt+Tab 목록 · 작업 표시줄에서 뺀다.</summary>
    public static void MakeToolWindow(IntPtr window) =>
        SetWindowLongPtr(window, GwlExStyle, new IntPtr(GetWindowLongPtr(window, GwlExStyle).ToInt64() | WsExToolWindow));

    public async Task<SendNote> SendTextAsync(BarGame game, string text, SendSpot? spot)
    {
        SendNote Done(SendVerdict verdict, double diff = 0) => new(game.EmulatorId, verdict, diff, DateTimeOffset.Now, ByBar: true);
        // 엔터로 보내기가 지금 누르는 중이면 끝날 때까지
        for (int i = 0; Interlocked.CompareExchange(ref _busy, 1, 0) != 0; i++)
        {
            if (i >= 40) return Done(SendVerdict.Error);
            await Task.Delay(50).ConfigureAwait(false);
        }
        try
        {
            if (!await CopyTextAsync(text).ConfigureAwait(false)) return Done(SendVerdict.Error);
            await Task.Delay(KoreanBarPlan.FocusMs).ConfigureAwait(false);
            // 아직 누르고 있는 키와 섞이면 Ctrl+V 가 다른 단축키가 된다
            for (int i = 0; i < 40 && Array.Exists(HeldKeys, k => GetAsyncKeyState(k) < 0); i++) await Task.Delay(25).ConfigureAwait(false);
            if (!SameProcess(GetForegroundWindow(), game.Window)) return Done(SendVerdict.NotFront);
            if (IsElevatedAboveUs(game.Window)) return Done(SendVerdict.Elevated);
            await PasteKeysAsync().ConfigureAwait(false);
            if (spot is null) return Done(SendVerdict.NoSpot);

            await Task.Delay(KoreanBarPlan.PasteMs).ConfigureAwait(false);
            var note = Done(SendVerdict.Error);
            for (int attempt = 0; attempt < KoreanBarPlan.Tries; attempt++)
            {
                if (attempt > 0) await Task.Delay(KoreanBarPlan.RetryMs).ConfigureAwait(false);
                var front = GetForegroundWindow();
                if (!SameProcess(front, game.Window)) return Done(SendVerdict.NotFront);
                note = SendNow(front, spot, game.EmulatorId) with { ByBar = true };
                if (note.Verdict != SendVerdict.Different) break;
            }
            return note;
        }
        catch (Exception e) when (e is Win32Exception or ExternalException or ArgumentException or InvalidOperationException)
        {
            return Done(SendVerdict.Error);
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    /// <summary>Ctrl 누름 → V → Ctrl 뗌 (에뮬레이터가 Ctrl 을 따로 보고 있어도 되게 진짜 순서대로).</summary>
    private static async Task PasteKeysAsync()
    {
        foreach (var (key, up) in new[] { (VkControl, false), (VkV, false), (VkV, true), (VkControl, true) })
        {
            keybd_event(key, (byte)MapVirtualKey(key, 0), up ? KeyUp : 0, UIntPtr.Zero);
            await Task.Delay(30).ConfigureAwait(false);
        }
    }

    /// <summary>클립보드에 글을 쓴다. 다른 프로그램이 잡고 있으면 조금씩 기다려 본다 (모두 1초).</summary>
    private static async Task<bool> CopyTextAsync(string text)
    {
        for (int i = 0; i < 20; i++)
        {
            if (TryCopyText(text)) return true;
            await Task.Delay(50).ConfigureAwait(false);
        }
        return false;
    }

    private static bool TryCopyText(string text)
    {
        if (!OpenClipboard(IntPtr.Zero)) return false;
        try
        {
            if (!EmptyClipboard()) return false;
            // 클립보드에 넘기는 기억 자리는 「옮길 수 있는」 것이어야 한다. 넘긴 뒤에는 윈도우 것 → 실패했을 때만 푼다
            var memory = GlobalAlloc(GmemMoveable, (nuint)((text.Length + 1) * sizeof(char)));
            if (memory == IntPtr.Zero) return false;
            var at = GlobalLock(memory);
            if (at != IntPtr.Zero)
            {
                Marshal.Copy((text + '\0').ToCharArray(), 0, at, text.Length + 1);
                GlobalUnlock(memory);
                if (SetClipboardData(CfUnicodeText, memory) != IntPtr.Zero) return true;
            }
            GlobalFree(memory);
            return false;
        }
        finally
        {
            CloseClipboard();
        }
    }

    private static bool SameProcess(IntPtr a, IntPtr b)
    {
        if (a == IntPtr.Zero || b == IntPtr.Zero) return false;
        GetWindowThreadProcessId(a, out uint pa);
        GetWindowThreadProcessId(b, out uint pb);
        return pa != 0 && pa == pb;
    }

    /// <summary>그 창이 관리자 권한으로 켜져 있고 우리는 아니다 → 윈도우가 우리가 넣는 키 · 마우스를 소리 없이 버린다.</summary>
    private static bool IsElevatedAboveUs(IntPtr window)
    {
        if (Environment.IsPrivilegedProcess) return false;
        GetWindowThreadProcessId(window, out uint pid);
        var process = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (process == IntPtr.Zero) return false;
        try
        {
            // 권한 있는 프로세스의 토큰은 권한 없이는 못 연다 (접근 거부 = 5)
            if (!OpenProcessToken(process, TokenQuery, out var token)) return Marshal.GetLastPInvokeError() == 5;
            try { return GetTokenInformation(token, TokenElevation, out int elevated, sizeof(int), out _) && elevated != 0; }
            finally { CloseHandle(token); }
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private const int BarKeyId = 0x5358;
    private const uint SlowLookMs = 1000;
    private const uint QuickLookMs = 40;
    private const int QuickLooks = 12;          // 0.5초쯤
    private const uint ModAlt = 0x0001;
    private const uint ModNoRepeat = 0x4000;
    private const uint WmTimer = 0x0113;
    private const uint WmHotKey = 0x0312;
    private const uint EventSystemForeground = 3;
    private const uint MonitorDefaultToNearest = 2;
    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x80;
    private const byte VkControl = 0x11;
    private const byte VkV = 0x56;
    private const uint KeyUp = 2;
    private const uint CfUnicodeText = 13;
    private const uint GmemMoveable = 2;
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint TokenQuery = 8;
    private const int TokenElevation = 20;

    /// <summary>엔터 · Shift · Ctrl · Alt · 윈도우 키.</summary>
    private static readonly int[] HeldKeys = [0x0D, 0x10, 0x11, 0x12, 0x5B, 0x5C];

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }

    private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc fn, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern UIntPtr SetTimer(IntPtr hwnd, UIntPtr id, uint ms, IntPtr fn);
    [DllImport("user32.dll")] private static extern bool KillTimer(IntPtr hwnd, UIntPtr id);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll")] private static extern bool EmptyClipboard();
    [DllImport("user32.dll")] private static extern IntPtr SetClipboardData(uint format, IntPtr memory);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(uint flags, nuint bytes);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr memory);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr memory);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr memory);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll")] private static extern bool GetTokenInformation(IntPtr token, int kind, out int value, int length, out int needed);
}
