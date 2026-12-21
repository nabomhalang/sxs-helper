using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Sxs.Core.Layout;
using Sxs.Core.Run;

namespace Sxs.Desktop;

/// <summary>작은 창: 최소화했을 때(사람이 켰으면) · 제목 줄의 작은 창 단추를 눌렀을 때 맨 위에 뜬다. 큰 창이 돌아오면 사라진다.</summary>
public partial class MainWindow
{
    private MiniWindow? _mini;
    private MiniView? _miniView;
    private bool _miniAsked;        // 단추로 최소화하는 중 (스위치가 꺼져 있어도 띄운다)
    private WindowState _before = WindowState.Normal;

    internal MiniWindow? Mini => _mini;

    private void InitMini()
    {
        MiniToggle.IsChecked = _settings.Window.MiniOnMinimize;
        MiniToggle.Click += (_, _) => Save(_settings with { Window = _settings.Window with { MiniOnMinimize = MiniToggle.IsChecked == true } });
        MiniBtn.Click += (_, _) =>
        {
            _miniAsked = true;
            WindowState = WindowState.Minimized;
        };
        PropertyChanged += (_, e) =>
        {
            if (e.Property != WindowStateProperty) return;
            var (old, now) = ((WindowState)e.OldValue!, (WindowState)e.NewValue!);
            MiniBtn.IsVisible = now != WindowState.FullScreen && !_locked;      // 맥 전체 화면에서는 최소화가 안 된다 · 키 화면에서는 안 보임
            if (now == WindowState.Minimized)
            {
                _before = old;
                if (!_locked && (_miniAsked || _settings.Window.MiniOnMinimize)) ShowMini();
                _miniAsked = false;
            }
            else HideMini();
            PlaceLater();
        };
    }

    /// <summary>독(Dock)의 아이콘을 누르면 큰 창으로 (작은 창이 떠 있으면 맥이 스스로는 안 열어 준다).</summary>
    internal void Reopen()
    {
        if (WindowState == WindowState.Minimized) ComeBack();
    }

    private void ShowMini()
    {
        if (_mini is null)
        {
            _mini = new MiniWindow();
            _mini.Acted += StartOrStop;
            _mini.Opened_ += ComeBack;
            _mini.Dismissed += HideMini;
            _mini.Settled += at => Save(_settings with { Window = _settings.Window with { Mini = at } });
        }
        KeepPlace();
        if (WorkAreas() is { Count: > 0 } screens)
        {
            double scale = DesktopScaling;
            var at = WindowPlace.Mini(_settings.Window.Mini, _normal, _mini.Width * scale, _mini.Height * scale, screens);
            _mini.Position = new PixelPoint((int)at.X, (int)at.Y);
        }
        RenderMini();
        _mini.Show();
    }

    private void HideMini()
    {
        if (_mini is { IsVisible: true }) _mini.Hide();
    }

    /// <summary>작은 창에서 「크게 열기」.</summary>
    private void ComeBack()
    {
        HideMini();
        WindowState = _before == WindowState.Minimized ? WindowState.Normal : _before;
        Dispatcher.UIThread.Post(Activate);
    }

    private void RenderMini()
    {
        if (_miniView is { } view) _mini?.Render(view);
    }

    internal string DescribeMini() =>
        _mini is null ? "mini=none" : $"mini={_mini.IsVisible} {_mini.Describe()} main={WindowState} toggle={MiniToggle.IsChecked}";
}
