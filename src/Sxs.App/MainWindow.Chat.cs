using System.Windows;
using System.Windows.Threading;
using Sxs.Core;
using Sxs.Core.Chat;

namespace Sxs.App;

/// <summary>
/// 채팅 화면: 「이전 버전 입력기」 스위치(블루스택 한글 밀림) · 한글 입력칸(Alt + Enter) · 엔터로 채팅 보내기(발송 버튼 지정 · 최근).
/// 판단은 <see cref="SendGate"/> · <see cref="OldIme"/>, 윈도우에 닿는 일은 <see cref="IChatPlatform"/> 가 하고 여기는 칸에 적기만 한다.
/// </summary>
public partial class MainWindow
{
    private readonly IChatPlatform _chat;
    private int _chatSent, _chatSkipped;
    private SendNote? _chatLast;
    private string _imeError = "";
    private string _enterError = "";
    private string _spotError = "";
    private string _spotDone = "";
    private DispatcherTimer? _spotCountdown;
    private int _spotLeft;
    private int _chatQueued;
    private KoreanBarWindow? _bar;
    private BarGame _barGame;
    private string _barDraft = "";          // 못 들어간 글 · 쓰다 만 글 (다음에 열 때 되살린다)
    private bool _barSending;
    private BarGame? _barQueued;            // 보내는 중에 누른 Alt + Enter → 다 보낸 뒤에 연다
    private string _barError = "";
    private string _barProblem = "";

    /// <summary>발송 버튼 지정까지 기다리는 초 (그동안 마우스를 게임의 발송 버튼 위로).</summary>
    private const int SpotSeconds = 3;

    private void InitChat()
    {
        if (_chat.WindowsBuild is > 0 and var build && !OldIme.CheckedOn(build))
            ImeFoot.Text += " 윈도우 10 에서는 아직 확인해 보지 않았어요.";
        ImeToggle.Click += (_, _) => SetOldIme(ImeToggle.IsChecked == true);
        EnterToggle.IsChecked = _settings.Chat.EnterSend;
        EnterToggle.Click += (_, _) => SetEnterSend(EnterToggle.IsChecked == true);
        BarToggle.IsChecked = _settings.Chat.KoreanBar;
        BarToggle.Click += (_, _) => SetKoreanBar(BarToggle.IsChecked == true);
        SpotBtn.Click += (_, _) => StartSpotCountdown();
        SpotClearBtn.Click += (_, _) =>
        {
            _spotError = "";
            _spotDone = "";
            Save(_settings with { Chat = _settings.Chat with { Spots = new Dictionary<string, SendSpot>(StringComparer.Ordinal) } });
            RenderChat();
        };
        Closed += (_, _) =>
        {
            _spotCountdown?.Stop();
            _chat.StopEnterSend();
            _chat.StopBarKey();
            _bar?.Close();
        };
        ArmChat();
        RenderChat();
    }

    // ───── 이전 버전 입력기 ─────

    private void SetOldIme(bool on)
    {
        _imeError = "";
        try
        {
            // 이 부팅에서 처음 바꾸는 것이면 바꾸기 전 값을 적어 둔다 (켰다 끄면 부팅 때 값으로 돌아온 것 → 다시 시작할 일 없음)
            var boot = _chat.BootTime;
            bool? before = OldIme.SameBoot(_settings.Chat.ImeChangedBoot, boot) ? _settings.Chat.ImeBefore : _chat.ReadOldIme();
            _chat.WriteOldIme(on);
            // 바꾼 때의 부팅 시각을 적어 둔다 — 다시 시작하기 전까지 「다시 시작해야 적용돼요」 를 보여 준다
            Save(_settings with { Chat = _settings.Chat with { ImeChangedBoot = boot, ImeBefore = before } });
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException or InvalidOperationException or NotSupportedException)
        {
            _imeError = "바꾸지 못했어요 · " + e.Message;
        }
        RenderChat();
    }

    /// <summary>저장된 스위치대로 채팅 단축키를 건다 (키 화면으로 잠겨 있으면 걸지 않는다 — 풀릴 때 다시 부른다).</summary>
    private void ArmChat()
    {
        if (_locked) return;
        if (_settings.Chat.EnterSend) StartEnterSend();
        if (_settings.Chat.KoreanBar) StartKoreanBar();
    }

    /// <summary>잠글 때: 걸어 둔 채팅 단축키를 푼다 (스위치 값은 그대로).</summary>
    private void DisarmChat()
    {
        _chat.StopEnterSend();
        _chat.StopBarKey();
        _bar?.Dismiss();
        _barQueued = null;
    }

    // ───── 한글 입력칸 ─────

    private void SetKoreanBar(bool on)
    {
        Save(_settings with { Chat = _settings.Chat with { KoreanBar = on } });
        if (on) StartKoreanBar();
        else
        {
            _chat.StopBarKey();
            _bar?.Dismiss();
            _barQueued = null;
            _barError = _barProblem = "";
        }
        RenderChat();
    }

    private void StartKoreanBar()
    {
        _barError = _barProblem = "";
        try
        {
            _chat.StartBarKey(
                game => Dispatcher.BeginInvoke(() => OpenBar(game)),
                problem => Dispatcher.BeginInvoke(() => { _barProblem = problem; RenderChat(); }));
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
        {
            _barError = "켜지 못했어요 · " + e.Message;
            Save(_settings with { Chat = _settings.Chat with { KoreanBar = false } });
        }
    }

    private void OpenBar(BarGame game)
    {
        if (!_settings.Chat.KoreanBar) return;
        if (_barSending)
        {
            _barQueued = _barQueued is null ? game : null;
            return;
        }
        if (_bar is null)
        {
            _bar = new KoreanBarWindow();
            _bar.Sending += SendFromBar;
            // Esc 로 닫으면 쓰던 글도 지운다. 다른 창을 눌러서 닫혔으면 다음에 그대로 이어 쓴다
            _bar.Cancelled += () =>
            {
                _barDraft = "";
                _chat.FocusGame(_barGame);
            };
            _bar.LeftBehind += text => _barDraft = text;
        }
        _barGame = game;
        var (box, work) = _chat.BarPlace(game);
        _bar.Open(box, work, _barDraft, show: AskEmulator);
    }

    private async void SendFromBar(string text)
    {
        if (_barSending) return;
        _barSending = true;
        _barDraft = text;
        var game = _barGame;
        try
        {
            // 클립보드 먼저 → 게임 앞으로 (LD플레이어는 앞으로 나오는 순간의 클립보드를 붙인다 · 거꾸로 하면 이전에 복사한 글이 붙었다)
            bool copied = await _chat.CopyAsync(text);
            // 입력칸을 숨기기 전에 게임을 앞으로 (먼저 숨기면 윈도우가 우리 다른 창을 게임 앞에 세운다)
            _chat.FocusGame(game);
            _bar?.Dismiss();
            var spot = _settings.Chat.Spots.GetValueOrDefault(game.EmulatorId);
            var note = copied ? await _chat.PasteAsync(game, spot) : new SendNote(game.EmulatorId, SendVerdict.Error, 0, DateTimeOffset.Now, ByBar: true);
            if (KoreanBarPlan.Landed(note.Verdict)) _barDraft = "";
            OnSendNote(note);
        }
        finally
        {
            _barSending = false;
        }
        if (_barQueued is { } next)
        {
            _barQueued = null;
            OpenBar(next);
        }
    }

    // ───── 엔터로 보내기 ─────

    private void SetEnterSend(bool on)
    {
        Save(_settings with { Chat = _settings.Chat with { EnterSend = on } });
        if (on) StartEnterSend();
        else
        {
            _chat.StopEnterSend();
            _enterError = "";
        }
        RenderChat();
    }

    private void StartEnterSend()
    {
        _enterError = "";
        try
        {
            _chat.StartEnterSend(() => _settings.Chat.Spots, OnSendNote);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
        {
            // 스위치는 실제 모습대로 끈다 (까닭은 줄 아래에 남김 · 다시 켜면 다시 해 봄)
            _enterError = "켜지 못했어요 · " + e.Message;
            Save(_settings with { Chat = _settings.Chat with { EnterSend = false } });
        }
    }

    /// <summary>보내는 스레드에서 불린다 → 세고, 창 스레드에 한 번만 그리기를 줄 세운다.</summary>
    private void OnSendNote(SendNote note)
    {
        if (note.Verdict == SendVerdict.Press) Interlocked.Increment(ref _chatSent);
        else Interlocked.Increment(ref _chatSkipped);
        Volatile.Write(ref _chatLast, note);
        if (Interlocked.Exchange(ref _chatQueued, 1) == 1) return;
        Dispatcher.BeginInvoke(() =>
        {
            Interlocked.Exchange(ref _chatQueued, 0);
            RenderChat();
        });
    }

    // ───── 발송 버튼 지정 ─────

    private void StartSpotCountdown()
    {
        _spotError = "";
        _spotDone = "";
        _spotLeft = SpotSeconds;
        SpotBtn.IsEnabled = false;
        SpotBtn.Content = $"{_spotLeft}초 뒤";
        SpotText.Text = "지금 마우스를 게임의 발송 버튼 위에 올려 두세요";
        SpotText.ToolTip = SpotText.Text;
        _spotCountdown?.Stop();
        _spotCountdown = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _spotCountdown.Tick += (_, _) =>
        {
            _spotLeft--;
            if (_spotLeft > 0)
            {
                SpotBtn.Content = $"{_spotLeft}초 뒤";
                return;
            }
            _spotCountdown.Stop();
            PickSpot();
        };
        _spotCountdown.Start();
    }

    private void PickSpot()
    {
        SpotPick pick;
        try { pick = _chat.PickAtCursor(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or System.Runtime.InteropServices.ExternalException or ArgumentException or InvalidOperationException)
        {
            pick = SpotPick.Fail("화면을 찍지 못했어요 · " + e.Message);
        }
        if (pick is { EmulatorId: { } emu, Spot: { } spot })
        {
            var spots = new Dictionary<string, SendSpot>(_settings.Chat.Spots, StringComparer.Ordinal) { [emu] = spot };
            Save(_settings with { Chat = _settings.Chat with { Spots = spots } });
            _spotDone = $"{ChatEmulators.Label(emu)} 발송 버튼을 지정했어요";
        }
        else _spotError = pick.Error;
        RenderChat();
    }

    // ───── 그리기 ─────

    private void RenderChat()
    {
        // 이전 버전 입력기
        bool? ime = _chat.ReadOldIme();
        ImeToggle.IsEnabled = ime is not null;
        ImeToggle.IsChecked = ime == true;
        bool pending = ime is not null && OldIme.RestartPending(_settings.Chat.ImeChangedBoot, _chat.BootTime, _settings.Chat.ImeBefore, ime);
        ImeRestartRow.Visibility = ImeRestartLine.Visibility = pending ? Visibility.Visible : Visibility.Collapsed;
        string imeSub = _imeError.Length > 0 ? _imeError
            : ime is null ? "이 PC에서는 입력기 설정을 읽지 못했어요"
            : pending ? (ime == true ? "켰어요 · 다시 시작하면 적용돼요" : "껐어요 · 다시 시작하면 적용돼요")
            : ime == true ? "켜져 있어요 · 블루스택 한글이 밀리지 않게"
            : "블루스택에서 한글이 「안녀녕하」처럼 겹칠 때 켜요";
        SetSub(ImeSub, imeSub, _imeError.Length > 0 ? "Red" : null);

        // 한글 입력칸
        BarToggle.IsChecked = _settings.Chat.KoreanBar;
        bool barBad = _barError.Length > 0 || _barProblem.Length > 0;
        SetSub(BarSub, _barError.Length > 0 ? _barError
            : _barProblem.Length > 0 ? _barProblem
            : _settings.Chat.KoreanBar ? "켜져 있어요 · 게임 창에서 Alt + Enter 를 누르면 떠요"
            : "게임에서 한글이 안 써지거나 겹칠 때 켜요", barBad ? "Red" : null);

        // 엔터로 보내기
        var spots = _settings.Chat.Spots;
        bool on = _settings.Chat.EnterSend;
        EnterToggle.IsChecked = on;
        string enterSub = _enterError.Length > 0 ? _enterError
            : on && spots.Count == 0 ? "발송 버튼 자리를 먼저 지정해 주세요"
            : on ? "켜져 있어요 · 에뮬레이터 창에서 엔터를 누르면 보내요"
            : "게임 채팅에서 엔터를 누르면 발송 버튼을 대신 눌러요";
        SetSub(EnterSub, enterSub, _enterError.Length > 0 ? "Red" : on && spots.Count == 0 ? "Orange" : null);

        if (_spotCountdown?.IsEnabled != true)
        {
            SpotBtn.IsEnabled = true;
            SpotBtn.Content = spots.Count > 0 ? "다시 지정" : "지정하기";
            // 0.9.0 에서 지정한 자리는 창 크기에 묶인 옛 꼴 → 다시 지정해 달라고
            bool outdated = spots.Values.Any(spot => spot.Version != SendGate.SpotVersion);
            var list = ChatEmulators.Order.Where(spots.ContainsKey)
                .Select(id => $"{ChatEmulators.Label(id)} · " + (spots[id].Version == SendGate.SpotVersion ? GameArea.AspectLabel(spots[id].Aspect) + " 화면" : "다시 지정해 주세요")).ToList();
            string spotText = _spotError.Length > 0 ? _spotError
                : _spotDone.Length > 0 ? _spotDone + (list.Count > 0 ? " · " + string.Join(" · ", list) : "")
                : list.Count > 0 ? string.Join(" · ", list) : "아직 지정하지 않았어요";
            SetSub(SpotText, spotText, _spotError.Length > 0 ? "Red" : _spotDone.Length > 0 ? "Green" : outdated ? "Orange" : null);
        }
        SpotClearBtn.Visibility = spots.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        // 최근
        SendCount.Text = $"보냄 {Volatile.Read(ref _chatSent)} · 안 누름 {Volatile.Read(ref _chatSkipped)}";
        var last = Volatile.Read(ref _chatLast);
        string lastText = last is null ? (on ? "아직 엔터를 누르지 않았어요" : "꺼져 있어요")
            : $"{last.At.ToLocalTime():HH:mm:ss} · {last.Text}";
        SetSub(SendLast, lastText, last is null ? null : last.Verdict == SendVerdict.Press ? "Green" : null);
    }

    /// <summary>줄 아래 작은 글 · 도움말 · 색 (null 이면 기본 흐린 색).</summary>
    private void SetSub(System.Windows.Controls.TextBlock block, string text, string? brush)
    {
        block.Text = text;
        block.ToolTip = text;
        if (brush is null) block.ClearValue(System.Windows.Controls.TextBlock.ForegroundProperty);
        else block.Foreground = (System.Windows.Media.Brush)FindResource(brush);
    }

    // ───── 창 없이 시험할 때 ─────

    /// <summary>chat:ime · chat:enter · chat:bar (스위치를 누른 것처럼) · chat:pick (기다리지 않고 바로 지정) · chat:clear · chat:say:글 (입력칸에 쓰고 Enter) · chat:esc.</summary>
    private void PressChat(string what)
    {
        var click = new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent);
        if (what.StartsWith("say:", StringComparison.Ordinal))
        {
            _bar?.Type(what[4..]);
            return;
        }
        switch (what)
        {
            case "ime":
                if (!ImeToggle.IsEnabled) return;
                ImeToggle.IsChecked = ImeToggle.IsChecked != true;
                ImeToggle.RaiseEvent(click);
                break;
            case "enter":
                EnterToggle.IsChecked = EnterToggle.IsChecked != true;
                EnterToggle.RaiseEvent(click);
                break;
            case "bar":
                BarToggle.IsChecked = BarToggle.IsChecked != true;
                BarToggle.RaiseEvent(click);
                break;
            case "esc": _bar?.Cancel(); break;
            case "pick": PickSpot(); break;
            case "clear": SpotClearBtn.RaiseEvent(click); break;
            default: throw new ArgumentException("모르는 채팅 단추: " + what);
        }
    }

    /// <summary>채팅 화면의 칸들을 한 줄로.</summary>
    internal string DescribeChat() =>
        $"ime={ImeToggle.IsChecked} imeEnabled={ImeToggle.IsEnabled} restart={ImeRestartRow.Visibility == Visibility.Visible} imeSub=[{Korean.Plain(ImeSub.Text)}] " +
        $"bar={BarToggle.IsChecked} barSub=[{Korean.Plain(BarSub.Text)}] barOpen={_bar?.IsOpen == true} barText=[{_bar?.Text}] " +
        $"enter={EnterToggle.IsChecked} enterSub=[{Korean.Plain(EnterSub.Text)}] spot=[{Korean.Plain(SpotText.Text)}] spotBtn={SpotBtn.Content} clear={SpotClearBtn.Visibility == Visibility.Visible} " +
        $"count=[{SendCount.Text}] last=[{Korean.Plain(SendLast.Text)}] head=[{Korean.Plain(SubTitle.Text)}] foot=[{Korean.Plain(ImeFoot.Text)}]";
}
