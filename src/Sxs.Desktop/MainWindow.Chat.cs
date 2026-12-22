using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Sxs.Core;
using Sxs.Core.Mac;

namespace Sxs.Desktop;

/// <summary>
/// 채팅 화면 (맥): 권한 둘(손쉬운 사용 · 화면 기록) · 한글 입력칸 · 엔터로 보내기 · 발송 버튼 자리 · 최근 · 진단 복사.
/// 엔터 보기 · 누르기 · 화면 찍기는 맥 일꾼(<see cref="MacChat"/>)이 하고, 여기는 일꾼이 알려 준 상태만 그린다.
/// </summary>
public partial class MainWindow
{
    private readonly IMacChat _chat;
    private int _chatQueued;
    private int _diagShown;

    private void InitChat()
    {
        EnterToggle.Click += (_, _) => { if (!_filling) _chat.SetEnterSend(EnterToggle.IsChecked == true); };
        BarToggle.Click += (_, _) => { if (!_filling) _chat.SetKoreanBar(BarToggle.IsChecked == true); };
        SpotBtn.Click += (_, _) =>
        {
            if (_chat.State.Countdown is not null) _chat.CancelPick();
            else _chat.Pick();
        };
        SpotClearBtn.Click += (_, _) => _chat.ClearSpots();
        AxBtn.Click += (_, _) => _chat.AskAccessibility();
        ScreenBtn.Click += (_, _) => _chat.AskScreen();
        RelaunchBtn.Click += (_, _) => Relaunch();
        DiagBtn.Click += async (_, _) => await CopyDiagnosticsAsync();
        _chat.Changed += () =>
        {
            if (Interlocked.Exchange(ref _chatQueued, 1) == 1) return;
            Dispatcher.UIThread.Post(() =>
            {
                Interlocked.Exchange(ref _chatQueued, 0);
                RenderChat();
            });
        };
        RenderChat();
    }

    /// <summary>일꾼이 알려 준 지금 상태 그대로.</summary>
    private void RenderChat()
    {
        var s = _chat.State;
        bool dead = _chat.Problem.Length > 0;
        AxBtn.IsVisible = !s.Accessibility;
        AxOk.IsVisible = s.Accessibility;
        ScreenBtn.IsVisible = !s.Screen;
        ScreenOk.IsVisible = s.Screen;
        AxBtn.IsEnabled = ScreenBtn.IsEnabled = !dead;
        RelaunchRow.IsVisible = s.Asked && !s.Permitted;

        bool keep = _filling;
        _filling = true;
        EnterToggle.IsChecked = s.EnterSend;
        BarToggle.IsChecked = s.KoreanBar;
        _filling = keep;
        EnterToggle.IsEnabled = BarToggle.IsEnabled = !dead;

        var (enter, enterColor) = dead ? (_chat.Problem, "Red")
            : !s.EnterSend ? ("게임 채팅에서 엔터를 누르면 발송 버튼을 대신 눌러요", "Muted")
            : !s.Accessibility ? ("손쉬운 사용을 허용해야 움직여요", "Orange")
            : s.Spots.Count == 0 ? ("켜져 있어요 · 발송 버튼을 먼저 지정해 주세요", "Orange")
            : !s.Screen ? ("화면 기록을 허용해야 움직여요", "Orange")
            : ("켜져 있어요 · 게임 창에서 엔터를 누르면 보내요", "Green");
        Say(EnterSub, enter, enterColor);

        var (bar, barColor) = dead ? (_chat.Problem, "Red")
            : !s.KoreanBar ? ("게임에서 한글이 안 써지거나 겹칠 때 켜요", "Muted")
            : !s.Accessibility ? ("손쉬운 사용을 허용해야 움직여요", "Orange")
            : s.BarError.Length > 0 ? (s.BarError, "Red")
            : ("켜져 있어요 · 게임 창에서 ⌥ Enter 를 누르면 떠요", "Green");
        Say(BarSub, bar, barColor);

        var (spot, spotColor) = s.Countdown is { } n ? ($"{n}초 뒤에 지정해요 · 마우스를 발송 버튼 위에 올려 두세요", "AccentText")
            : s.Picking ? ("지정하는 중이에요", "AccentText")
            : s.PickError.Length > 0 ? (s.PickError, "Red")
            : s.PickDone.Length > 0 ? (s.PickDone, "Green")
            : s.Spots.Count == 0 ? ("아직 지정하지 않았어요", "Muted")
            : (string.Join(" · ", s.Spots.Select(x => x.Label)), s.Spots.All(x => x.Ok) ? "Muted" : "Orange");
        Say(SpotText, spot, spotColor);
        SpotBtn.Content = s.Countdown is not null ? "취소" : s.Spots.Count > 0 ? "다시 지정" : "지정하기";
        SpotBtn.IsEnabled = !dead && !s.Picking;
        SpotClearBtn.IsVisible = s.Spots.Count > 0 && s.Countdown is null && !s.Picking;
        SpotClearBtn.IsEnabled = !dead;

        Say(SendLast, s.Last.Length > 0 ? s.Last : "아직 엔터를 누르지 않았어요", s.Last.Length == 0 ? "Muted" : s.LastSent ? "Green" : "Orange");
        SendCount.Text = $"보냄 {s.Sent} · 안 누름 {s.Skipped}";
        SpotFoot.Foreground = Br(s.SaveError.Length > 0 ? "Red" : "Muted");
        if (s.SaveError.Length > 0) SpotFoot.Text = s.SaveError;
        DiagBtn.IsEnabled = !dead;
    }

    private static void Say(TextBlock block, string text, string color)
    {
        block.Text = block.TextWrapping == TextWrapping.NoWrap ? text : Korean.KeepWords(text);
        block.Foreground = Br(color);
        Tip(block, text);
    }

    /// <summary>문제가 생겼을 때 붙여 넣을 글: 일꾼 쪽(창 · 자리 · 권한) + 앱 버전. 누른 키 · 채팅 글은 안 든다.</summary>
    private async Task CopyDiagnosticsAsync()
    {
        int mine = ++_diagShown;
        DiagBtn.IsEnabled = false;
        string text = await _chat.DiagnosticsAsync();
        DiagBtn.IsEnabled = _chat.Problem.Length == 0;
        if (text.Length == 0)
        {
            DiagText.Text = "진단 정보를 못 모았어요";
        }
        else
        {
            await CopyAsync($"소드 x 스태프 도우미 {AppInfo.Version} (맥)\n{text}");
            DiagText.Text = "복사했어요 · 채팅에 붙여 넣어 주세요";
        }
        DiagText.IsVisible = true;
        await Task.Delay(TimeSpan.FromSeconds(6));
        if (mine == _diagShown) DiagText.IsVisible = false;
    }

    /// <summary>권한은 앱을 다시 열어야 적용되는 일이 많다 → 새로 띄우고 이건 닫는다.</summary>
    private void Relaunch()
    {
        if (_host.Running || !AskEmulator) return;
        if (AppInfo.BundlePath is { } bundle)
        {
            try { Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { "-n", bundle } }); }
            catch (System.ComponentModel.Win32Exception) { return; }
        }
        Close();
    }

    /// <summary>채팅 화면의 칸들을 한 줄로 (창 없이 시험할 때).</summary>
    internal string DescribeChat() =>
        $"ax={AxOk.IsVisible} screen={ScreenOk.IsVisible} relaunch={RelaunchRow.IsVisible} enter={EnterToggle.IsChecked}:{EnterToggle.IsEnabled} enterSub=[{Plain(EnterSub)}] bar={BarToggle.IsChecked}:{BarToggle.IsEnabled} barSub=[{Plain(BarSub)}] " +
        $"spot=[{Plain(SpotText)}] btn={SpotBtn.Content}:{SpotBtn.IsEnabled} clear={SpotClearBtn.IsVisible} last=[{SendLast.Text}] count=[{SendCount.Text}]";

    private void PressChat(string what)
    {
        var click = new RoutedEventArgs(Button.ClickEvent);
        switch (what)
        {
            case "enter":
                if (!EnterToggle.IsEnabled) return;
                EnterToggle.IsChecked = EnterToggle.IsChecked != true;
                EnterToggle.RaiseEvent(click);
                break;
            case "bar":
                if (!BarToggle.IsEnabled) return;
                BarToggle.IsChecked = BarToggle.IsChecked != true;
                BarToggle.RaiseEvent(click);
                break;
            case "spot": if (SpotBtn.IsEnabled) SpotBtn.RaiseEvent(click); break;
            case "clear": if (SpotClearBtn.IsVisible) SpotClearBtn.RaiseEvent(click); break;
            case "ax": if (AxBtn.IsVisible) AxBtn.RaiseEvent(click); break;
            case "screen": if (ScreenBtn.IsVisible) ScreenBtn.RaiseEvent(click); break;
            default: throw new ArgumentException("모르는 단추: " + what);
        }
    }
}

/// <summary>맥에 닿지 않는 채팅 (창 없이 시험할 때 기본) — 시킨 일만 적어 두고 상태는 시험이 준 것 그대로.</summary>
internal sealed class NoChat(MacChatState? state = null, string problem = "") : IMacChat
{
    public string Problem { get; set; } = problem;
    public MacChatState State { get; private set; } = state ?? new MacChatState();
    public List<string> Asked { get; } = [];
    public event Action? Changed;

    public void Set(MacChatState next)
    {
        State = next;
        Changed?.Invoke();
    }

    private void Did(string what, MacChatState next)
    {
        Asked.Add(what);
        Set(next);
    }

    public void SetEnterSend(bool on) => Did("enter:" + on, State with { EnterSend = on });
    public void SetKoreanBar(bool on) => Did("bar:" + on, State with { KoreanBar = on });
    public void Pick() => Did("pick", State with { Countdown = 3, PickError = "", PickDone = "" });
    public void CancelPick() => Did("cancel", State with { Countdown = null });
    public void ClearSpots() => Did("clear", State with { Spots = [], PickDone = "" });
    public void AskAccessibility() => Did("ax", State with { Asked = true });
    public void AskScreen() => Did("screen", State with { Asked = true });
    public Task<string> DiagnosticsAsync() => Task.FromResult("진단");

    /// <summary>일꾼이 켜져 있는 셈인가 (키 화면 시험이 본다 · <see cref="Asked"/> 에는 안 적는다).</summary>
    public bool Awake { get; private set; }

    public void Wake() => Awake = true;
    public void Sleep() => Awake = false;
    public void Dispose() { }
}
