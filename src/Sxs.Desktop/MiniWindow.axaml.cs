using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Sxs.Core.Layout;
using Sxs.Core.Run;

namespace Sxs.Desktop;

/// <summary>맨 위에 뜨는 작은 창. 받은 말(<see cref="MiniView"/>)을 적고, 누른 것을 알리기만 한다.</summary>
public partial class MiniWindow : Window
{
    /// <summary>아이콘: 왼쪽 메뉴의 던전(문) · 일일 숙제(달력)와 같은 그림.</summary>
    internal const string DungeonIcon = "M4.5,16.5 V9.5 A5.5,5.5 0 0 1 15.5,9.5 V16.5 M3,16.5 H17 M10,11.5 V13.5",
        HomeworkIcon = "M4,5 H16 V16.5 H4 Z M4,8.5 H16 M7.5,3.5 V6 M12.5,3.5 V6 M7.5,12.6 L9.2,14.2 L12.6,10.9";

    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private MiniView? _view;

    public MiniWindow()
    {
        InitializeComponent();
        ActBtn.Click += (_, _) => Acted?.Invoke();
        OpenBtn.Click += (_, _) => Opened_?.Invoke();
        HideBtn.Click += (_, _) => Dismissed?.Invoke();
        Card.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) Opened_?.Invoke();
            else BeginMoveDrag(e);
        };
        PositionChanged += (_, _) =>
        {
            if (!IsVisible) return;
            _settle.Stop();
            _settle.Start();
        };
        _settle.Tick += (_, _) =>
        {
            _settle.Stop();
            if (IsVisible) Settled?.Invoke(new Area(Position.X, Position.Y, Width, Height));
        };
    }

    /// <summary>시작하기 · 멈추기.</summary>
    internal event Action? Acted;

    /// <summary>크게 열기.</summary>
    internal event Action? Opened_;

    /// <summary>작은 창 닫기 (큰 창은 최소화된 채로).</summary>
    internal event Action? Dismissed;

    /// <summary>끌어서 옮기기가 끝난 자리.</summary>
    internal event Action<Area>? Settled;

    internal void Render(MiniView view)
    {
        if (view == _view) return;
        _view = view;
        var (back, ink) = view.Tone switch
        {
            ViewTone.Run => ("#2630D158", "Green"),
            ViewTone.Break => ("#330A84FF", "AccentText"),
            ViewTone.Warn => ("#2EFF9F0A", "Orange"),
            _ => ("#337C7C86", "Muted"),
        };
        Tile.Background = Brush.Parse(back);
        TileIcon.Stroke = Find(ink);
        TileIcon.Data = Geometry.Parse(view.Homework ? HomeworkIcon : DungeonIcon);
        MiniTitle.Text = view.Title;
        MiniSub.Text = view.Sub;
        ToolTip.SetTip(Card, view.Title + "\n" + view.Sub);
        PlayIcon.IsVisible = !view.Stop;
        StopIcon.IsVisible = view.Stop;
        ActBtn.Background = Find(view.Stop ? "StopBg" : "Accent");
        ActBtn.IsEnabled = view.CanPress;
        ToolTip.SetTip(ActBtn, view.Action);
        AutomationProperties.SetName(ActBtn, view.Action);
    }

    private static IBrush Find(string key) => (IBrush)(Application.Current!.TryGetResource(key, ThemeVariant.Dark, out var found) ? found! : throw new InvalidOperationException("꾸밈 값이 없어요: " + key));

    internal string Describe() => $"tone={_view?.Tone} title=[{MiniTitle.Text}] sub=[{MiniSub.Text}] button=[{_view?.Action}] enabled={ActBtn.IsEnabled}";

    internal void Press(string what) => (what switch { "act" => ActBtn, "open" => OpenBtn, "hide" => HideBtn, _ => throw new ArgumentException("모르는 단추: " + what) }).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
