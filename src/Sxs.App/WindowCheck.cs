using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Sxs.Core;
using Sxs.Core.Layout;
using Sxs.App.Updates;
using Sxs.Core.People;
using Sxs.Core.Run;
using Sxs.Core.Updates;
using Sxs.Windows.Desktop;

namespace Sxs.App;

/// <summary>
/// --window-check 폴더: 진짜 창 · 진짜 마우스로 크기 바꾸기 · 최대화 · 작은 창을 해 본다 (매크로는 가짜 · 설정은 임시 폴더).
/// 마우스가 움직이고 창이 뜨므로 쓰는 중인 컴퓨터에서는 돌리지 않는다.
/// </summary>
internal static partial class Headless
{
    private static int WindowCheck(string[] args)
    {
        var dir = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : null;
        if (dir is null) { Say("usage: --window-check <폴더>"); return 2; }
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(Path.GetTempPath(), "sxs-window-" + Guid.NewGuid().ToString("N"));
        MainWindow.AskEmulator = false;
        var app = Program.CreateApp();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        int code = 1;
        app.Startup += async (_, _) =>
        {
            // 크기를 잡고 있는 동안 창 스레드는 윈도우의 끌기 안에 들어가 있다 → 마우스는 다른 스레드에서 움직인다
            try { code = await Task.Run(() => new WindowCheckRun(app, temp, dir).Run()); }
            catch (Exception e) { Say($"error {e.GetType().Name}: {e.Message} {e.StackTrace}"); }
            app.Shutdown();
        };
        app.Run();
        try { Directory.Delete(temp, recursive: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return code;
    }

    private sealed class WindowCheckRun(Application app, string temp, string dir)
    {
        private const double Shade = 14;
        private readonly SettingsStore _store = new(Path.Combine(temp, "settings.json"));
        private readonly ManualResetEventSlim _hold = new();
        private MainWindow _window = null!;
        private MacroHost _host = null!;
        private double _scale = 1;
        private int _failed;

        public int Run()
        {
            Open("running");
            var work = Ui(() => WindowFrame.WorkAreas()[0]);
            Say($"work={work.Width}x{work.Height} scale={_scale}");
            var at = Seen();
            Check("open", Math.Abs(at.Width - Math.Min(WindowShape.DefaultWidth, work.Width / _scale - 8)) < 2 && at.X >= 0 && at.Bottom <= work.Height / _scale, $"{at}");

            // 크기: 오른쪽 · 아래 · 왼쪽 위 모서리를 진짜 마우스로
            Drag(Edge(at.Right - 2, at.Y + 300), Edge(at.X + 820, at.Y + 300));
            at = Seen();
            Check("right edge", Math.Abs(at.Width - 820) < 12, $"{at} {Ui(_window.DescribeLayout)}");
            Check("rail", Ui(_window.DescribeLayout).StartsWith("rail=True narrow=False", StringComparison.Ordinal), Ui(_window.DescribeLayout));
            Shot("window-two");
            // 계산기는 이 폭에서도 한 줄이라 화면째 굴러간다 (안쪽 칸 위에서도)
            Ui(() => { _window.Press("calc"); _window.Press("calc:type:level=95"); });
            Wheel(Edge(at.X + at.Width / 2, at.Y + 300), -360);
            double calc = Ui(() => _window.PageCalc.VerticalOffset);
            Check("calc wheel", calc > 20, $"0 → {calc}");
            Shot("window-calc");
            Ui(() => _window.Press("dungeon"));
            Drag(Edge(at.Right - 2, at.Bottom - 2), Edge(at.X + 200, at.Y + 200));
            at = Seen();
            Check("smallest", Math.Abs(at.Width - WindowShape.MinWidth) < 2 && Math.Abs(at.Height - WindowShape.MinHeight) < 2, $"{at}");
            Check("narrow", Ui(_window.DescribeLayout).StartsWith("rail=True narrow=True", StringComparison.Ordinal), Ui(_window.DescribeLayout));
            Shot("window-small");
            // 좁으면 화면째 휠로 굴러간다 (안쪽 칸 위에서도)
            double before = Ui(() => _window.PageDungeon.VerticalOffset);
            Wheel(Edge(at.X + at.Width / 2, at.Y + 300), -360);
            double after = Ui(() => _window.PageDungeon.VerticalOffset);
            Wheel(Edge(at.X + at.Width / 2, at.Y + 300), -360);
            double more = Ui(() => _window.PageDungeon.VerticalOffset);
            Check("wheel", before == 0 && after > 20 && more > after, $"{before} → {after} → {more}");
            Shot("window-small-scrolled");

            // 옮기기 · 왼쪽 위 모서리로 키우기 · 최대화
            Drag(Edge(at.X + 250, at.Y + 30), Edge(at.X + 450, at.Y + 130));
            var moved = Seen();
            Check("move", Math.Abs(moved.X - at.X - 200) < 5 && Math.Abs(moved.Y - at.Y - 100) < 5 && moved.Width == at.Width, $"{at} → {moved}");
            at = moved;
            Drag(Edge(at.X + 2, at.Y + 2), Edge(at.X - 150, at.Y - 60));
            moved = Seen();
            Check("top left corner", Math.Abs(moved.Width - at.Width - 152) < 6 && Math.Abs(moved.Height - at.Height - 62) < 6 && Math.Abs(moved.Right - at.Right) < 3, $"{at} → {moved}");
            Thread.Sleep(1200);
            Check("remembered", _store.Load().Window.Main is { } kept && Math.Abs(kept.X - moved.X) < 2 && Math.Abs(kept.Width - moved.Width) < 2, $"{_store.Load().Window}");
            Click(Edge(moved.X + 250, moved.Y + 30), 2);
            Check("maximized", Ui(() => _window.WindowState) == WindowState.Maximized && Near(Rect(_window), work, 1.5), $"{Ui(() => _window.WindowState)} {Rect(_window)} work={work} {Ui(_window.DescribeLayout)}");
            Shot("window-max");
            Drag(new(work.Width * 0.5, 30 * _scale), new(work.Width * 0.5 - 40, 150 * _scale));
            var back = Seen();
            Check("drag to restore", Ui(() => _window.WindowState) == WindowState.Normal && Math.Abs(back.Width - moved.Width) < 3 && Math.Abs(back.Height - moved.Height) < 3
                && back.X < work.Width / _scale * 0.5 - 40 && back.Right > work.Width / _scale * 0.5 - 40, $"{Ui(() => _window.WindowState)} {back}");

            Mini(work);

            // 다시 켜면 그 크기 · 자리로
            Ui(() => _window.Press("max"));
            Thread.Sleep(300);
            Ui(_window.Close);
            var saved = _store.Load().Window;
            Check("saved", saved is { Maximized: true, Main: { } m } && Math.Abs(m.Width - back.Width) < 3, $"{saved}");
            Open("idle");
            Check("opened again", Ui(() => _window.WindowState) == WindowState.Maximized && Near(Rect(_window), work, 1.5), $"{Ui(() => _window.WindowState)} {Rect(_window)}");
            Ui(() => _window.Press("max"));
            Thread.Sleep(300);
            at = Seen();
            Check("normal again", Math.Abs(at.Width - back.Width) < 3 && Math.Abs(at.Height - back.Height) < 3, $"{at}");
            Ui(_window.Close);
            _hold.Set();
            Say(_failed == 0 ? "result ok" : $"result {_failed} failed");
            return _failed == 0 ? 0 : 1;
        }

        private void Mini(Area work)
        {
            // 게임 대신 화면을 덮는 창 (작은 창을 눌러도 이 창이 앞에 남아야 한다)
            var game = Ui(() =>
            {
                var g = new Window { Title = "game", WindowStyle = WindowStyle.None, Background = Brushes.DarkSlateGray, Left = 0, Top = 0, Width = work.Width / _scale, Height = work.Height / _scale - 2, ShowActivated = false };
                g.Show();
                _window.Activate();
                return g;
            });
            var handle = Ui(() => new WindowInteropHelper(game).Handle);
            string Now() => Ui(_window.DescribeMini);
            bool Front() => WindowFrame.Front().Window == handle;

            Ui(() => _window.WindowState = WindowState.Minimized);
            Thread.Sleep(400);
            Check("no mini unless asked", Now().StartsWith("mini=none", StringComparison.Ordinal), Now());
            Ui(() => _window.WindowState = WindowState.Normal);
            Thread.Sleep(400);

            // 제목 줄의 작은 창 단추 (스위치는 꺼진 채)
            Ui(() => { _window.Activate(); });
            Thread.Sleep(500);
            var button = Ui(() => _window.MiniBtn.PointToScreen(new Point(14, 14)));
            Click(button);
            Thread.Sleep(500);
            Check("mini button", Now().StartsWith("mini=True tone=Run", StringComparison.Ordinal) && Now().Contains("main=Minimized", StringComparison.Ordinal), Now());
            var box = Rect(_window.Mini!);
            Check("top right", Math.Abs(box.Right - 16 * _scale - (work.Right - 16 * _scale)) < 3 && Math.Abs(box.Y + 16 * _scale - (work.Y + 16 * _scale)) < 3, $"{box}");
            Ui(() => { game.Activate(); });
            Thread.Sleep(300);
            Screen("mini-over-game", box);
            var card = Ui(() => _window.Mini!.OnScreen("card"));
            Check("stays on top", Front() && WindowFromPoint(new Dot { X = (int)card.X, Y = (int)card.Y }) == Ui(() => new WindowInteropHelper(_window.Mini!).Handle), $"front={Front()} [{WindowFrame.Front().Title}]");

            // 끌어서 옮기기
            Drag(card, new(card.X - 300 * _scale, card.Y + 200 * _scale));
            var there = Rect(_window.Mini!);
            Check("mini dragged", Math.Abs(there.X - box.X + 300 * _scale) < 4 && Math.Abs(there.Y - box.Y - 200 * _scale) < 4 && Front(), $"{box} → {there} front={Front()} [{WindowFrame.Front().Title}]");
            // 창이 잠깐 버벅여서 누른 것을 늦게 처리해도, 잡은 자리 그대로 따라온다
            card = new(card.X - 300 * _scale, card.Y + 200 * _scale);
            app.Dispatcher.BeginInvoke(() => Thread.Sleep(400));
            Drag(card, new(card.X + 120 * _scale, card.Y + 60 * _scale));
            var late = Rect(_window.Mini!);
            Check("mini dragged late", Math.Abs(late.X - there.X - 120 * _scale) < 4 && Math.Abs(late.Y - there.Y - 60 * _scale) < 4 && Front(), $"{there} → {late} front={Front()}");
            there = late;
            // 멈추기
            Click(Ui(() => _window.Mini!.OnScreen("act")));
            Check("mini stopping", Now().Contains("멈추는 중이에요", StringComparison.Ordinal) && Front(), $"{Now()} front={Front()} [{WindowFrame.Front().Title}]");
            _hold.Set();        // 가짜 매크로가 하던 동작을 끝냄
            for (int i = 0; i < 40 && _host.Running; i++) Thread.Sleep(50);
            Thread.Sleep(200);
            Check("mini stop", !_host.Running && Now().Contains("button=[던전 시작하기]", StringComparison.Ordinal) && Front(), $"{Now()} front={Front()} [{WindowFrame.Front().Title}]");
            Screen("mini-stopped", there);
            // 닫기 → 큰 창은 최소화된 채 · 다시 띄우면 옮긴 자리에
            Click(Ui(() => _window.Mini!.OnScreen("hide")));
            Thread.Sleep(200);
            Check("mini closed", Now().StartsWith("mini=False", StringComparison.Ordinal) && Now().Contains("main=Minimized", StringComparison.Ordinal) && Front(), $"{Now()} front={Front()} [{WindowFrame.Front().Title}]");
            Ui(() => { _window.WindowState = WindowState.Normal; _window.Press("mini-toggle"); });
            Thread.Sleep(400);
            Ui(() => _window.WindowState = WindowState.Minimized);
            Thread.Sleep(400);
            Check("mini by switch", Now().StartsWith("mini=True", StringComparison.Ordinal) && Near(Rect(_window.Mini!), there, 2) && _store.Load().Window.MiniOnMinimize, $"{Now()} {Rect(_window.Mini!)}");
            // 크게 열기
            Click(Ui(() => _window.Mini!.OnScreen("open")));
            Thread.Sleep(500);
            Check("mini open", Now().StartsWith("mini=False", StringComparison.Ordinal) && Now().Contains("main=Normal", StringComparison.Ordinal), Now());
            // 두 번 눌러서도
            Ui(() => _window.WindowState = WindowState.Minimized);
            Thread.Sleep(400);
            Click(Ui(() => _window.Mini!.OnScreen("card")), 2);
            Thread.Sleep(500);
            Check("mini double click", Now().StartsWith("mini=False", StringComparison.Ordinal) && Now().Contains("main=Normal", StringComparison.Ordinal), Now());
            Ui(() => { _window.Press("mini-toggle"); game.Close(); _window.Activate(); });
            Thread.Sleep(300);
        }

        private void Open(string macro)
        {
            Ui(() =>
            {
                var files = GameFiles.Load();
                var settings = _store.Load() with { LastRunVersion = AppInfo.Version, CheckUpdatesOnStart = false };
                _host = DemoHost(macro, files, _hold);
                _window = new MainWindow(_store, settings, new UpdateFlow(new NoUpdater()), _host, files, new PeopleStore(Path.Combine(temp, "people")), animate: false);
                _window.Show();
                _window.Activate();
                _scale = VisualTreeHelper.GetDpi(_window).DpiScaleX;
            });
            Thread.Sleep(600);
        }

        private T Ui<T>(Func<T> what) => app.Dispatcher.Invoke(what);

        private void Ui(Action what) => app.Dispatcher.Invoke(what);

        private void Check(string what, bool ok, string now)
        {
            if (!ok)
            {
                _failed++;
                Screen("fail-" + what.Replace(' ', '-'), null);
            }
            Say($"{(ok ? "" : "FAIL ")}{what}: {now}");
        }

        /// <summary>보이는 창의 자리 (그림자 빼고 · 창의 단위).</summary>
        private Area Seen() => Ui(() => new Area(_window.Left + Shade, _window.Top + Shade, _window.ActualWidth - 2 * Shade, _window.ActualHeight - 2 * Shade));

        private Point Edge(double x, double y) => new(x * _scale, y * _scale);

        private Area Rect(Window window)
        {
            GetWindowRect(Ui(() => new WindowInteropHelper(window).Handle), out var r);
            return new Area(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        }

        private static bool Near(Area a, Area b, double off) => Math.Abs(a.X - b.X) <= off && Math.Abs(a.Y - b.Y) <= off && Math.Abs(a.Right - b.Right) <= off && Math.Abs(a.Bottom - b.Bottom) <= off;

        private static void Drag(Point from, Point to)
        {
            SetCursorPos((int)from.X, (int)from.Y);
            Thread.Sleep(120);
            mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
            Thread.Sleep(120);
            for (int i = 1; i <= 12; i++)
            {
                SetCursorPos((int)(from.X + (to.X - from.X) * i / 12), (int)(from.Y + (to.Y - from.Y) * i / 12));
                Thread.Sleep(25);
            }
            Thread.Sleep(150);
            mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
            Thread.Sleep(350);
        }

        private static void Click(Point at, int times = 1)
        {
            Thread.Sleep(600);      // 앞 누르기와 이어져 두 번 누른 것이 되지 않게
            SetCursorPos((int)at.X, (int)at.Y);
            Thread.Sleep(120);
            for (int i = 0; i < times; i++)
            {
                mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
                Thread.Sleep(40);
                mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
                Thread.Sleep(60);
            }
            Thread.Sleep(350);
        }

        private static void Wheel(Point at, int turn)
        {
            SetCursorPos((int)at.X, (int)at.Y);
            Thread.Sleep(120);
            mouse_event(0x0800, 0, 0, turn, UIntPtr.Zero);
            Thread.Sleep(250);
        }

        private void Shot(string name) => Screen(name, Rect(_window));

        /// <summary>화면에 보이는 그대로 찍는다 (자리를 안 주면 주 모니터 전체).</summary>
        private void Screen(string name, Area? at)
        {
            var box = at ?? Ui(() => WindowFrame.WorkAreas()[0]);
            using var bitmap = new System.Drawing.Bitmap((int)box.Width, (int)box.Height);
            using (var g = System.Drawing.Graphics.FromImage(bitmap)) g.CopyFromScreen((int)box.X, (int)box.Y, 0, 0, bitmap.Size);
            bitmap.Save(Path.Combine(dir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Dot
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Sides
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Sides sides);

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Dot at);
}
