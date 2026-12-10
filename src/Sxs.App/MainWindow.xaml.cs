using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Sxs.Core;
using Sxs.Core.Updates;

namespace Sxs.App;

public partial class MainWindow : Window
{
    private readonly SettingsStore _store;
    private readonly UpdateFlow _flow;
    private readonly bool _animate;
    private AppSettings _settings;
    private bool _sheetShown;

    /// <param name="bringToFront">켜지면서 다른 창들 앞으로 나온다 (업데이트 뒤 다시 켜질 때 — 안 그러면 다른 창 뒤에 깔려서 안 켜진 것처럼 보인다)</param>
    public MainWindow(SettingsStore store, AppSettings settings, UpdateFlow flow, bool animate, bool bringToFront = false)
    {
        _store = store;
        _settings = settings;
        _flow = flow;
        // 윈도우에서 「창 안의 움직임」 을 꺼 둔 사람에게는 움직임 없이 바로 보여 준다
        _animate = animate && SystemParameters.ClientAreaAnimation;

        InitializeComponent();

        VersionText.Text = flow.CurrentVersion;
        AutoCheck.IsChecked = settings.CheckUpdatesOnStart;
        DataPathText.Text = AppPaths.DataRoot;
        DataPathText.ToolTip = AppPaths.SettingsFile;
        ShowUpdatedBanner(settings.LastRunVersion, flow.CurrentVersion);

        TitleBar.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        MinBtn.Click += (_, _) => WindowState = WindowState.Minimized;
        CloseBtn.Click += (_, _) => Close();
        BannerClose.Click += (_, _) => UpdatedBanner.Visibility = Visibility.Collapsed;
        CheckBtn.Click += async (_, _) => await CheckAsync(manual: true);
        AutoCheck.Click += (_, _) => Save(_settings with { CheckUpdatesOnStart = AutoCheck.IsChecked == true });
        OpenDataBtn.Click += (_, _) => OpenDataFolder();
        SheetPrimary.Click += async (_, _) => await _flow.AcceptAsync();
        SheetSecondary.Click += (_, _) => SheetBack();
        PreviewKeyDown += OnKey;

        // 내려받는 중에는 다른 스레드에서 불린다 → 창 스레드로 넘긴다
        _flow.Changed += () =>
        {
            if (Dispatcher.CheckAccess()) Render();
            else Dispatcher.BeginInvoke(Render);
        };
        Loaded += async (_, _) =>
        {
            if (bringToFront)
            {
                // 잠깐 「항상 위」 로 올렸다 내리면, 초점을 못 가져오는 때에도 창이 맨 앞에 놓인다
                Topmost = true;
                Activate();
                Topmost = false;
            }
            if (_settings.CheckUpdatesOnStart) await CheckAsync(manual: false);
        };
        Render();
    }

    /// <summary>지난번에 켠 버전과 다르면 「업데이트했어요」 를 한 번 보여 주고, 지금 버전을 적어 둔다.</summary>
    private void ShowUpdatedBanner(string? last, string now)
    {
        if (last == now) return;
        if (last is not null && VersionOrder.IsNewer(now, than: last))
        {
            UpdatedText.Text = $"{now} 버전으로 업데이트했어요";
            UpdatedBanner.Visibility = Visibility.Visible;
        }
        Save(_settings with { LastRunVersion = now });
    }

    private async Task CheckAsync(bool manual)
    {
        await _flow.CheckAsync(manual);
        if (_flow.Phase is UpdatePhase.UpToDate or UpdatePhase.Offer)
            Save(_settings with { LastUpdateCheck = DateTimeOffset.Now });
    }

    private void Save(AppSettings next)
    {
        _settings = next;
        try { _store.Save(next); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 못 적어도 앱은 계속 쓴다. 어디에 못 적었는지는 도움말로 보여 준다
            DataPathText.Text = "설정을 저장하지 못했어요 · " + AppPaths.DataRoot;
            DataPathText.ToolTip = e.Message;
        }
    }

    private static void OpenDataFolder()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataRoot);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.DataRoot}\"") { UseShellExecute = true });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
    }

    private void SheetBack()
    {
        if (_flow.Phase == UpdatePhase.Downloading) _flow.Cancel();
        else _flow.Later();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (!_flow.SheetOpen) return;
        if (e.Key == Key.Escape && SheetSecondary.IsVisible) { SheetBack(); e.Handled = true; }
    }

    // ───── 그리기: 상태(UpdateFlow)만 보고 화면을 맞춘다 ─────

    private void Render()
    {
        var phase = _flow.Phase;
        var offer = _flow.Offer;

        StatusText.Text = phase switch
        {
            UpdatePhase.Idle => "아직 확인하지 않았어요",
            UpdatePhase.Unavailable => "설치한 앱에서만 확인할 수 있어요",
            UpdatePhase.Checking => "확인하는 중이에요",
            UpdatePhase.UpToDate => "최신 버전이에요",
            UpdatePhase.CheckFailed => "확인하지 못했어요. 인터넷 연결을 살펴봐 주세요",
            UpdatePhase.Offer => $"{offer?.Version} 버전이 나왔어요",
            UpdatePhase.Downloading => $"{offer?.Version} 버전을 내려받는 중이에요 · {_flow.Percent}%",
            UpdatePhase.DownloadFailed => $"{offer?.Version} 버전으로 업데이트하지 못했어요",
            UpdatePhase.Waiting => "매크로가 끝나면 바로 업데이트할게요",
            UpdatePhase.Applying => "다시 켜는 중이에요",
            _ => "",
        };
        StatusText.ToolTip = phase == UpdatePhase.CheckFailed ? _flow.Error : null;
        StatusText.Foreground = (Brush)FindResource(phase is UpdatePhase.Offer ? "AccentText" : "Muted");

        var known = phase is UpdatePhase.Offer or UpdatePhase.DownloadFailed or UpdatePhase.Waiting;
        CheckBtn.Content = known ? "업데이트 보기" : "업데이트 확인";
        CheckBtn.Style = (Style)FindResource(known ? "BtnTintS" : "BtnS");
        CheckBtn.IsEnabled = phase is not (UpdatePhase.Unavailable or UpdatePhase.Checking or UpdatePhase.Downloading or UpdatePhase.Applying);

        RenderSheet(phase, offer);
    }

    private void RenderSheet(UpdatePhase phase, UpdateOffer? offer)
    {
        if (!_flow.SheetOpen || offer is null) { HideSheet(); return; }

        SheetMeta.Text = $"{_flow.CurrentVersion} → {offer.Version} · {ByteSize.Format(offer.DownloadBytes)}";

        var (title, hint, progress, primary, secondary) = phase switch
        {
            UpdatePhase.Offer => ("새 버전이 나왔어요", null, false, "지금 업데이트", "나중에"),
            UpdatePhase.Downloading => ("새 버전을 내려받고 있어요", null, true, null, "취소"),
            UpdatePhase.Waiting => ("업데이트 준비가 끝났어요", "매크로가 끝나면 바로 바꿔 끼우고 다시 켤게요.", false, null, "닫기"),
            UpdatePhase.Applying => ("다시 켜는 중이에요", "잠깐이면 새 버전으로 다시 열려요.", true, null, null),
            UpdatePhase.DownloadFailed => ("업데이트하지 못했어요", FailText(), false, "다시 시도", "닫기"),
            _ => ((string?)null, (string?)null, false, (string?)null, (string?)null),
        };
        if (title is null) { HideSheet(); return; }

        SheetTitle.Text = title;

        // 바뀐 점은 받을지 정할 때와 받는 동안에만 보여 준다
        var notes = phase is UpdatePhase.Offer or UpdatePhase.Downloading ? ReleaseNotes.ToLines(offer.Notes) : [];
        SheetNotesBox.Visibility = notes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SheetNotes.Children.Clear();
        foreach (var line in notes)
        {
            var bullet = line.StartsWith("· ");
            SheetNotes.Children.Add(new TextBlock
            {
                Text = line,
                TextWrapping = TextWrapping.Wrap,
                FontSize = bullet ? 13 : 12,
                FontWeight = bullet ? FontWeights.Normal : FontWeights.SemiBold,
                Foreground = (Brush)FindResource(bullet ? "Ink" : "Muted"),
                LineHeight = 19,
                Margin = new Thickness(0, SheetNotes.Children.Count == 0 ? 0 : 3, 0, 0),
            });
        }

        SheetHint.Text = hint ?? "";
        SheetHint.Visibility = hint is null ? Visibility.Collapsed : Visibility.Visible;
        SheetHint.Foreground = (Brush)FindResource(phase == UpdatePhase.DownloadFailed ? "Red" : "Muted");
        SheetHint.ToolTip = phase == UpdatePhase.DownloadFailed ? _flow.Error : null;

        SheetProgress.Visibility = progress ? Visibility.Visible : Visibility.Collapsed;
        var percent = phase == UpdatePhase.Applying ? 100 : _flow.Percent;
        SheetPercent.Text = percent + "%";
        // 막대 길이 = 알림 창 안쪽 너비(400 − 좌우 여백 44 − 테두리 2) 에서 숫자 칸(38 + 8)을 뺀 것
        SheetBar.Width = (400 - 44 - 2 - 46) * percent / 100.0;

        SheetPrimary.Content = primary;
        SheetPrimary.Visibility = primary is null ? Visibility.Collapsed : Visibility.Visible;
        SheetSecondary.Content = secondary;
        SheetSecondary.Visibility = secondary is null ? Visibility.Collapsed : Visibility.Visible;
        SheetButtons.Visibility = primary is null && secondary is null ? Visibility.Collapsed : Visibility.Visible;

        ShowSheet();
    }

    /// <summary>실패한 까닭을 사람이 할 수 있는 일로 바꿔 말한다. 원래 오류 글은 도움말(마우스를 올리면)로.</summary>
    private static string FailText() =>
        "내려받다가 멈췄어요. 인터넷 연결을 살펴본 뒤 다시 시도해 주세요. 지금 버전은 그대로 쓸 수 있어요.";

    private void ShowSheet()
    {
        if (_sheetShown) return;
        _sheetShown = true;
        Sheet.Visibility = Visibility.Visible;
        // 알림 창이 떠 있는 동안에는 뒤 화면으로 초점이 안 넘어가게 한다
        KeyboardNavigation.SetTabNavigation(Body, KeyboardNavigationMode.None);
        Body.IsHitTestVisible = false;
        KeyboardNavigation.SetTabNavigation(Sheet, KeyboardNavigationMode.Cycle);
        (SheetPrimary.IsVisible ? SheetPrimary : SheetSecondary).Focus();

        if (!_animate) { Sheet.Opacity = 1; SheetScale.ScaleX = SheetScale.ScaleY = 1; return; }
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var time = TimeSpan.FromMilliseconds(200);
        Sheet.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time) { EasingFunction = ease });
        SheetScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1, time) { EasingFunction = ease });
        SheetScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1, time) { EasingFunction = ease });
    }

    private void HideSheet()
    {
        if (!_sheetShown) return;
        _sheetShown = false;
        KeyboardNavigation.SetTabNavigation(Body, KeyboardNavigationMode.Continue);
        Body.IsHitTestVisible = true;
        CheckBtn.Focus();

        if (!_animate) { Sheet.Visibility = Visibility.Collapsed; return; }
        var fade = new DoubleAnimation(Sheet.Opacity, 0, TimeSpan.FromMilliseconds(140));
        fade.Completed += (_, _) => { if (!_sheetShown) Sheet.Visibility = Visibility.Collapsed; };
        Sheet.BeginAnimation(OpacityProperty, fade);
    }
}
