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
/// 채팅 화면이 윈도우에 닿는 곳 (한글 입력칸 쪽은 WindowsChat.Bar.cs).
/// - 이전 버전 입력기: HKCU 레지스트리 값 하나 (관리자 권한 없이).
/// - 엔터로 보내기: 저수준 키보드 훅(따로 스레드 · 메시지 루프)으로 「사람이 누른 엔터」 만 보고, 맨 앞 창이 에뮬레이터면
///   잠깐 기다린 뒤 발송 버튼 자리 그림을 찍어 지정할 때와 비슷할 때만 그 자리를 누르고 마우스를 돌려 둔다.
///   엔터는 게임에도 그대로 간다 (한글 마지막 글자를 확정하게). 다른 키는 보지 않고, 키를 적거나 보내지 않는다.
/// </summary>
public sealed partial class WindowsChat(string imeKeyPath = OldIme.KeyPath) : IChatPlatform, IDisposable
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
            // 게임 그림 자리: 그리는 창을 통째로 찍어서 둘레 검은 띠를 뺀다 (전체 화면이면 위아래 · 좌우 띠)
            if (HostOf(top) is not { } host) return SpotPick.Fail("게임 화면을 못 찾았어요 · 다시 해 주세요");
            if (GameArea.FindContent(host, CaptureRect(host.Left, host.Top, host.Width, host.Height)) is not { } screen)
                return SpotPick.Fail("게임 화면이 너무 어두워요 · 채팅창을 연 채로 다시 해 주세요");
            if (p.X < screen.Left || p.Y < screen.Top || p.X >= screen.Left + screen.Width || p.Y >= screen.Top + screen.Height)
                return SpotPick.Fail("마우스가 게임 화면 밖에 있었어요 · 다시 해 주세요");
            int side = SendGate.RegionSide(screen.Height);
            var (left, topY) = SendGate.RegionOrigin(p.X, p.Y, side);
            var spot = SendGate.Spot(p.X, p.Y, screen, CaptureRect(left, topY, side, side));
            return spot is null ? SpotPick.Fail("게임 화면이 너무 작아요 · 창을 키우고 다시 해 주세요") : new SpotPick(emu, spot, "");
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

    public void Dispose()
    {
        StopEnterSend();
        StopBarKey();
    }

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
        var spots = _spots?.Invoke();
        return SendNow(front, spots is not null && spots.TryGetValue(emu, out var s) ? s : null, emu);
    }

    private static SendNote SendNow(IntPtr front, SendSpot? spot, string emu)
    {
        var old = SetThreadDpiAwarenessContext(PerMonitorV2);
        try
        {
            if (GetForegroundWindow() != front) return new SendNote(emu, SendVerdict.NotFront, 0, DateTimeOffset.Now);
            var check = Judge(spot, HostOf(front));
            if (check.Verdict == SendVerdict.Press) Click(check.X, check.Y);
            return new SendNote(emu, check.Verdict, check.Diff, DateTimeOffset.Now);
        }
        finally
        {
            if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old);
        }
    }

    // ───── 창 없이 점검 (누르지 않음) ─────

    /// <summary>켜져 있는 에뮬레이터 창 (보이는 맨 위 창만) · 그 창의 게임을 그리는 창 (못 찾으면 null).</summary>
    public static IReadOnlyList<(string Emulator, IntPtr Handle, WindowBox Box, WindowBox? Host)> EmulatorWindows()
    {
        var old = SetThreadDpiAwarenessContext(PerMonitorV2);
        try
        {
            var list = new List<(string, IntPtr, WindowBox, WindowBox?)>();
            EnumWindows((h, _) =>
            {
                if (IsWindowVisible(h) && EmulatorOf(h) is { } emu)
                {
                    var box = Box(h);
                    if (box.Width > 200 && box.Height > 200) list.Add((emu, h, box, HostOf(h)));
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

    /// <summary>그리는 창을 찍어서 검은 띠를 뺀 게임 그림 자리 (점검용 · 찍은 그림은 남기지 않음).</summary>
    public static WindowBox? ScanScreen(WindowBox host)
    {
        var old = SetThreadDpiAwarenessContext(PerMonitorV2);
        try { return GameArea.FindContent(host, CaptureRect(host.Left, host.Top, host.Width, host.Height)); }
        finally
        {
            if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old);
        }
    }

    /// <summary>저장한 자리를 그 게임을 그리는 창에서 판단만 한다 (누르지 않음).</summary>
    public static SendCheck Judge(SendSpot? spot, WindowBox? host)
    {
        var old = SetThreadDpiAwarenessContext(PerMonitorV2);
        try
        {
            return SendGate.Check(spot, host, (x, y, side) =>
            {
                var (left, top) = SendGate.RegionOrigin(x, y, side);
                return CaptureRect(left, top, side, side);
            });
        }
        finally
        {
            if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old);
        }
    }

    /// <summary>
    /// 게임을 그리는 창: 같은 프로그램의 보이는 맨 위 창들과 그 안의 창 가운데 가장 큰 것
    /// (블루스택 BlueStacksApp · LD RenderWindow — 제목 줄 · 옆 단추 줄은 빠진다). 안쪽 창이 없으면 맨 위 창의 안쪽 자리.
    /// </summary>
    private static WindowBox? HostOf(IntPtr top)
    {
        GetWindowThreadProcessId(top, out uint pid);
        WindowBox? best = null;
        long bestArea = 0;
        void Consider(WindowBox box)
        {
            long area = (long)box.Width * box.Height;
            if (box.Width >= SendGate.MinScreen && box.Height >= SendGate.MinScreen && area > bestArea)
            {
                best = box;
                bestArea = area;
            }
        }
        var tops = new List<IntPtr> { top };
        EnumWindows((h, _) =>
        {
            if (h != top && IsWindowVisible(h))
            {
                GetWindowThreadProcessId(h, out uint other);
                if (other == pid) tops.Add(h);
            }
            return true;
        }, IntPtr.Zero);
        foreach (var t in tops)
        {
            bool any = false;
            EnumChildWindows(t, (c, _) =>
            {
                if (IsWindowVisible(c))
                {
                    any = true;
                    Consider(Box(c));
                }
                return true;
            }, IntPtr.Zero);
            if (!any && ClientBox(t) is { } client) Consider(client);
        }
        return best;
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

    private static WindowBox Box(IntPtr window) =>
        GetWindowRect(window, out var r) ? new WindowBox(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top) : default;

    private static WindowBox? ClientBox(IntPtr window)
    {
        if (!GetClientRect(window, out var r)) return null;
        var origin = new Point { X = 0, Y = 0 };
        if (!ClientToScreen(window, ref origin)) return null;
        return new WindowBox(origin.X, origin.Y, r.Right - r.Left, r.Bottom - r.Top);
    }

    /// <summary>화면 좌표 그 자리를 찍은 그림 (RGB · 한 줄 width*3 · 마우스 포인터는 안 찍힘).</summary>
    private static byte[] CaptureRect(int left, int top, int width, int height)
    {
        using var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bitmap))
            g.CopyFromScreen(left, top, 0, 0, new Size(width, height));
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var row = new byte[data.Stride];
            var output = new byte[width * height * 3];
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, data.Stride);
                for (int x = 0; x < width; x++)
                {
                    // 메모리에는 B · G · R 차례
                    int i = x * 3, o = (y * width + x) * 3;
                    output[o] = row[i + 2];
                    output[o + 1] = row[i + 1];
                    output[o + 2] = row[i];
                }
            }
            return output;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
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
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc fn, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hwnd, ref Point p);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
}
