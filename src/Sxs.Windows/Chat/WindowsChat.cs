using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;
using Sxs.Core.Chat;

namespace Sxs.Windows.Chat;

/// <summary>
/// 채팅 화면이 윈도우에 닿는 곳.
/// - 이전 버전 입력기: HKCU 레지스트리 값 하나 (관리자 권한 없이).
/// - 엔터로 보내기: 저수준 키보드 훅(따로 스레드 · 메시지 루프)으로 「사람이 누른 엔터」 만 보고, 맨 앞 창이 에뮬레이터면
///   잠깐 기다린 뒤 발송 버튼 자리 그림을 찍어 지정할 때와 비슷할 때만 그 자리를 누르고 마우스를 돌려 둔다.
///   엔터는 게임에도 그대로 간다 (한글 마지막 글자를 확정하게). 다른 키는 보지 않고, 키를 적거나 보내지 않는다.
/// </summary>
public sealed class WindowsChat(string imeKeyPath = OldIme.KeyPath) : IChatPlatform, IDisposable
{
    private readonly EnterFilter _filter = new();
    private Thread? _thread;
    private uint _threadId;
    private IntPtr _hook;
    private HookProc? _proc;                // 가비지 컬렉터가 치우지 않게 붙잡아 둔다
    private Func<IReadOnlyDictionary<string, SendSpot>>? _spots;
    private Action<SendNote>? _report;
    private int _busy;                      // 한 번에 하나만 보낸다
    private int _hookError;

    // ───── 이전 버전 입력기 ─────

    public bool? ReadOldIme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(imeKeyPath);
            return key?.GetValue(OldIme.ValueName) is int value && value == 1;
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    public void WriteOldIme(bool on)
    {
        if (on)
        {
            using var key = Registry.CurrentUser.CreateSubKey(imeKeyPath, writable: true);
            key.SetValue(OldIme.ValueName, 1, RegistryValueKind.DWord);
        }
        else
        {
            using var key = Registry.CurrentUser.OpenSubKey(imeKeyPath, writable: true);
            key?.DeleteValue(OldIme.ValueName, throwOnMissingValue: false);
        }
    }

    /// <summary>시험 키를 통째로 지운다 (창 없이 쓰기 시험 뒤 · 진짜 자리는 못 지우게 막음).</summary>
    public void DeleteTestKey()
    {
        if (string.Equals(imeKeyPath, OldIme.KeyPath, StringComparison.OrdinalIgnoreCase) || !imeKeyPath.StartsWith(@"Software\SxsHelperTest", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("시험 키만 지울 수 있어요");
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\SxsHelperTest", throwOnMissingSubKey: false);
    }

    public DateTimeOffset BootTime => DateTimeOffset.Now - TimeSpan.FromMilliseconds(Environment.TickCount64);

    public int WindowsBuild => Environment.OSVersion.Version.Build;

    // ───── 발송 버튼 지정 ─────

    public SpotPick PickAtCursor()
    {
        var old = SetThreadDpiAwarenessContext(PerMonitorV2);
        try
        {
            if (!GetCursorPos(out var p)) return SpotPick.Fail("마우스 자리를 못 읽었어요");
            var top = GetAncestor(WindowFromPoint(p), GaRoot);
            string? emu = EmulatorOf(top);
            if (emu is null) return SpotPick.Fail("마우스가 게임 창 위에 없었어요 · 다시 해 주세요");
            var box = Box(top);
            var spot = SendGate.Spot(p.X, p.Y, box, Capture(p.X, p.Y));
            return spot is null ? SpotPick.Fail("게임 창 크기를 못 읽었어요 · 다시 해 주세요") : new SpotPick(emu, spot, "");
        }
        finally
        {
            if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old);
        }
    }

    // ───── 엔터로 보내기 ─────

    public bool EnterSendRunning => _thread is not null;

    public void StartEnterSend(Func<IReadOnlyDictionary<string, SendSpot>> spots, Action<SendNote> report)
    {
        if (_thread is not null) return;
        _spots = spots;
        _report = report;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            _threadId = GetCurrentThreadId();
            SetThreadDpiAwarenessContext(PerMonitorV2);
            // 메시지 줄을 먼저 만들어 둔다 (멈추기 신호가 줄이 생기기 전에 와서 사라지지 않게)
            PeekMessage(out _, IntPtr.Zero, 0, 0, 0);
            _proc = Callback;
            _hook = SetWindowsHookEx(WhKeyboardLl, _proc, GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero) _hookError = Marshal.GetLastPInvokeError();
            ready.Set();
            if (_hook == IntPtr.Zero) return;
            // 저수준 훅은 건 스레드가 메시지를 받는 동안에만 불린다
            while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        })
        { IsBackground = true, Name = "sxs-enter-send" };
        thread.Start();
        ready.Wait(TimeSpan.FromSeconds(3));
        if (_hook == IntPtr.Zero)
        {
            thread.Join(TimeSpan.FromSeconds(1));
            throw new Win32Exception(_hookError, "키보드 훅을 걸지 못했어요");
        }
        _thread = thread;
    }

    public void StopEnterSend()
    {
        var thread = _thread;
        if (thread is null) return;
        _thread = null;
        PostThreadMessage(_threadId, WmQuit, IntPtr.Zero, IntPtr.Zero);
        thread.Join(TimeSpan.FromSeconds(2));
    }

    public void Dispose() => StopEnterSend();

    private IntPtr Callback(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            // 훅 안에서 난 오류가 밖으로 나가면 앱이 꺼지고 키보드도 잠깐 굳는다 → 무엇이든 여기서 삼킨다
            try
            {
                var k = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
                if (_filter.Accept(k.VkCode, (int)wParam, k.Flags, Environment.TickCount64))
                {
                    var front = GetForegroundWindow();
                    if (EmulatorOf(front) is { } emu && Interlocked.CompareExchange(ref _busy, 1, 0) == 0)
                        _ = Task.Run(() => SendLaterAsync(front, emu));
                }
            }
            catch (Exception)
            {
            }
        }
        return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    private async Task SendLaterAsync(IntPtr front, string emu)
    {
        try
        {
            await Task.Delay(SendGate.DelayMs).ConfigureAwait(false);
            var note = SendNow(front, emu);
            _report?.Invoke(note);
        }
        catch (Exception e) when (e is Win32Exception or ExternalException or ArgumentException or InvalidOperationException)
        {
            _report?.Invoke(new SendNote(emu, SendVerdict.Error, 0, DateTimeOffset.Now));
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    private SendNote SendNow(IntPtr front, string emu)
    {
        var old = SetThreadDpiAwarenessContext(PerMonitorV2);
        try
        {
            if (GetForegroundWindow() != front) return new SendNote(emu, SendVerdict.NotFront, 0, DateTimeOffset.Now);
            var spots = _spots?.Invoke();
            SendSpot? spot = spots is not null && spots.TryGetValue(emu, out var s) ? s : null;
            var check = SendGate.Check(spot, Box(front), Capture);
            // 맨 앞 창과 지정할 때 마우스 밑 창이 다를 수 있다 (한 프로그램이 창을 여럿 띄울 때) → 크기가 맞는 같은 프로그램 창으로 한 번 더
            if (check.Verdict == SendVerdict.Resized && spot is not null)
                foreach (var other in WindowsOfProcess(front))
                {
                    var box = Box(other);
                    if (box.Width != spot.Width || box.Height != spot.Height) continue;
                    check = SendGate.Check(spot, box, Capture);
                    break;
                }
            if (check.Verdict == SendVerdict.Press) Click(check.X, check.Y);
            return new SendNote(emu, check.Verdict, check.Diff, DateTimeOffset.Now);
        }
        finally
        {
            if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old);
        }
    }

    // ───── 창 없이 점검 (누르지 않음) ─────

    /// <summary>켜져 있는 에뮬레이터 창 (보이는 맨 위 창만).</summary>
    public static IReadOnlyList<(string Emulator, IntPtr Handle, WindowBox Box)> EmulatorWindows()
    {
        var old = SetThreadDpiAwarenessContext(PerMonitorV2);
        try
        {
            var list = new List<(string, IntPtr, WindowBox)>();
            EnumWindows((h, _) =>
            {
                if (IsWindowVisible(h) && EmulatorOf(h) is { } emu)
                {
                    var box = Box(h);
                    if (box.Width > 200 && box.Height > 200) list.Add((emu, h, box));
                }
                return true;
            }, IntPtr.Zero);
            return list;
        }
        finally
        {
            if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old);
        }
    }

    /// <summary>저장한 자리를 이 창에서 판단만 한다 (누르지 않음).</summary>
    public static SendCheck Judge(SendSpot? spot, WindowBox box)
    {
        var old = SetThreadDpiAwarenessContext(PerMonitorV2);
        try { return SendGate.Check(spot, box, Capture); }
        finally
        {
            if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old);
        }
    }

    // ───── 윈도우 부품 ─────

    private sealed record ProcessSeen(uint Pid, string? Emu, long At);

    private static ProcessSeen? _lastProcess;      // 훅 스레드 · 보내는 스레드가 같이 쓴다 (통째로 바꿔 끼움)

    private static string? EmulatorOf(IntPtr window)
    {
        if (window == IntPtr.Zero) return null;
        GetWindowThreadProcessId(window, out uint pid);
        var last = _lastProcess;
        long now = Environment.TickCount64;
        if (last is not null && last.Pid == pid && now - last.At < 5000) return last.Emu;
        string? name = null;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            name = process.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
        {
        }
        string? emu = ChatEmulators.FromProcess(name);
        _lastProcess = new ProcessSeen(pid, emu, now);
        return emu;
    }

    private static List<IntPtr> WindowsOfProcess(IntPtr window)
    {
        GetWindowThreadProcessId(window, out uint pid);
        var list = new List<IntPtr>();
        EnumWindows((h, _) =>
        {
            if (h != window && IsWindowVisible(h))
            {
                GetWindowThreadProcessId(h, out uint other);
                if (other == pid) list.Add(h);
            }
            return true;
        }, IntPtr.Zero);
        return list;
    }

    private static WindowBox Box(IntPtr window) =>
        GetWindowRect(window, out var r) ? new WindowBox(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top) : default;

    /// <summary>화면 좌표 (x, y) 둘레 13×13 그림 (RGB · 마우스 포인터는 안 찍힘).</summary>
    private static byte[] Capture(int x, int y)
    {
        using var bitmap = new Bitmap(SendGate.Side, SendGate.Side, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bitmap))
            g.CopyFromScreen(x - SendGate.Half, y - SendGate.Half, 0, 0, new Size(SendGate.Side, SendGate.Side));
        var data = new byte[SendGate.PatchBytes];
        int i = 0;
        for (int yy = 0; yy < SendGate.Side; yy++)
            for (int xx = 0; xx < SendGate.Side; xx++)
            {
                var c = bitmap.GetPixel(xx, yy);
                data[i++] = c.R;
                data[i++] = c.G;
                data[i++] = c.B;
            }
        return data;
    }

    /// <summary>그 자리를 왼쪽 단추로 한 번 누르고 마우스를 원래 자리로.</summary>
    private static void Click(int x, int y)
    {
        GetCursorPos(out var old);
        SetCursorPos(x, y);
        Thread.Sleep(25);
        mouse_event(MouseLeftDown, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(50);
        mouse_event(MouseLeftUp, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(60);
        SetCursorPos(old.X, old.Y);
    }

    private const int WhKeyboardLl = 13;
    private const uint WmQuit = 0x0012;
    private const uint GaRoot = 2;
    private const uint MouseLeftDown = 0x0002;
    private const uint MouseLeftUp = 0x0004;
    private static readonly IntPtr PerMonitorV2 = new(-4);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct { public uint VkCode, ScanCode, Flags, Time; public IntPtr Extra; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg { public IntPtr Hwnd; public uint Message; public IntPtr WParam, LParam; public uint Time; public Point Pt; public uint Private; }

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookProc fn, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern int GetMessage(out Msg msg, IntPtr hwnd, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool PeekMessage(out Msg msg, IntPtr hwnd, uint min, uint max, uint remove);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref Msg msg);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref Msg msg);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc fn, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
}
