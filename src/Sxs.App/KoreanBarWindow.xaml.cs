using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Sxs.Core.Chat;
using Sxs.Windows.Chat;

namespace Sxs.App;

/// <summary>
/// 게임 위에 뜨는 작은 한글 입력칸. 여기서는 윈도우의 한글 입력기가 그대로 돌아서, 에뮬레이터가 한글을 잘 못 받아도 쓸 수 있다.
/// 쓴 글을 게임에 넣는 일은 <see cref="IChatPlatform.SendTextAsync"/> 가 한다 — 여기는 쓰고 · 닫는 것만.
/// </summary>
public partial class KoreanBarWindow : Window
{
    private const int WmSysCommand = 0x0112;
    private const int ScKeyMenu = 0xF100;
    private const double Shade = 16;            // 그림자 자리 (XAML 의 둘레)

    private Vector _moved;                      // 끌어서 옮긴 만큼 (다음에도 그만큼 옮겨서 띄운다)
    private Point _home;

    public KoreanBarWindow()
    {
        InitializeComponent();
        Box.TextChanged += (_, _) => ShowHint();
        // 글자를 조합하는 동안에는 Text 가 아직 비어 있을 수 있다
        TextCompositionManager.AddPreviewTextInputStartHandler(Box, (_, _) => Hint.Visibility = Visibility.Collapsed);
        PreviewKeyDown += OnKey;
        Plate.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState != MouseButtonState.Pressed) return;
            DragMove();
            _moved = new Point(Left, Top) - _home;
        };
        Deactivated += (_, _) =>
        {
            if (!IsOpen) return;
            string left = Box.Text;
            Dismiss();
            LeftBehind?.Invoke(left);
        };
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            WindowsChat.MakeToolWindow(handle);
            // Alt + Enter 에서 Alt 를 떼는 신호는 이 창이 받는다 → 윈도우가 「메뉴 열기」 로 알아듣고 첫 글자를 먹지 않게 막는다
            HwndSource.FromHwnd(handle)?.AddHook((IntPtr _, int message, IntPtr w, IntPtr _, ref bool handled) =>
            {
                if (message == WmSysCommand && (w.ToInt64() & 0xFFF0) == ScKeyMenu) handled = true;
                return IntPtr.Zero;
            });
        };
    }

    /// <summary>Enter: 보낼 글 (다듬은 것).</summary>
    public event Action<string>? Sending;

    /// <summary>Esc · 빈 채로 Enter.</summary>
    public event Action? Cancelled;

    /// <summary>다른 창을 눌러서 닫힘: 쓰다 만 글.</summary>
    public event Action<string>? LeftBehind;

    public bool IsOpen { get; private set; }

    public string Text => Box.Text;

    /// <param name="game">게임 창 (이 창의 화면 배율 기준 픽셀)</param>
    /// <param name="show">false 면 화면에 띄우지 않는다 (창 없이 시험할 때)</param>
    public void Open(WindowBox game, WindowBox work, string text, bool show = true)
    {
        Box.Text = text;
        Box.CaretIndex = text.Length;
        ShowHint();
        IsOpen = true;
        if (!show) return;
        var helper = new WindowInteropHelper(this);
        double scale = HwndSource.FromHwnd(helper.EnsureHandle())?.CompositionTarget?.TransformToDevice.M11 ?? 1;
        var (left, top) = KoreanBarPlan.Origin(game, work, scale);
        _home = new Point(left / scale - Shade, top / scale - Shade);
        var at = _home + _moved;
        // 옮겨 둔 자리가 (게임 창이 바뀌어서) 화면 밖이면 원래 자리로
        var area = new Rect(work.Left / scale, work.Top / scale, work.Width / scale, work.Height / scale);
        if (!area.Contains(new Rect(at.X + Shade, at.Y + Shade, KoreanBarPlan.Width, KoreanBarPlan.Height)))
        {
            _moved = default;
            at = _home;
        }
        Left = at.X;
        Top = at.Y;
        Show();
        Activate();
        Box.Focus();
        Keyboard.Focus(Box);
        // 한/영 을 누르지 않아도 한글로 시작한다 (한국어 입력기일 때만 먹는다)
        InputMethod.Current.ImeState = InputMethodState.On;
        InputMethod.Current.ImeConversionMode = ImeConversionModeValues.Native;
    }

    /// <summary>글을 남기지 않고 숨긴다 (보내기 · 끄기).</summary>
    public void Dismiss()
    {
        IsOpen = false;
        if (IsVisible) Hide();
    }

    private void ShowHint() => Hint.Visibility = Box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Cancel();
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Submit();
        }
        else if (e.Key == Key.ImeProcessed && e.ImeProcessedKey == Key.Enter)
        {
            // 조합 중인 글자를 입력기가 확정하는 Enter → 확정이 끝난 다음에 보낸다 (그 사이 진짜 Enter 가 또 오면 먼저 보내고 이건 그냥 지나간다)
            Dispatcher.BeginInvoke(Submit, DispatcherPriority.ContextIdle);
        }
    }

    private void Submit()
    {
        if (!IsOpen) return;
        if (KoreanBarPlan.Clean(Box.Text) is not { } text)
        {
            Cancel();
            return;
        }
        // 게임을 앞으로 보내면 이 창은 「다른 창으로 넘어감」 을 받는다 → 그 전에 닫힌 것으로 적어 둔다
        IsOpen = false;
        Sending?.Invoke(text);
        Dismiss();
    }

    internal void Cancel()
    {
        if (!IsOpen) return;
        IsOpen = false;
        Cancelled?.Invoke();        // 게임을 먼저 앞으로 (숨기기 전에)
        Dismiss();
    }

    /// <summary>글을 쓰고 Enter 를 누른 것처럼 (창 없이 시험할 때).</summary>
    internal void Type(string text)
    {
        Box.Text = text;
        Submit();
    }
}
