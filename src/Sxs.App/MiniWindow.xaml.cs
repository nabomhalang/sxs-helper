using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Sxs.Core.Layout;
using Sxs.Core.Run;
using Sxs.Windows.Desktop;

namespace Sxs.App;

/// <summary>
/// 맨 위에 뜨는 작은 창. 받은 말(<see cref="MiniView"/>)을 적고, 누른 것을 알리기만 한다.
/// 눌러도 앞 창(게임)의 초점을 뺏지 않는다.
/// </summary>
public partial class MiniWindow : Window
{
    /// <summary>보이는 크기 (XAML 의 창 크기에서 그림자 자리를 뺀 것).</summary>
    internal const double CardWidth = 352, CardHeight = 64;

    private const double Shade = 16;

    /// <summary>아이콘: 왼쪽 메뉴의 던전(문) · 일일 숙제(달력)와 같은 그림.</summary>
    private static readonly Geometry DungeonIcon = Geometry.Parse("M4.5,16.5 V9.5 A5.5,5.5 0 0 1 15.5,9.5 V16.5 M3,16.5 H17 M10,11.5 V13.5"),
        HomeworkIcon = Geometry.Parse("M4,5 H16 V16.5 H4 Z M4,8.5 H16 M7.5,3.5 V6 M12.5,3.5 V6 M7.5,12.6 L9.2,14.2 L12.6,10.9");

    private MiniView? _view;
    private (double X, double Y)? _grab;        // 마우스와 창 왼쪽 위 사이 (끄는 중)
    private bool _moved;

    public MiniWindow()
    {
        InitializeComponent();
        ActBtn.Click += (_, _) => Acted?.Invoke();
        OpenBtn.Click += (_, _) => Opened?.Invoke();
        HideBtn.Click += (_, _) => Dismissed?.Invoke();
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            WindowFrame.MakeQuiet(handle);
            // 창 속성만으로는 이 앱의 다른 창이 앞에 있을 때 초점을 가져온다 → 누를 때마다 안 나온다고 답한다
            HwndSource.FromHwnd(handle)?.AddHook((IntPtr _, int message, IntPtr _, IntPtr _, ref bool handled) =>
            {
                if (message != WindowFrame.WmMouseActivate) return IntPtr.Zero;
                handled = true;
                return new IntPtr(WindowFrame.MouseNoActivate);
            });
        };
        // 초점을 안 받는 창은 DragMove 로 못 옮긴다 → 마우스를 따라 직접 옮긴다
        Card.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2)
            {
                _grab = null;
                Card.ReleaseMouseCapture();
                Opened?.Invoke();
                return;
            }
            var (x, y) = InWindowUnits(WindowFrame.MouseThen());
            _grab = (x - Left, y - Top);
            _moved = false;
            Card.CaptureMouse();
        };
        Card.MouseMove += (_, _) => Follow(WindowFrame.Mouse());
        Card.MouseLeftButtonUp += (_, _) =>
        {
            // 창이 같이 움직여서 창 안의 마우스 자리가 그대로면 WPF 가 움직임을 안 알릴 때가 있다 → 뗀 자리에 한 번 더 맞춘다
            Follow(WindowFrame.MouseThen());
            Card.ReleaseMouseCapture();
        };
        Card.LostMouseCapture += (_, _) =>
        {
            bool moved = _moved && _grab is not null;
            (_grab, _moved) = (null, false);
            if (moved) Settled?.Invoke(new Area(Math.Round(Left + Shade), Math.Round(Top + Shade), CardWidth, CardHeight));
        };
    }

    /// <summary>시작하기 · 멈추기.</summary>
    internal event Action? Acted;

    /// <summary>크게 열기.</summary>
    internal event Action? Opened;

    /// <summary>작은 창 닫기 (큰 창은 최소화된 채로).</summary>
    internal event Action? Dismissed;

    /// <summary>끌어서 옮기기가 끝난 자리.</summary>
    internal event Action<Area>? Settled;

    internal void PlaceAt(Area at) => (Left, Top) = (at.X - Shade, at.Y - Shade);

    internal void Render(MiniView view)
    {
        if (view == _view) return;
        _view = view;
        var (back, ink) = view.Tone switch
        {
            ViewTone.Run => (Color.FromArgb(0x26, 0x30, 0xD1, 0x58), "Green"),
            ViewTone.Break => (Color.FromArgb(0x33, 0x0A, 0x84, 0xFF), "AccentText"),
            ViewTone.Warn => (Color.FromArgb(0x2E, 0xFF, 0x9F, 0x0A), "Orange"),
            _ => (Color.FromArgb(0x33, 0x7C, 0x7C, 0x86), "Muted"),
        };
        Tile.Background = new SolidColorBrush(back);
        TileIcon.Stroke = (Brush)FindResource(ink);
        TileIcon.Data = view.Homework ? HomeworkIcon : DungeonIcon;
        MiniTitle.Text = view.Title;
        MiniSub.Text = view.Sub;
        Card.ToolTip = view.Title + "\n" + view.Sub;
        PlayIcon.Visibility = view.Stop ? Visibility.Collapsed : Visibility.Visible;
        StopIcon.Visibility = view.Stop ? Visibility.Visible : Visibility.Collapsed;
        ActBtn.Background = (Brush)FindResource(view.Stop ? "StopBg" : "Accent");
        ActBtn.IsEnabled = view.CanPress;
        ActBtn.ToolTip = view.Action;
        AutomationProperties.SetName(ActBtn, view.Action);
    }

    /// <summary>끄는 중이면 잡은 자리가 마우스 밑에 오게 옮긴다.</summary>
    private void Follow((int X, int Y) mouse)
    {
        if (_grab is not { } grab) return;
        var (x, y) = InWindowUnits(mouse);
        if (!_moved && Math.Abs(x - grab.X - Left) < 3 && Math.Abs(y - grab.Y - Top) < 3) return;       // 누르다 손이 조금 떨린 것
        _moved = true;
        (Left, Top) = (x - grab.X, y - grab.Y);
    }

    private (double X, double Y) InWindowUnits((int X, int Y) at)
    {
        double scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
        return (at.X / scale, at.Y / scale);
    }

    internal string Describe() => $"tone={_view?.Tone} title=[{MiniTitle.Text}] sub=[{MiniSub.Text}] button=[{_view?.Action}] enabled={ActBtn.IsEnabled}";

    internal void Press(string what) => (what switch { "act" => ActBtn, "open" => OpenBtn, "hide" => HideBtn, _ => throw new ArgumentException("모르는 단추: " + what) }).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    /// <summary>단추 · 판의 한가운데 (화면 점 · 진짜 마우스로 누르는 시험용).</summary>
    internal Point OnScreen(string what)
    {
        FrameworkElement part = what switch { "act" => ActBtn, "open" => OpenBtn, "hide" => HideBtn, _ => Tile };
        return part.PointToScreen(new Point(part.ActualWidth / 2, part.ActualHeight / 2));
    }
}
