using System.Windows;
using Sxs.Core.Layout;
using Sxs.Core.Run;

namespace Sxs.App;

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
        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized)
            {
                if (!_locked && (_miniAsked || _settings.Window.MiniOnMinimize)) ShowMini();
                _miniAsked = false;
            }
            else
            {
                _before = WindowState;
                HideMini();
            }
        };
        Closed += (_, _) => _mini?.Close();     // 주인 없는 창이라 (있으면 같이 최소화된다) 여기서 닫는다
    }

    /// <summary>작은 창을 만든다 (그림으로 뽑을 때는 띄우지 않고 이것만).</summary>
    internal MiniWindow MakeMini()
    {
        if (_mini is null)
        {
            _mini = new MiniWindow();
            _mini.Acted += StartOrStop;
            _mini.Opened += ComeBack;
            _mini.Dismissed += HideMini;
            _mini.Settled += at => Save(_settings with { Window = _settings.Window with { Mini = at } });
        }
        RenderMini();
        return _mini;
    }

    private void ShowMini()
    {
        var mini = MakeMini();
        if (WorkAreas() is { Count: > 0 } screens) mini.PlaceAt(WindowPlace.Mini(_settings.Window.Mini, NormalPlace(), MiniWindow.CardWidth, MiniWindow.CardHeight, screens));
        mini.Show();
    }

    private void HideMini()
    {
        if (_mini is { IsVisible: true }) _mini.Hide();
    }

    /// <summary>작은 창에서 「크게 열기」.</summary>
    private void ComeBack()
    {
        HideMini();
        WindowState = _before;
        Activate();
    }

    private void RenderMini()
    {
        if (_miniView is { } view) _mini?.Render(view);
    }

    internal string DescribeMini() =>
        _mini is null ? "mini=none" : $"mini={_mini.IsVisible} {_mini.Describe()} main={WindowState} toggle={MiniToggle.IsChecked}";
}
