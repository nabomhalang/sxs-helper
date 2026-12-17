using System.Runtime.InteropServices;
using Sxs.Core.Layout;

namespace Sxs.Windows.Desktop;

/// <summary>창 크기 · 자리에 쓰는 윈도우 함수들 (단위는 모두 화면 점).</summary>
public static class WindowFrame
{
    public const int WmGetMinMaxInfo = 0x0024;

    /// <summary>창을 누를 때 「앞으로 나올까」 하고 묻는 신호 · 「나오지 말고 누른 것만 받아라」 라는 답.</summary>
    public const int WmMouseActivate = 0x0021, MouseNoActivate = 3;

    private const uint MonitorDefaultToNearest = 2, MonitorPrimary = 1;
    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x80, WsExNoActivate = 0x08000000;

    /// <summary>모니터마다 쓸 수 있는 자리 (작업 표시줄 빼고 · 첫째 = 주 모니터).</summary>
    public static IReadOnlyList<Area> WorkAreas()
    {
        var found = new List<(bool Primary, Area Area)>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info)) found.Add(((info.Flags & MonitorPrimary) != 0, info.Work.ToArea()));
            return true;
        }, IntPtr.Zero);
        return [.. found.OrderByDescending(m => m.Primary).Select(m => m.Area)];
    }

    /// <summary>WM_GETMINMAXINFO: 테두리 없는 창은 그냥 두면 최대화할 때 작업 표시줄까지 덮는다 → 작업 표시줄을 뺀 자리로.</summary>
    public static void FitMaximized(IntPtr window, IntPtr minMaxInfo)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(window, MonitorDefaultToNearest), ref info)) return;
        var at = Marshal.PtrToStructure<MinMaxInfo>(minMaxInfo);
        at.MaxPosition = new Dot { X = info.Work.Left - info.Monitor.Left, Y = info.Work.Top - info.Monitor.Top };
        at.MaxSize = new Dot { X = info.Work.Right - info.Work.Left, Y = info.Work.Bottom - info.Work.Top };
        // 작업 표시줄을 「자동으로 숨기기」 로 쓰면 빈 자리가 없다 → 마우스를 대면 올라올 수 있게 맨 아래 한 줄을 비운다
        if (at.MaxSize.Y == info.Monitor.Bottom - info.Monitor.Top) at.MaxSize.Y--;
        Marshal.StructureToPtr(at, minMaxInfo, false);
    }

    /// <summary>눌러도 앞 창(게임)의 초점을 뺏지 않고, Alt + Tab 목록에도 안 나오는 창으로.</summary>
    public static void MakeQuiet(IntPtr window) =>
        SetWindowLongPtr(window, GwlExStyle, new IntPtr(GetWindowLongPtr(window, GwlExStyle).ToInt64() | WsExToolWindow | WsExNoActivate));

    /// <summary>지금 마우스 자리.</summary>
    public static (int X, int Y) Mouse() => GetCursorPos(out var at) ? (at.X, at.Y) : (0, 0);

    /// <summary>지금 처리하는 메시지가 생긴 순간의 마우스 자리 (버벅여서 늦게 처리해도 누른 그 자리).</summary>
    public static (int X, int Y) MouseThen()
    {
        uint at = GetMessagePos();
        return ((short)(at & 0xFFFF), (short)(at >> 16));
    }

    /// <summary>지금 맨 앞 창 (시험에서 초점을 뺏었나 볼 때).</summary>
    public static (IntPtr Window, string Title) Front()
    {
        var window = GetForegroundWindow();
        var title = new char[200];
        return (window, new string(title, 0, Math.Max(0, GetWindowText(window, title, title.Length))));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Dot
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Box
    {
        public int Left, Top, Right, Bottom;

        public readonly Area ToArea() => new(Left, Top, Right - Left, Bottom - Top);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Box Monitor, Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public Dot Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize;
    }

    private delegate bool MonitorSeen(IntPtr monitor, IntPtr dc, IntPtr box, IntPtr data);

    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorSeen seen, IntPtr data);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Dot at);
    [DllImport("user32.dll")] private static extern uint GetMessagePos();
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetWindowTextW")] private static extern int GetWindowText(IntPtr hwnd, [Out] char[] text, int max);
}
