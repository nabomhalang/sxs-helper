using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Sxs.Core;
using Sxs.Core.Licensing;
using Sxs.Licensing;

namespace Sxs.App;

/// <summary>
/// 사용 키: 키가 없거나 쓸 수 없으면 「키 넣기」 화면만 보이고 메뉴를 잠근다 (제목 줄 · 업데이트는 그대로 — 고친 판을 받을 길은 늘 열려 있게).
/// 저장된 확인이 아직 맞으면 창을 바로 열고 서버에는 뒤에서 묻는다. 도는 매크로는 키 때문에 끊지 않는다 —
/// 쓰는 중에 키가 끊기면 매크로가 멈춘 뒤에 키 화면으로 바꾼다 (<see cref="KeyBlocks"/>).
/// </summary>
public partial class MainWindow
{
    private LicenseGate? _gate;
    private bool _locked;
    private bool _keyBusy;
    private DispatcherTimer? _keyTimer;
    private LicenseState _keyState = new(Access.NoKey);
    private bool _built;            // 생성자가 끝났나 (그 전에는 마지막 ShowPage 가 그린다)

    /// <summary>지금 키 화면으로 잠겨 있나 (시험이 들여다본다).</summary>
    internal bool Locked => _locked;

    private const string KeyHeader = "받은 키를 넣으면 바로 쓸 수 있어요";

    /// <summary>
    /// 키 확인을 건다 (생성자 안에서 · 다른 화면을 꾸미기 전에). 진짜 창에서만 — 창 없는 시험 · 그림은 안 건다 (그쪽은 보기만 하고 누르지 않는다).
    /// 저장된 확인이 아직 맞으면 잠그지 않고 열어 두고, 서버에는 창이 뜬 뒤에 묻는다.
    /// </summary>
    private void PrepareGate(LicenseGate gate)
    {
        _gate = gate;
        KeySettings.Visibility = Visibility.Visible;
        KeyDevice.Text = KeyViews.Device(gate.Device);
        WireKey();
        if (gate.Peek() is { } saved)
        {
            _keyState = saved;
            RenderKeySettings();
        }
        else Lock(new LicenseState(Access.NoKey), checking: gate.SavedTail is not null);
        Loaded += async (_, _) => await StartKeyAsync();
        _keyTimer = new DispatcherTimer { Interval = LicenseGate.RefreshEvery };
        _keyTimer.Tick += async (_, _) => await RefreshKeyAsync();
        _keyTimer.Start();
        Closed += (_, _) => _keyTimer.Stop();
    }

    /// <summary>그림 뽑기용: 서버 없이 그 상태를 그대로 보인다 (<c>--page key</c> · <c>--page key-settings</c>).</summary>
    internal void ShowKeyDemo(LicenseState state, string device, bool locked, string? savedTail = null, bool checking = false)
    {
        KeySettings.Visibility = Visibility.Visible;
        KeyDevice.Text = KeyViews.Device(device);
        if (locked) Lock(state, checking, savedTail);
        else
        {
            if (_locked) OpenWith(state);
            _keyState = state;
            RenderKeySettings();
            UpdateHeader();
        }
    }

    // ───── 창 없는 단추 시험 (--click-key) ─────

    /// <summary>켤 때 · 「다시 확인」 과 같은 일 (창을 안 띄우면 Loaded 가 안 온다).</summary>
    internal Task CheckKeyAsync() => StartKeyAsync();

    /// <summary>켜 둔 채 몇 시간마다 다시 묻는 것과 같은 일.</summary>
    internal Task RefreshKeyNowAsync() => RefreshKeyAsync();

    /// <summary>키 칸(설정 › 키 바꾸기 면 그 칸)에 적고 「확인」 을 누른 것처럼.</summary>
    internal Task TryKeyAsync(string typed, bool fromSettings = false)
    {
        if (fromSettings && KeyChangeRow.Visibility != Visibility.Visible) KeyChangeBtn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        var box = fromSettings ? KeyChangeBox : KeyBox;
        box.Text = typed;
        return EnterKeyAsync(box, fromSettings ? KeyChangeMsg : KeyMsg, fromSettings);
    }

    /// <summary>키 쪽 모습 한 줄.</summary>
    internal string DescribeKey()
    {
        string page = PageKey.Visibility == Visibility.Visible ? "key" : PageSettings.Visibility == Visibility.Visible ? "settings"
            : PageDungeon.Visibility == Visibility.Visible ? "dungeon" : "other";
        static string Shown(TextBlock t) => t.Visibility == Visibility.Visible ? Korean.Plain(t.Text) : "";
        return $"locked={_locked} page={page} title={PageTitle.Text} nav={NavPanel.IsEnabled} mini={MiniBtn.Visibility == Visibility.Visible} " +
               $"heading=[{Korean.Plain(KeyTitle.Text)}] msg=[{Shown(KeyMsg)}] retry={KeyRetry.Visibility == Visibility.Visible} go={KeyGo.IsEnabled} " +
               $"owner=[{Korean.Plain(KeyOwner.Text)}] detail=[{Korean.Plain(KeyDetail.Text)}] notice=[{Shown(KeyNotice)}] change=[{Shown(KeyChangeMsg)}]";
    }

    /// <summary>그림 뽑기 · 창 없는 시험: 키 칸에 글을 적은 모습.</summary>
    internal void TypeKey(string text) => KeyBox.Text = text;

    private void WireKey()
    {
        KeyGo.Click += async (_, _) => await EnterKeyAsync(KeyBox, KeyMsg, fromSettings: false);
        KeyBox.KeyDown += async (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; await EnterKeyAsync(KeyBox, KeyMsg, fromSettings: false); } };
        KeyRetry.Click += async (_, _) => await StartKeyAsync();
        KeyChangeBtn.Click += (_, _) =>
        {
            bool open = KeyChangeRow.Visibility != Visibility.Visible;
            KeyChangeRow.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            KeyChangeBtn.Content = open ? "그만두기" : "키 바꾸기";
            KeyChangeMsg.Visibility = Visibility.Collapsed;
            if (open) KeyChangeBox.Focus();
        };
        KeyChangeGo.Click += async (_, _) => await EnterKeyAsync(KeyChangeBox, KeyChangeMsg, fromSettings: true);
        KeyChangeBox.KeyDown += async (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; await EnterKeyAsync(KeyChangeBox, KeyChangeMsg, fromSettings: true); } };
    }

    /// <summary>켤 때 · 「다시 확인」: 저장된 키를 서버에 묻는다.</summary>
    private async Task StartKeyAsync()
    {
        if (_gate is null || _keyBusy) return;
        string? tail = _gate.SavedTail;
        if (tail is null) { if (_locked) Lock(new LicenseState(Access.NoKey)); return; }
        _keyBusy = true;
        if (_locked) Lock(_keyState, checking: true, tail);
        LicenseState state;
        try { state = await _gate.StartAsync(); }
        finally { _keyBusy = false; }
        if (state.IsOpen) OpenWith(state);
        else if (!_locked && _host.Running)
        {
            // 창을 바로 연 사이에 매크로를 켰다: 끊지 않고 멈춘 뒤에 막힌다 (저장된 확인은 서버가 거절하면 이미 지웠다)
            _keyState = _keyState with { RefusedLater = state.Denial ?? Denial.Unknown };
            RenderKeySettings();
        }
        else Lock(state, savedTail: tail);
    }

    private async Task RefreshKeyAsync()
    {
        if (_gate is null || _keyBusy || _locked) return;
        // 켤 때 이미 거절을 받아 둔 채면 (매크로가 돌던 중) 다시 묻지 않는다 — 적어 둔 알림을 지우지 않게
        if (_gate.State.IsOpen)
        {
            _keyBusy = true;
            try { _keyState = await _gate.RefreshAsync(); }
            finally { _keyBusy = false; }
        }
        RenderKeySettings();
        KeyBlocks();
    }

    /// <summary>
    /// 무엇을 켜기 전 · 매크로가 멈출 때 · 다시 물은 뒤: 키를 더 못 쓰면 (끊김 · 서버에 못 닿은 채 확인 기한이 지남)
    /// 매크로가 안 도는 때에 키 화면으로 잠근다. 도는 매크로는 끊지 않는다. 잠겨 있으면 true.
    /// </summary>
    private bool KeyBlocks()
    {
        if (_locked) return true;
        if (_gate is null || _host.Running || !KeyViews.ShouldClose(_keyState, KeyNow())) return false;
        Lock(KeyViews.Closed(_keyState), savedTail: _gate.SavedTail);
        return true;
    }

    /// <summary>키 화면 · 설정 › 키 바꾸기 에서 넣은 키.</summary>
    private async Task EnterKeyAsync(TextBox box, TextBlock message, bool fromSettings)
    {
        if (_gate is null || _keyBusy) return;
        _keyBusy = true;
        KeyGo.IsEnabled = KeyChangeGo.IsEnabled = KeyRetry.IsEnabled = false;
        Say(message, KeyViews.Checking, problem: false);
        LicenseState attempt;
        try { attempt = await _gate.EnterAsync(box.Text); }
        finally
        {
            _keyBusy = false;
            KeyGo.IsEnabled = KeyChangeGo.IsEnabled = KeyRetry.IsEnabled = true;
        }
        if (attempt.IsOpen)
        {
            box.Text = "";
            message.Visibility = Visibility.Collapsed;
            if (fromSettings)
            {
                KeyChangeRow.Visibility = Visibility.Collapsed;
                KeyChangeBtn.Content = "키 바꾸기";
            }
            OpenWith(attempt);
            return;
        }
        Say(message, KeyViews.Message(attempt), problem: true);
        if (!fromSettings) KeyRetry.Visibility = Visibility.Collapsed;
        box.Focus();
        box.SelectAll();
    }

    private void OpenWith(LicenseState state)
    {
        _keyState = state;
        // 키 화면은 처음 모습으로 (다음에 잠글 때 지난 알림 · 꺼 둔 단추가 남지 않게)
        KeyTitle.Text = KeyViews.Title;
        KeyGo.IsEnabled = KeyBox.IsEnabled = true;
        KeyMsg.Visibility = KeyRetry.Visibility = Visibility.Collapsed;
        if (_locked)
        {
            _locked = false;
            NavPanel.IsEnabled = AcctPanel.IsEnabled = true;
            NavPanel.Opacity = AcctPanel.Opacity = 1;
            MiniBtn.Visibility = Visibility.Visible;
            ArmChat();
            ShowPage();
        }
        RenderKeySettings();
    }

    private void Lock(LicenseState state, bool checking = false, string? savedTail = null)
    {
        _keyState = state;
        bool wasLocked = _locked;
        _locked = true;
        NavPanel.IsEnabled = AcctPanel.IsEnabled = false;
        NavPanel.Opacity = 0.35;
        MiniBtn.Visibility = Visibility.Collapsed;
        if (!wasLocked)
        {
            DisarmChat();
            HideMini();
        }

        KeyTitle.Text = checking ? KeyViews.TitleChecking : KeyViews.Title;
        string message = checking ? KeyViews.Checking : KeyViews.Message(state, savedTail);
        Say(KeyMsg, message, problem: !checking && KeyViews.IsProblem(state));
        KeyRetry.Visibility = !checking && KeyViews.CanRetry(state, hasSavedKey: savedTail is not null) ? Visibility.Visible : Visibility.Collapsed;
        KeyGo.IsEnabled = KeyBox.IsEnabled = !checking;
        if (!wasLocked && _built) ShowPage();          // 생성자 안에서는 마지막 ShowPage 가 그린다
        else if (wasLocked) UpdateHeader();
        if (!checking && IsLoaded) KeyBox.Focus();
    }

    private void RenderKeySettings()
    {
        if (_keyState.Lease is { } lease)
        {
            KeyOwner.Text = KeyViews.Owner(lease);
            KeyOwner.ToolTip = KeyOwner.Text;
            KeyDetail.Text = KeyViews.Detail(_keyState, KeyNow());
        }
        string notice = KeyViews.Notice(_keyState, KeyNow());
        KeyNotice.Text = notice;
        KeyNotice.Visibility = notice.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        KeyNotice.Foreground = (Brush)FindResource(_keyState.RefusedLater is not null ? "Red" : "Muted");
    }

    private static DateTimeOffset KeyNow() => new(Clock());

    private void Say(TextBlock line, string text, bool problem)
    {
        line.Text = text;
        line.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        line.Foreground = (Brush)FindResource(problem ? "Red" : "Muted");
    }

    /// <summary>잠겨 있으면 키 화면만 (다른 화면은 다 숨긴다). 잠겼으면 true.</summary>
    private bool ShowKeyPage()
    {
        PageKey.Visibility = _locked ? Visibility.Visible : Visibility.Collapsed;
        if (!_locked) return false;
        PageDungeon.Visibility = PageBlack.Visibility = PageHomework.Visibility = PageMap.Visibility =
            PageCalc.Visibility = PageChat.Visibility = PageSettings.Visibility = Visibility.Collapsed;
        BackBtn.Visibility = Visibility.Collapsed;
        UpdateHeader();
        return true;
    }
}
