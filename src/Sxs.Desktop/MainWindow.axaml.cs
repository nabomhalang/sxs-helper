using System.Diagnostics;
using System.Globalization;
using System.IO;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Sxs.Core;
using Sxs.Core.Accounts;
using Sxs.Core.Calc;
using Sxs.Core.Mac;
using Sxs.Core.Emulators;
using Sxs.Core.Homework;
using Sxs.Core.Licensing;
using Sxs.Core.Maps;
using Sxs.Core.People;
using Sxs.Core.Run;
using Sxs.Core.Screens;
using Sxs.Core.Updates;
using Sxs.Licensing;

namespace Sxs.Desktop;

public partial class MainWindow : Window
{
    /// <summary>화면 확인 결과 · 입력이 잘못됐다는 안내. 매크로가 멈춰 있는 동안 상태 띠에 대신 보인다 (다음에 시작하면 지워진다).</summary>
    private sealed record Notice(ViewTone Tone, string Pill, string Title, string Sub);

    private readonly SettingsStore _store;
    private readonly UpdateFlow _flow;
    private readonly MacroHost _host;
    private readonly GameFiles _files;
    private readonly PeopleStore _people;
    private bool _blackOpen;            // 블랙리스트 화면 (던전에서 한 단계 들어간 화면)
    private int _peopleShown = -1;      // 블랙리스트 화면에 그린 때의 장부 판 (매크로가 최근 만난 사람을 남기면 바뀐다)
    private MapCard _mapCard = MapViews.Idle;   // 화면 지도 「지금 화면」 카드 (멈춰 있을 때 · 도는 중엔 매크로가 본 화면)
    private readonly Dictionary<string, (Border Chip, TextBlock Text, bool Popup)> _mapChips = new(StringComparer.Ordinal);
    private string _mapNow = "";                // 칠해 둔 조각 (화면 id)
    private UnknownScreens? _unknownStore;      // 모은 화면 수를 셀 때만 쓴다 (남기는 것은 매크로 쪽 인스턴스)
    private bool _unknownDirty = true;          // 모은 화면 수를 다시 세야 하나 (화면 지도를 열 때 · 기록에 「남겼어요」 가 나올 때)
    private readonly bool _animate;
    private readonly DispatcherTimer _tick;
    private AppSettings _settings;
    private bool _sheetShown;
    private bool _filling;          // 저장해 둔 설정을 칸에 채우는 동안에는 다시 저장하지 않는다
    private int _macroQueued;       // 매크로 쪽 그리기가 창 스레드에 이미 줄 서 있나
    private long _shownLines;
    private bool _wasRunning;
    private bool _checking;         // 「지금 화면 확인」 중
    private Notice? _notice;
    private string _title = "";
    private bool _emuChecking;
    private DateTime _emuChecked = DateTime.MinValue;

    /// <param name="chat">채팅 화면이 맥에 닿는 곳 (없으면 아무것도 못 하는 것 — 창 없이 시험할 때)</param>
    internal MainWindow(SettingsStore store, AppSettings settings, UpdateFlow flow, MacroHost host, GameFiles files, PeopleStore people, bool animate,
        IMacChat? chat = null, GatherSource? gather = null, LicenseGate? gate = null)
    {
        _gather = gather;
        _store = store;
        _chat = chat ?? new NoChat();
        _settings = settings;
        _flow = flow;
        _host = host;
        _files = files;
        _people = people;
        _animate = animate;
        _tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _tick.Tick += (_, _) => RenderMacro();

        InitializeComponent();
        KeepWordsTogether(this);
        // 키 확인: 다른 무엇보다 먼저 잠글지 정한다 (작은 창 · 채팅 일꾼이 잠긴 채로 켜지지 않게)
        if (gate is not null) PrepareGate(gate);

        // ───── 업데이트 · 설정 화면 (무엇이 고장 나도 이쪽은 살아 있어야 한다) ─────
        VersionText.Text = flow.CurrentVersion;
        AutoCheck.IsChecked = settings.CheckUpdatesOnStart;
        DataPathText.Text = AppPaths.DataRoot;
        Tip(DataPathText, AppPaths.DataRoot);
        ShowUpdatedBanner(settings.LastRunVersion, flow.CurrentVersion);

        // 제목 줄 · 이름 자리를 잡고 창을 옮긴다 (두 번 누르면 맥 설정대로 크게)
        TitleBar.PointerPressed += DragWindow;
        Brand.PointerPressed += DragWindow;
        BannerClose.Click += (_, _) => UpdatedBanner.IsVisible = false;
        CheckBtn.Click += async (_, _) => await CheckAsync(manual: true);
        AutoCheck.Click += (_, _) => Save(_settings with { CheckUpdatesOnStart = AutoCheck.IsChecked == true });
        OpenDataBtn.Click += (_, _) => OpenDataFolder();
        EmuDirBtn.Click += (_, _) => PickEmuDir();
        EmuDirAutoBtn.Click += (_, _) => SetEmuDir(null);
        SheetPrimary.Click += async (_, _) =>
        {
            if (_flow.CanReplace) await _flow.AcceptAsync();
            else OpenReleasePage();
        };
        SheetSecondary.Click += (_, _) => SheetSecondaryPressed();
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        NavDungeon.OnChecked(() => ShowPage());
        NavHomework.OnChecked(() => ShowPage());
        NavMap.OnChecked(() => ShowPage());
        NavCalc.OnChecked(() => ShowPage());
        NavChat.OnChecked(() => ShowPage());
        NavSettings.OnChecked(() => ShowPage());

        // 내려받는 중에는 다른 스레드에서 불린다 → 창 스레드로 넘긴다
        _flow.Changed += () =>
        {
            if (Dispatcher.UIThread.CheckAccess()) RenderUpdate();
            else Dispatcher.UIThread.Post(RenderUpdate);
        };
        if (ScreenText.Parent is Control titleBox) titleBox.SizeChanged += (_, e) => { if (e.WidthChanged) FitTitle(); };
        Opened += async (_, _) =>
        {
            PlaceWindow();
            CheckEmulator();
            if (_settings.CheckUpdatesOnStart) await CheckAsync(manual: false);
        };
        Activated += (_, _) => { if (DateTime.Now - _emuChecked > TimeSpan.FromSeconds(10)) CheckEmulator(); };

        // ───── 던전 화면 ─────
        try
        {
            InitDungeon();
        }
        catch (Exception e)
        {
            // 던전 화면을 못 꾸며도 창은 켜진다
            CrashLog.Write(e);
            _notice = new Notice(ViewTone.Warn, "확인이 필요해요", "던전 화면을 준비하지 못했어요", e.Message);
        }
        try
        {
            InitPeople();
        }
        catch (Exception e)
        {
            CrashLog.Write(e);
        }
        try
        {
            InitMap();
        }
        catch (Exception e)
        {
            CrashLog.Write(e);
        }
        try
        {
            InitHomework();
        }
        catch (Exception e)
        {
            CrashLog.Write(e);
        }
        try
        {
            InitAccounts();
        }
        catch (Exception e)
        {
            CrashLog.Write(e);
        }
        try
        {
            InitChat();
        }
        catch (Exception e)
        {
            CrashLog.Write(e);
        }
        // 매크로 스레드에서 불린다 → 창 스레드로 넘기되, 줄이 쏟아져도 한 번만 그린다
        _host.Changed += () =>
        {
            if (Interlocked.Exchange(ref _macroQueued, 1) == 1) return;
            Dispatcher.UIThread.Post(() =>
            {
                Interlocked.Exchange(ref _macroQueued, 0);
                RenderMacro();
                KeyBlocks();        // 쓰는 중에 키가 끊겼으면 멈춘 지금 키 화면으로
            });
        };

        InitLayout();
        InitMini();
        Closing += (_, _) => KeepPlace();
        Closed += (_, _) => _mini?.Close();
        if (!_locked) _chat.Wake();         // 채팅 일꾼 (키를 확인하기 전에는 안 켜 둔다 · 이미 켜져 있으면 그대로)

        _built = true;
        ShowPage();
        RenderUpdate();
        RenderMacro();
    }

    /// <summary>창 없이 그림으로 뽑을 때: 줄 서 있는 그리기를 기다리지 않고 지금 모습으로 다시 그린다.</summary>
    internal void Refresh()
    {
        RenderUpdate();
        RenderMacro();
        RenderChat();
    }

    /// <summary>창 없이 그림으로 뽑을 때: 설정 화면으로 바꾼다.</summary>
    internal void ShowSettingsPage() => NavSettings.IsChecked = true;

    internal void ShowBlackPage() => OpenBlack();

    /// <summary>true 면 「시작하기」 가 보기만 한다 — 찍고 읽기만 하고 누르지 않는다. 창 없이 단추 길을 시험할 때만 켠다 (--drive).</summary>
    internal bool LookOnly { get; init; }

    /// <summary>창 없이 시험할 때: 「시작하기 · 멈추기」 단추를 진짜로 누른 것처럼 Click 을 일으킨다.</summary>
    internal void ClickStart() => StartBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>창 없이 시험할 때: 지금 창에 보이는 것 한 줄.</summary>
    internal string Describe() =>
        $"button={StartBtn.Content} enabled={StartBtn.IsEnabled} pill={PillText.Text} title={Plain(ScreenText)} sub={Plain(ScreenSub)} cycles={CyclesText.Text} shown={LogPanel.Children.Count}";

    // ───── 창 없이 블랙리스트 화면 단추를 눌러 볼 때 (--click-black) ─────

    /// <summary>지금 보이는 화면 · 블랙리스트 화면의 칸들을 한 줄로.</summary>
    internal string DescribeBlack()
    {
        string page = PageBlack.IsVisible ? "black" : PageSettings.IsVisible ? "settings"
            : PageMap.IsVisible ? "map" : PageCalc.IsVisible ? "calc" : PageHomework.IsVisible ? "homework"
            : PageChat.IsVisible ? "chat" : "dungeon";
        static int Rows(Panel panel) => panel.Children.OfType<Border>().Count(b => b.Child is Grid);
        string msg = BlackMsg.IsVisible ? Plain(BlackMsg) : "";
        return $"page={page} back={BackBtn.IsVisible} title={PageTitle.Text} blocked={BlockedCount.Text} rows={Rows(BlockedPanel)} seen={Rows(SeenPanel)} " +
               $"row={BlackCountText.Text} rowEnabled={BlackBtn.IsEnabled} settingsLocked={!SettingsPanel.IsEnabled} name=[{BlackName.Text}] msg=[{msg}]";
    }

    /// <summary>차단한 사람(seen=false) · 최근 만난 사람(seen=true) 목록에서 이름이 title 인 줄의 단추. 없으면 null.</summary>
    internal Button? PersonButton(bool seen, string title) =>
        (seen ? SeenPanel : BlockedPanel).Children.OfType<Border>()
            .Select(b => b.Child as Grid)
            .Where(g => g?.Children.OfType<StackPanel>().FirstOrDefault()?.Children.OfType<TextBlock>().FirstOrDefault()?.Text == title)
            .Select(g => g!.Children.OfType<Button>().FirstOrDefault())
            .FirstOrDefault();

    /// <summary>이름으로 단추를 누른다: black · back · add · import 는 Click, dungeon · settings 는 왼쪽 메뉴를 고른 것처럼 · hw:… 는 일일 숙제 화면.</summary>
    internal void Press(string what)
    {
        var click = new RoutedEventArgs(Button.ClickEvent);
        if (what.StartsWith("hw:", StringComparison.Ordinal))
        {
            PressHomework(what[3..]);
            return;
        }
        if (what.StartsWith("chat:", StringComparison.Ordinal))
        {
            PressChat(what[5..]);
            return;
        }
        if (what.StartsWith("acct:", StringComparison.Ordinal))
        {
            PressAccount(what[5..]);
            return;
        }
        switch (what)
        {
            case "black": BlackBtn.RaiseEvent(click); break;
            case "back": BackBtn.RaiseEvent(click); break;
            case "sheet:go": if (SheetPrimary.IsVisible) SheetPrimary.RaiseEvent(click); break;
            case "sheet:back": if (SheetSecondary.IsVisible) SheetSecondary.RaiseEvent(click); break;
            case "add": BlackAdd.RaiseEvent(click); break;
            case "dungeon":
                NavDungeon.IsChecked = true;
                NavDungeon.RaiseEvent(click);
                break;
            case "settings": NavSettings.IsChecked = true; break;
            case "mini": MiniBtn.RaiseEvent(click); break;
            case "mini-toggle":
                MiniToggle.IsChecked = MiniToggle.IsChecked != true;
                MiniToggle.RaiseEvent(click);
                break;
            case "map": NavMap.IsChecked = true; break;
            case "calc": NavCalc.IsChecked = true; break;
            case var calc when calc.StartsWith("calc:", StringComparison.Ordinal): PressCalc(calc[5..]); break;
            case var map when map.StartsWith("gather:", StringComparison.Ordinal): PressGather(map[7..]); break;
            case "map-site": MapTabSite.IsChecked = true; break;
            case "map-screens": MapTabScreens.IsChecked = true; break;
            case "map-reload": MapReloadBtn.RaiseEvent(click); break;
            case "map-browse": MapBrowseBtn.RaiseEvent(click); break;
            case "homework": NavHomework.IsChecked = true; break;
            case "chat": NavChat.IsChecked = true; break;
            case var dir when dir.StartsWith("emudir:", StringComparison.Ordinal):
                if (EmuDirBtn.IsEnabled) SetEmuDir(dir.Length > 7 ? dir[7..] : null);
                break;
            case var emu when emu.StartsWith("emu:", StringComparison.Ordinal):
                // 도는 중엔 칸이 잠겨서 사람도 못 누른다
                if (EmuKindBox.IsEnabled) EmuKindBox.Children.OfType<RadioButton>().First(r => r.Tag as string == emu[4..]).IsChecked = true;
                break;
            case var set when set.StartsWith("set:", StringComparison.Ordinal):
                PressDungeon(set[4..], click);
                break;
            case "collect":
                // 스위치: 잠겨 있으면 사람도 못 누른다
                if (!CollectToggle.IsEnabled) return;
                CollectToggle.IsChecked = CollectToggle.IsChecked != true;
                CollectToggle.RaiseEvent(click);
                break;
            default: throw new ArgumentException("모르는 단추: " + what);
        }
    }

    internal void TypeName(string text) => BlackName.Text = text;

    /// <summary>업데이트 알림 창을 한 줄로 (창 없이 시험할 때).</summary>
    internal string DescribeSheet() =>
        $"phase={_flow.Phase} sheet={_sheetShown} title=[{Plain(SheetTitle)}] go={(SheetPrimary.IsVisible ? SheetPrimary.Content : "-")} back={(SheetSecondary.IsVisible ? SheetSecondary.Content : "-")} progress={SheetProgress.IsVisible}:{SheetPercent.Text}";

    /// <summary>지금 화면 이름 (제목 줄).</summary>
    internal string PageName => PageTitle.Text ?? "";

    /// <summary>쓰는 에뮬레이터 칸들을 한 줄로.</summary>
    internal string DescribeEmulator() =>
        $"emu={Picked(EmuKindBox)} enabled={EmuKindBox.IsEnabled} name={EmuName.Text} dir=[{Plain(EmuDirTitle)}: {Plain(EmuDirText)}] auto={EmuDirAutoBtn.IsVisible} foot=[{Plain(EmuFoot)}] state=[{Plain(LdText)}]";

    /// <summary>던전 화면 칸을 누른 것처럼: dungeon:id · difficulty:id · hours:0 · cycles:50 (직접) · breaks · thumbs · partner · claim.</summary>
    private void PressDungeon(string what, RoutedEventArgs click)
    {
        if (!SettingsPanel.IsEnabled) return;
        var parts = what.Split(':');
        switch (parts[0])
        {
            case "dungeon": DungeonGrid.Children.OfType<RadioButton>().First(r => r.Tag as string == parts[1]).IsChecked = true; break;
            case "difficulty": DiffGrid.Children.OfType<RadioButton>().First(r => r.Tag as string == parts[1]).IsChecked = true; break;
            case "hours": HoursBox.Children.OfType<RadioButton>().First(r => r.Tag as string == parts[1]).IsChecked = true; break;
            case "cycles":
                CX.IsChecked = true;
                CustomCycles.Text = parts[1] + "가";      // 글자를 섞어 쳐도 숫자만 남는다
                CustomCycles.RaiseEvent(new RoutedEventArgs(LostFocusEvent));
                break;
            default:
                var toggle = parts[0] switch { "breaks" => BreakToggle, "thumbs" => ThumbToggle, "partner" => PartnerToggle, _ => ClaimToggle };
                toggle.IsChecked = toggle.IsChecked != true;
                toggle.RaiseEvent(click);
                break;
        }
    }

    /// <summary>화면 지도 화면의 칸들을 한 줄로.</summary>
    internal string DescribeMap() =>
        $"card=[{Plain(MapScreenText)}] sub=[{Plain(MapScreenSub)}] now={_mapNow} zones={MapPanel.Children.OfType<StackPanel>().Count()} chips={_mapChips.Count} " +
        $"count={MapCount.Text} collect={CollectToggle.IsChecked} collectEnabled={CollectToggle.IsEnabled} unknown={Plain(UnknownCount)} probe={MapProbeBtn.IsEnabled} head={Plain(SubTitle)}";

    /// <summary>창 없이 그림으로 뽑을 때: 칠한 조각까지 굴린다 (창이 화면에 안 떠서 스스로는 안 굴러간다 · 자리를 잡은 뒤에 부른다).</summary>
    internal void ScrollMapToNow()
    {
        if (_mapChips.TryGetValue(_mapNow, out var now)) now.Chip.BringIntoView();
    }

    /// <summary>창 없이 그림으로 뽑을 때: 화면 지도 화면으로 바꾸고, id 가 있으면 「지금 화면 확인」 이 그 화면이라고 답한 것처럼.</summary>
    internal void ShowMapPage(string? screenId)
    {
        NavMap.IsChecked = true;
        MapTabScreens.IsChecked = true;
        if (screenId is { Length: > 0 }) _mapCard = MapViews.Checked(new ScreenCheckResult(ProbeResult.Ok, "", "", []) { ScreenId = screenId }, _files.Atlas);
        RenderMacro();
    }

    /// <summary>던전 화면 칸을 한 줄로.</summary>
    internal string DescribeDungeon() =>
        $"dungeon={PickedLabel()} hours={Picked(HoursBox)} cycles={(CX.IsChecked == true ? "x" + CustomCycles.Text : Picked(CyclesBox))} " +
        $"breaks={BreakToggle.IsChecked} thumbs={ThumbToggle.IsChecked} partner={PartnerToggle.IsChecked} claim={ClaimToggle.IsChecked} head={Plain(SubTitle)}";

    /// <summary>키를 누른 것처럼: 이름 칸에서는 그 칸에, 그 밖에는 창에.</summary>
    internal void PressKey(Key key, bool inNameBox)
    {
        Control target = inNameBox ? BlackName : this;
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = key, Source = target });
    }

    /// <summary>창 없이 그림으로 뽑을 때: 에뮬레이터 상태 줄.</summary>
    internal void ShowEmulatorState(bool? running, string problem) => RenderEmulator(running, problem);

    /// <summary>큰 제목(지금 화면 …): 한 줄에 들어가면 크게, 길면 줄여서 두 줄까지. 그래도 넘치면 … (마우스를 올리면 전체)</summary>
    private void SetTitle(string text)
    {
        _title = text;
        FitTitle();
    }

    /// <summary>제목 칸의 지금 폭에 맞춘다 (창이 좁으면 칸도 좁다). 칸 폭이 바뀔 때도 불린다.</summary>
    private void FitTitle()
    {
        double room = ScreenText.Parent is Control box && box.Bounds.Width > 0 ? box.Bounds.Width : 370;
        double width = 0;
        foreach (char c in _title) width += c >= 0x1100 ? 1.0 : c == ' ' ? 0.3 : 0.58;
        bool oneLine = width * 23.5 <= room;
        ScreenText.FontSize = oneLine ? 26 : 21;
        ScreenText.LineHeight = oneLine ? 32 : 27;
        ScreenText.MaxHeight = oneLine ? 32 : 54;
        if (!string.Equals(Plain(ScreenText), _title, StringComparison.Ordinal)) ScreenText.Text = _title;
        Tip(ScreenText, _title);
    }

    private void DragWindow(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.ClickCount == 2) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        else BeginMoveDrag(e);
    }

    private void ShowPage()
    {
        if (ShowKeyPage()) return;
        bool settings = NavSettings.IsChecked == true, map = NavMap.IsChecked == true, homework = NavHomework.IsChecked == true, chat = NavChat.IsChecked == true, calc = NavCalc.IsChecked == true;
        if (settings || map || homework || chat || calc) _blackOpen = false;        // 다른 메뉴로 가면 블랙리스트 화면은 닫힌다
        bool dungeon = !settings && !map && !homework && !chat && !calc;
        PageDungeon.IsVisible = dungeon && !_blackOpen;
        PageBlack.IsVisible = dungeon && _blackOpen;
        PageHomework.IsVisible = homework;
        PageMap.IsVisible = map;
        PageCalc.IsVisible = calc;
        PageChat.IsVisible = chat;
        PageSettings.IsVisible = settings;
        BackBtn.IsVisible = _blackOpen;
        UpdateHeader();
        RenderMapSite();
        RenderCalc();
        if (settings) RenderAccounts(fill: true);       // 들어올 때마다 지금 값으로 (다른 화면에서 같은 값을 고쳤을 수 있다)
        if (chat) RenderChat();
        if (map)
        {
            RefreshUnknownCount();
            // 지금 화면 조각이 아래에 있으면 거기까지 굴린다
            if (_mapChips.TryGetValue(_mapNow, out var now)) Dispatcher.UIThread.Post(() => now.Chip.BringIntoView(), DispatcherPriority.Loaded);
        }
    }

    private void UpdateHeader()
    {
        if (_locked)
        {
            PageTitle.Text = "키";
            SubTitle.Text = KeyHeader;
            Tip(SubTitle, KeyHeader);
            return;
        }
        string sub;
        if (NavSettings.IsChecked == true)
        {
            PageTitle.Text = "설정";
            sub = (KeySettings.IsVisible ? "키 · " : "") + "계정 · 업데이트 · 에뮬레이터 · 저장 위치";
        }
        else if (NavHomework.IsChecked == true)
        {
            PageTitle.Text = "일일 숙제";
            sub = AccountViews.Tagged(_settings, HomeworkHeader());
        }
        else if (NavChat.IsChecked == true)
        {
            PageTitle.Text = "채팅";
            sub = "한글 입력칸 · 엔터로 채팅 보내기";
        }
        else if (NavCalc.IsChecked == true)
        {
            PageTitle.Text = "계산기";
            sub = AccountViews.Tagged(_settings, CalcViews.Head(CalcTab()));
        }
        else if (NavMap.IsChecked == true)
        {
            PageTitle.Text = "지도";
            sub = MapTabSite.IsChecked == true ? "재료가 다시 나는 자리예요 · 끌어서 옮기고 휠로 크게 봐요" : "지금 게임 화면이 어디인지 알려 드려요 · 아무것도 누르지 않아요";
        }
        else if (_blackOpen)
        {
            PageTitle.Text = "블랙리스트";
            sub = "여기 있는 사람이 매칭되면 수락 대신 거절해요 · 도는 중에 바꿔도 다음 매칭부터 바로 적용돼요";
        }
        else
        {
            PageTitle.Text = "던전";
            sub = "일일 던전";
            if (PickedLabel() is { Length: > 0 } label) sub += " · " + label;
            sub = AccountViews.Tagged(_settings, sub);
        }
        SubTitle.Text = sub;
        Tip(SubTitle, sub);
    }

    /// <summary>지난번에 켠 버전과 다르면 「업데이트했어요」 를 한 번 보여 주고, 지금 버전을 적어 둔다.</summary>
    private void ShowUpdatedBanner(string? last, string now)
    {
        if (last == now) return;
        if (last is not null && VersionOrder.IsNewer(now, than: last))
        {
            UpdatedText.Text = $"{now} 버전으로 업데이트했어요";
            UpdatedBanner.IsVisible = true;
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
            Tip(DataPathText, e.Message);
        }
    }

    private static void OpenDataFolder() => OpenFolder(AppPaths.DataRoot);

    private static void OpenFolder(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            if (AskEmulator) Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { dir } });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
    }

    /// <summary>스스로 바꿔 끼울 수 없을 때: 받는 곳(릴리스)을 열고 알림 창은 닫는다.</summary>
    private void OpenReleasePage()
    {
        if (_flow.Offer is not { } offer) return;
        try
        {
            if (AskEmulator) Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { $"{AppInfo.RepoUrl}/releases/tag/v{offer.Version}" } });
        }
        catch (System.ComponentModel.Win32Exception) { }
        _flow.Later();
    }

    private void SheetBack()
    {
        if (_flow.Phase == UpdatePhase.Downloading) _flow.Cancel();
        else _flow.Later();
    }

    /// <summary>왼쪽 단추: 보통은 「나중에」 · 「취소」, 업데이트에 실패한 뒤에는 「직접 받기」.</summary>
    private void SheetSecondaryPressed()
    {
        if (_flow.Phase == UpdatePhase.DownloadFailed) OpenReleasePage();
        else SheetBack();
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        if (_flow.SheetOpen || _sheetShown)
        {
            // 알림 창이 떠 있으면 Esc 는 알림 창에만 (뒤 화면은 그대로)
            if (SheetSecondary.IsVisible) { SheetBack(); e.Handled = true; }
            return;
        }
        if (_blackOpen) { CloseBlack(); e.Handled = true; return; }
        if (_hwConfirm is not null && NavHomework.IsChecked == true) { CancelAuto(); e.Handled = true; }
    }

    // ───── 던전 화면: 칸 채우기 · 고른 것 저장 ─────

    private void InitDungeon()
    {
        FillDungeonControls();
        string emu = EmulatorChoice.Id(_settings, HostOs.Mac);
        foreach (var r in EmuKindBox.Children.OfType<RadioButton>())
        {
            string id = (string)r.Tag!;
            r.IsChecked = id == emu;
            r.OnChecked(() => PickEmulator(id));
        }
        RenderEmuChoice();

        foreach (RadioButton r in HoursBox.Children) r.OnChecked(() => SaveDungeon());
        foreach (RadioButton r in CyclesBox.Children)
            r.OnChecked(() =>
            {
                CustomRow.IsVisible = CX.IsChecked == true;
                // 창이 낮으면 직접 입력 줄이 아래로 가려진다 → 보이는 데까지 굴린다
                if (CX.IsChecked == true) Dispatcher.UIThread.Post(() => CustomRow.BringIntoView(), DispatcherPriority.Loaded);
                SaveDungeon();
            });
        foreach (var toggle in new[] { BreakToggle, ThumbToggle, PartnerToggle, ClaimToggle }) toggle.Click += (_, _) => SaveDungeon();
        // 바퀴 수 칸에는 숫자만 (붙여넣기도)
        CustomCycles.TextChanged += (_, _) =>
        {
            string digits = new((CustomCycles.Text ?? "").Where(char.IsAsciiDigit).ToArray());
            if (digits != (CustomCycles.Text ?? "")) CustomCycles.Text = digits;
        };
        CustomCycles.LostFocus += (_, _) => SaveDungeon();

        StartBtn.Click += (_, _) => StartOrStop();
        ProbeBtn.Click += async (_, _) => await CheckScreenAsync();
    }

    /// <summary>던전 화면의 칸을 지금 설정 값으로 채운다 (처음 · 옛 판 설정을 가져온 뒤). 채우는 동안은 저장하지 않는다.</summary>
    private void FillDungeonControls()
    {
        _filling = true;
        try
        {
            var d = _settings.Dungeon;
            FillDungeons(d.DungeonId, d.DifficultyId);
            Check(HoursBox, DungeonSettings.HourPresets.Contains(d.MaxHours) ? d.MaxHours : new DungeonSettings().MaxHours);
            bool custom = !DungeonSettings.CyclePresets.Contains(d.MaxCycles);
            if (custom)
            {
                CX.IsChecked = true;
                CustomCycles.Text = Math.Clamp(d.MaxCycles, 1, DungeonSettings.MaxCustomCycles).ToString(CultureInfo.InvariantCulture);
            }
            else Check(CyclesBox, d.MaxCycles);
            CustomRow.IsVisible = custom;
            BreakToggle.IsChecked = d.Breaks;
            ThumbToggle.IsChecked = d.Thumbs;
            PartnerToggle.IsChecked = d.Partner;
            ClaimToggle.IsChecked = d.ClaimReward;
            CollectToggle.IsChecked = d.CollectUnknown;
        }
        finally
        {
            _filling = false;
        }
        UpdateHeader();
    }

    private RadioButton NewSeg(string group, string text, string tag)
    {
        var radio = new RadioButton
        {
            Theme = Th("Seg"),
            GroupName = group,
            Tag = tag,
            [ToolTip.TipProperty] = text,
            // 글자가 길면 … (마우스를 올리면 전체)
            Content = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 132 },
        };
        AutomationProperties.SetName(radio, text);
        return radio;
    }

    /// <summary>던전 칸 (목록 순서). 저장해 둔 던전이 자료에 없으면 첫 칸.</summary>
    private void FillDungeons(string wantDungeon, string wantDifficulty)
    {
        DungeonGrid.Children.Clear();
        if (_files.Data is not { } data) return;
        foreach (var dungeon in data.Dungeons)
        {
            var radio = NewSeg("dg", dungeon.Name, dungeon.Id);
            radio.IsChecked = dungeon.Id == wantDungeon;
            // 던전을 바꾸면 난이도 칸을 다시 그린다 (같은 난이도가 있으면 그대로)
            radio.OnChecked(() =>
            {
                FillDifficulties(Picked(DiffGrid) ?? "");
                UpdateHeader();
                SaveDungeon();
            });
            DungeonGrid.Children.Add(radio);
        }
        if (Picked(DungeonGrid) is null && DungeonGrid.Children.Count > 0) ((RadioButton)DungeonGrid.Children[0]).IsChecked = true;
        FillDifficulties(wantDifficulty);
    }

    private void FillDifficulties(string want)
    {
        bool filling = _filling;
        _filling = true;
        try
        {
            DiffGrid.Children.Clear();
            if (PickedDungeon() is not { } dungeon) return;
            foreach (var difficulty in dungeon.Difficulties)
            {
                var radio = NewSeg("df", difficulty.Name, difficulty.Id);
                radio.IsChecked = difficulty.Id == want;
                radio.OnChecked(() =>
                {
                    UpdateHeader();
                    SaveDungeon();
                });
                DiffGrid.Children.Add(radio);
            }
            if (Picked(DiffGrid) is null && DiffGrid.Children.Count > 0) ((RadioButton)DiffGrid.Children[0]).IsChecked = true;
        }
        finally
        {
            _filling = filling;
        }
    }

    private static string? Picked(Panel panel) =>
        panel.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as string;

    private static void Check(Panel panel, int value)
    {
        string tag = value.ToString(CultureInfo.InvariantCulture);
        foreach (var radio in panel.Children.OfType<RadioButton>()) radio.IsChecked = radio.Tag as string == tag;
    }

    private DungeonDef? PickedDungeon() => _files.Data?.Dungeons.FirstOrDefault(d => d.Id == Picked(DungeonGrid));

    /// <summary>고른 「던전 · 난이도」 (못 골랐으면 빈칸).</summary>
    private string PickedLabel()
    {
        if (PickedDungeon() is not { } dungeon) return "";
        var difficulty = dungeon.Difficulties.FirstOrDefault(f => f.Id == Picked(DiffGrid));
        return difficulty is null ? dungeon.Name : $"{dungeon.Name} · {difficulty.Name}";
    }

    /// <summary>바퀴 제한 칸에서 읽은 수. 「직접」 인데 칸이 비었거나 0 이면 null.</summary>
    private int? ReadCycles()
    {
        if (CX.IsChecked != true) return int.Parse(Picked(CyclesBox) ?? "0", CultureInfo.InvariantCulture);
        return int.TryParse((CustomCycles.Text ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n >= 1 ? n : null;
    }

    private DungeonSettings ReadDungeon() => _settings.Dungeon with
    {
        DungeonId = Picked(DungeonGrid) ?? _settings.Dungeon.DungeonId,
        DifficultyId = Picked(DiffGrid) ?? _settings.Dungeon.DifficultyId,
        MaxHours = int.Parse(Picked(HoursBox) ?? "0", CultureInfo.InvariantCulture),
        MaxCycles = ReadCycles() ?? _settings.Dungeon.MaxCycles,       // 칸이 비어 있으면 적어 둔 것을 그대로 둔다
        Breaks = BreakToggle.IsChecked == true,
        Thumbs = ThumbToggle.IsChecked == true,
        Partner = PartnerToggle.IsChecked == true,
        ClaimReward = ClaimToggle.IsChecked == true,
    };

    private void SaveDungeon()
    {
        if (_filling) return;
        var next = ReadDungeon();
        if (next != _settings.Dungeon) Save(_settings with { Dungeon = next });
    }

    // ───── 던전 화면: 시작 · 멈춤 · 화면 확인 ─────

    private void StartOrStop()
    {
        if (_host.Running)
        {
            _host.Stop();
            return;
        }
        if (KeyBlocks()) return;      // 키 화면으로 잠겨 있으면 (또는 키가 끊겨 지금 잠그면) 켜지 않는다 (작은 창 단추로도)
        if (_checking || _files.Data is null) return;
        if (Picked(DungeonGrid) is null || Picked(DiffGrid) is null)
        {
            Warn("던전을 골라 주세요", "던전 · 난이도를 못 골랐어요", "");
            return;
        }
        if (ReadCycles() is null)
        {
            Warn("바퀴 수를 확인해 주세요", "바퀴 수가 비어 있어요", "직접 입력 칸에 1 이상 숫자를 넣어 주세요");
            return;
        }
        SaveDungeon();
        _notice = null;
        var (files, settings) = (_files, _settings);
        bool press = !LookOnly;
        var people = _people;
        _host.Start(hooks => Macros.Request(files, settings, people, hooks, press));
        RenderMacro();
    }

    private void Warn(string pill, string title, string sub)
    {
        _notice = new Notice(ViewTone.Warn, pill, title, sub);
        RenderMacro();
    }

    private async Task CheckScreenAsync()
    {
        if (_checking || _host.Running) return;
        _checking = true;
        RenderMacro();
        var (files, settings) = (_files, _settings);
        try
        {
            var result = await Task.Run(() => Macros.CheckScreenAsync(files, settings));
            _notice = new Notice(result.Result == ProbeResult.Ok ? ViewTone.Stop : ViewTone.Warn,
                result.Result == ProbeResult.Ok ? "멈춰 있어요" : "확인이 필요해요", result.Title, result.Sub);
            _mapCard = MapViews.Checked(result, _files.Atlas);
        }
        catch (Exception e)
        {
            CrashLog.Write(e);
            _notice = new Notice(ViewTone.Warn, "확인이 필요해요", "화면 확인이 안 됐어요", e.Message);
            _mapCard = new MapCard("화면 확인이 안 됐어요", e.Message);
        }
        _checking = false;
        RenderMacro();
        CheckEmulator();
    }

    /// <summary>설정 → 쓰는 에뮬레이터를 바꿨다: 저장하고 왼쪽 판 · 설정 칸을 그 에뮬레이터로.</summary>
    private void PickEmulator(string id)
    {
        if (_filling || _host.Running || id == EmulatorChoice.Id(_settings, HostOs.Mac)) return;
        Save(_settings with { Emulator = _settings.Emulator with { Kind = id } });
        (_emuDir, _emuDirLooked, _emuWrong) = (null, false, false);
        RenderEmuChoice();
        RenderEmulator(null, "확인하는 중이에요", checking: true);
        CheckEmulator();
        UpdateHeader();
    }

    private EmulatorKind EmuKind => EmulatorChoice.Kind(EmulatorChoice.Id(_settings, HostOs.Mac), HostOs.Mac);

    private async void PickEmuDir()
    {
        if (_host.Running) return;
        var start = await StorageProvider.TryGetFolderFromPathAsync("/Applications");
        var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = EmulatorFolder.Ask(EmuKind),
            SuggestedStartLocation = start,
            FileTypeFilter = [new FilePickerFileType("앱") { Patterns = ["*.app"], AppleUniformTypeIdentifiers = ["com.apple.application-bundle"] }],
        });
        if (picked.FirstOrDefault()?.TryGetLocalPath() is { } path) SetEmuDir(path);
    }

    /// <summary>고른 에뮬레이터 앱의 자리를 바꾼다 (null = 저절로 찾기). 그 에뮬레이터가 아니면 안 바꾸고 알려 준다.</summary>
    internal void SetEmuDir(string? picked)
    {
        if (_host.Running) return;
        var kind = EmuKind;
        string? dir = picked is null ? null : EmulatorFolder.Fix(new SystemHost(), kind, picked);
        _emuWrong = picked is not null && dir is null;
        if (!_emuWrong)
        {
            Save(EmulatorFolder.With(_settings, kind, dir));
            (_emuDir, _emuDirLooked) = (dir, false);
        }
        RenderEmuChoice();
        if (!_emuWrong) CheckEmulator();
    }

    private string? _emuDir;            // 고른 에뮬레이터 앱의 자리 (저절로 찾은 것 포함 · null 이면 아직 모름)
    private bool _emuDirLooked;         // 찾아 봤나 (찾아 봤는데 null 이면 못 찾은 것)
    private bool _emuWrong;             // 방금 고른 것이 그 에뮬레이터가 아니었나

    /// <summary>고른 에뮬레이터에 맞춰: 왼쪽 판 이름 · 앱 자리 줄 · 아래 안내.</summary>
    private void RenderEmuChoice()
    {
        var kind = EmuKind;
        EmuName.Text = EmulatorChoice.Product(kind);
        EmuDirTitle.Text = EmulatorFolder.Title(kind);
        string given = EmulatorFolder.Given(_settings, kind);
        EmuDirText.Text = _emuDir ?? (given.Length > 0 ? given : _emuDirLooked ? "못 찾았어요 · 앱을 골라 주세요" : "저절로 찾아요");
        Tip(EmuDirText, EmuDirText.Text);
        EmuDirAutoBtn.IsVisible = given.Length > 0;
        EmuFoot.Text = _emuWrong ? EmulatorFolder.Wrong(kind) : EmulatorChoice.Setup(kind);
        EmuFoot.Foreground = Br(_emuWrong ? "Red" : "Muted");
    }

    /// <summary>왼쪽 메뉴의 에뮬레이터 상태 줄을 새로 본다 (ldconsole 만 부른다 — 게임 화면은 안 건드린다).</summary>
    /// <summary>진짜 에뮬레이터에 물어보나. 창 없는 그림 · 단추 점검은 끈다 (지어낸 모습에 진짜 상태가 섞이지 않게 · ldconsole 을 안 부르게).</summary>
    internal static bool AskEmulator { get; set; } = true;

    private async void CheckEmulator()
    {
        if (_emuChecking || !AskEmulator) return;
        _emuChecking = true;
        _emuChecked = DateTime.Now;
        var settings = _settings;
        bool? running;
        string problem;
        string? dir = null;
        try
        {
            (running, problem) = await Task.Run(() => Macros.EmulatorStateAsync(settings));
            dir = await Task.Run(() => EmulatorFolder.Locate(new SystemHost(), Macros.Emulator(settings)));
        }
        catch (Exception e)
        {
            (running, problem) = (null, e.Message);
        }
        // 칸은 창 스레드에서만 적는다 (창 없이 그림을 뽑을 때는 기다린 뒤 다른 스레드로 돌아온다 — 그대로 적으면 앱이 꺼졌다)
        if (Dispatcher.UIThread.CheckAccess()) Done();
        else Dispatcher.UIThread.Post(Done);

        void Done()
        {
            _emuChecking = false;
            // 보는 사이에 다른 에뮬레이터 · 다른 자리로 바꿨으면 옛 답이다 → 다시 본다
            if (settings.Emulator != _settings.Emulator)
            {
                CheckEmulator();
                return;
            }
            RenderEmulator(running, problem);
            (_emuDir, _emuDirLooked) = (dir, true);
            RenderEmuChoice();
        }
    }

    private void RenderEmulator(bool? running, string problem, bool checking = false)
    {
        string name = Macros.EmulatorName(_settings);
        (LdText.Text, LdDot.Fill) = running switch
        {
            _ when checking => ("확인하는 중이에요", Br("Gray")),
            true => ($"{name} 켜져 있어요", Br("Green")),
            false => (Korean.Josa(name, "이", "가") + " 꺼져 있어요", Br("Orange")),
            null => (Korean.Josa(name, "을", "를") + " 못 찾았어요 · 설정에서 앱을 골라 주세요", Br("Gray")),
        };
        // 좁아서 글자가 숨으면 점에 마우스를 올려서 본다
        Tip(EmuPanel, LdText.Text + (!checking && problem.Length > 0 ? "\n" + problem : ""));
    }

    // ───── 블랙리스트 화면 (던전에서 한 단계 들어간 화면) ─────

    private void InitPeople()
    {
        BlackBtn.Click += (_, _) => OpenBlack();
        BackBtn.Click += (_, _) => CloseBlack();
        // 블랙리스트를 보다가 「던전」 을 다시 누르면 던전 화면으로
        NavDungeon.Click += (_, _) => { if (_blackOpen) CloseBlack(); };
        BlackAdd.Click += (_, _) => AddBlackName();
        BlackName.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            AddBlackName();
            e.Handled = true;
        };
        RenderBlackCount();
    }

    private void OpenBlack()
    {
        BlackMsg.IsVisible = false;
        _blackOpen = true;
        RenderBlack();
        ShowPage();
        BlockedScroll.ScrollTo(0);
        SeenScroll.ScrollTo(0);
    }

    private void CloseBlack()
    {
        _blackOpen = false;
        ShowPage();
        RenderBlackCount();
    }

    private void RenderBlackCount()
    {
        try
        {
            BlackCountText.Text = $"{_people.Black().Count}명";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            BlackCountText.Text = "";
        }
    }

    /// <summary>장부를 고친다. 못 적으면 블랙리스트 화면에 까닭을 보여 주고 false.</summary>
    private bool PeopleAction(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowBlackMsg("블랙리스트에 적지 못했어요 · " + e.Message, warn: true);
            return false;
        }
    }

    private void ShowBlackMsg(string text, bool warn)
    {
        BlackMsg.Text = text;
        BlackMsg.Foreground = Br(warn ? "Red" : "Muted");
        BlackMsg.IsVisible = true;
    }

    private void AddBlackName()
    {
        string name = (BlackName.Text ?? "").Trim();
        if (name.Length == 0)
        {
            ShowBlackMsg("이름을 적어 주세요", warn: true);
            return;
        }
        bool added = false;
        if (!PeopleAction(() => added = _people.AddName(name, DateTime.Now))) return;
        if (added)
        {
            ShowBlackMsg($"「{name}」 님을 넣었어요", warn: false);
            BlackName.Text = "";
        }
        else ShowBlackMsg($"「{name}」 님은 이미 있어요", warn: true);
        RenderBlack();
        RenderBlackCount();
    }

    /// <summary>차단한 사람 · 최근 만난 사람을 다시 그린다 (보던 자리는 그대로).</summary>
    private void RenderBlack()
    {
        int version = _people.Version;
        IReadOnlyList<BlackPerson> black;
        IReadOnlyList<SeenPerson> seen;
        try
        {
            black = _people.Black();
            seen = _people.Seen();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowBlackMsg("블랙리스트를 읽지 못했어요 · " + e.Message, warn: true);
            return;
        }
        _peopleShown = version;
        double blockedAt = BlockedScroll.Offset.Y, seenAt = SeenScroll.Offset.Y;

        BlockedCount.Text = $"{black.Count}명";
        BlockedPanel.Children.Clear();
        if (black.Count == 0) BlockedPanel.Children.Add(EmptyLine("아직 아무도 없어요"));
        foreach (var person in black)
        {
            string title = person.Name.Length > 0 ? person.Name : "(글자를 못 읽었어요)";
            string how = person.Sig.Length > 0 ? "이름 그림으로 맞춰요" : "비슷한 이름까지 맞춰요";
            string id = person.Id;
            AddRow(BlockedPanel, PersonRow(_people.BlackSig(person), title, how, "빼기", enabled: true, () =>
            {
                if (!PeopleAction(() => _people.Remove(id))) return;
                RenderBlack();
                RenderBlackCount();
            }));
        }

        SeenPanel.Children.Clear();
        if (seen.Count == 0) SeenPanel.Children.Add(EmptyLine("아직 없어요. 매크로가 수락 화면을 지나가면 같이 잡힌 사람이 여기 쌓여요"));
        foreach (var person in seen)
        {
            string title = person.Read.Length > 0 ? person.Read : "(글자를 못 읽었어요)";
            bool blocked = PeopleStore.IsBlocked(person, black);
            AddRow(SeenPanel, PersonRow(_people.SeenSig(person), title, When(person.Time) + " 매칭", blocked ? "차단됨" : "차단", enabled: !blocked, () =>
            {
                if (!PeopleAction(() => _people.AddFromSeen(person, DateTime.Now))) return;
                RenderBlack();
                RenderBlackCount();
            }));
        }
        BlockedScroll.ScrollTo(blockedAt);
        SeenScroll.ScrollTo(seenAt);
    }

    private static string When(string iso) =>
        DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture) : "";

    private void AddRow(Panel panel, Control row)
    {
        if (panel.Children.Count > 0) panel.Children.Add(new Border { Classes = { "RowLine" } });
        panel.Children.Add(row);
    }

    private TextBlock EmptyLine(string text) => new()
    {
        Text = Korean.KeepWords(text),
        Foreground = Br("Muted"),
        FontSize = 12.5,
        TextWrapping = TextWrapping.Wrap,
        LineHeight = 18,
        Margin = new Thickness(16, 14, 16, 14),
    };

    /// <summary>한 줄: [이름 그림] 이름 / 설명 [버튼]. 이름은 길면 … (마우스를 올리면 전체).</summary>
    private Border PersonRow(NameSig? sig, string title, string sub, string button, bool enabled, Action click)
    {
        // 이름 그림 칸은 넓으면 92 · 창이 좁으면 56 까지 줄어서 이름 · 매칭된 때 칸에 자리를 내준다 (여백 12 포함)
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 68, MaxWidth = 104 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var chip = new Border
        {
            Background = Br("Shot"),
            BorderBrush = Br("ShotRing"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Height = 30,
            Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (sig is not null)
        {
            var image = new Image { Source = NameImage(sig), Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
            RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
            chip.Child = image;
        }
        else
        {
            chip.Child = new TextBlock { Text = "그림 없음", Foreground = Br("Muted"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        }
        grid.Children.Add(chip);

        var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        label.Children.Add(new TextBlock { Text = title, Classes = { "RowTitle" }, TextTrimming = TextTrimming.CharacterEllipsis, [ToolTip.TipProperty] = title });
        label.Children.Add(new TextBlock { Text = sub, Classes = { "RowSub" }, TextTrimming = TextTrimming.CharacterEllipsis, [ToolTip.TipProperty] = sub });
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);

        var action = new Button
        {
            Theme = Th("BtnS"),
            Content = button,
            MinWidth = 52,
            VerticalAlignment = VerticalAlignment.Center,
            IsEnabled = enabled,
        };
        AutomationProperties.SetName(action, $"{button} · {title}");
        action.Click += (_, _) => click();
        Grid.SetColumn(action, 2);
        grid.Children.Add(action);

        return new Border { Classes = { "Row" }, Child = grid };
    }

    /// <summary>이름 그림(흰 바탕 검은 글자)을 어두운 창에 맞게 밝은 글자 · 투명 바탕으로.</summary>
    private static WriteableBitmap NameImage(NameSig sig)
    {
        var pixels = new byte[sig.Width * sig.Height * 4];
        for (int i = 0; i < sig.Ink.Length; i++)
        {
            if (!sig.Ink[i]) continue;
            pixels[i * 4] = 239;        // 파랑
            pixels[i * 4 + 1] = 237;    // 초록
            pixels[i * 4 + 2] = 236;    // 빨강
            pixels[i * 4 + 3] = 255;
        }
        var bitmap = new WriteableBitmap(new PixelSize(sig.Width, sig.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        using (var buffer = bitmap.Lock())
            for (int y = 0; y < sig.Height; y++)
                System.Runtime.InteropServices.Marshal.Copy(pixels, y * sig.Width * 4, buffer.Address + y * buffer.RowBytes, sig.Width * 4);
        return bitmap;
    }

    // ───── 화면 지도 ─────

    private void InitMap()
    {
        _unknownStore = new UnknownScreens(AppPaths.UnknownDir, new SystemClock());
        CollectToggle.IsChecked = _settings.Dungeon.CollectUnknown;
        CollectToggle.Click += (_, _) =>
        {
            if (_filling) return;
            Save(_settings with { Dungeon = _settings.Dungeon with { CollectUnknown = CollectToggle.IsChecked == true } });
        };
        InitMapSite();
        InitCalc();
        UnknownBtn.Click += (_, _) => OpenFolder(AppPaths.UnknownDir);
        MapProbeBtn.Click += async (_, _) => await CheckScreenAsync();

        if (_files.Atlas is not { } atlas)
        {
            MapCount.Text = "0곳";
            MapPanel.Children.Add(EmptyLine("화면 지도를 읽지 못했어요" + (_files.AtlasProblem.Length > 0 ? " · " + _files.AtlasProblem : "")));
            return;
        }
        MapCount.Text = $"{atlas.Screens.Count}곳";
        var muted = Br("Muted");
        bool first = true;
        foreach (var zone in MapViews.Zones(atlas))
        {
            if (!first) MapPanel.Children.Add(new Border { Classes = { "RowLine" } });
            first = false;
            // 구역 하나: 이름 / 몇 곳 + 이름 조각들
            var box = new StackPanel { Margin = new Thickness(16, 11, 16, 6) };
            var head = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            head.Children.Add(new TextBlock { Text = zone.Name, Foreground = Br("Ink"), FontSize = 12.5, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 48, 0) });
            head.Children.Add(new TextBlock { Text = $"{zone.Screens.Count}곳", Foreground = muted, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Right });
            box.Children.Add(head);
            var wrap = new WrapPanel();
            foreach (var screen in zone.Screens)
            {
                var text = new TextBlock { Text = screen.Name, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                var chip = new Border
                {
                    CornerRadius = new CornerRadius(13),
                    Height = 26,
                    MaxWidth = 220,
                    Padding = new Thickness(10, 0, 10, 0),
                    Margin = new Thickness(0, 0, 6, 6),
                    BorderThickness = new Thickness(1),
                    Child = text,
                    [ToolTip.TipProperty] = screen.IsPopup ? $"{screen.Name} · 화면 위에 뜨는 창" : screen.Name,
                };
                AutomationProperties.SetName(chip, screen.Name);
                var entry = (chip, text, screen.IsPopup);
                ChipLook(entry, now: false);
                _mapChips[screen.Id] = entry;
                wrap.Children.Add(chip);
            }
            box.Children.Add(wrap);
            MapPanel.Children.Add(box);
        }
    }

    /// <summary>조각 하나의 모양: 보통 = 회색 판 · 창(팝업) = 테두리만 · 지금 화면 = 파랑.</summary>
    private void ChipLook((Border Chip, TextBlock Text, bool Popup) c, bool now)
    {
        IBrush B(string key) => Br(key);
        if (now)
        {
            c.Chip.Background = B("AccentSoft");
            c.Chip.BorderBrush = B("AccentRing");
            c.Text.Foreground = B("AccentText");
            c.Text.FontWeight = FontWeight.SemiBold;
        }
        else
        {
            c.Chip.Background = c.Popup ? Brushes.Transparent : B("Fill");
            c.Chip.BorderBrush = c.Popup ? B("Ring") : Brushes.Transparent;
            c.Text.Foreground = c.Popup ? B("Muted") : B("Ink");
            c.Text.FontWeight = FontWeight.Normal;
        }
    }

    /// <summary>지금 화면인 조각에 색 (id 가 비었거나 지도에 없으면 색을 지운다 — 옛 화면이 칠해진 채 남지 않게).</summary>
    private void MarkChip(string id)
    {
        if (id == _mapNow) return;
        if (_mapChips.TryGetValue(_mapNow, out var old)) ChipLook(old, now: false);
        _mapNow = _mapChips.TryGetValue(id, out var next) ? id : "";
        if (_mapNow.Length == 0) return;
        ChipLook(next, now: true);
        if (PageMap.IsVisible) next.Chip.BringIntoView();
    }

    private void RenderMap(MacroSnapshot s)
    {
        var card = s.Running && s.Kind == MacroKind.Homework ? new MapCard("일일 숙제를 사는 중이에요", "숙제를 사는 동안엔 지금 화면을 따로 보여 주지 않아요")
            : s.Running ? MapViews.Running(s.Status, _files.Atlas) : _checking ? MapViews.Checking : _mapCard;
        MapScreenText.Text = card.Title;
        Tip(MapScreenText, card.Title);
        MapScreenSub.Text = card.Sub;
        Tip(MapScreenSub, card.Sub.Length > 0 ? card.Sub : null);
        MarkChip(card.ScreenId);

        // 모으기는 매크로를 시작할 때 정해진다 → 도는 중엔 잠근다
        CollectToggle.IsEnabled = !s.Running;
        CollectRow.Opacity = s.Running ? 0.5 : 1.0;
        CollectSub.Text = s.Running ? "매크로가 멈춘 뒤에 바꿀 수 있어요" : "매크로가 도는 중에 처음 보는 화면이 30초 넘게 그대로면 한 장 남겨요";
        if (_unknownDirty && PageMap.IsVisible) RefreshUnknownCount();
    }

    private void RefreshUnknownCount()
    {
        _unknownDirty = false;
        UnknownCount.Text = $"모은 화면 {_unknownStore?.Count() ?? 0}장";
    }

    // ───── 그리기: 상태(MacroHost · UpdateFlow)만 보고 화면을 맞춘다 ─────

    private void RenderMacro()
    {
        var s = _host.Snapshot();
        if (_wasRunning && !s.Running)
        {
            _mapCard = MapViews.Stopped;     // 매크로가 마지막으로 본 화면이 「지금 화면」 인 것처럼 남지 않게
            if (s.Kind == MacroKind.Homework) KeepHomeworkResult(s);
            if (s.Kind == MacroKind.Gather) KeepGatherResult(s);
        }
        // 숙제 사기 · 자동 채집은 던전 띠에 「돌았다 · 멈췄다」 로 남기지 않는다 (던전은 멈춰 있는 모습 · 도는 동안만 따로 알림)
        bool buying = s.Running && s.Kind != MacroKind.Dungeon;
        bool digging = s.Kind == MacroKind.Gather;
        var dungeon = s.Kind != MacroKind.Dungeon
            ? s with { Running = false, StopAsked = false, Status = null, Outcome = null, Problem = "", Lines = [], TotalLines = 0, Runs = 0 }
            : s;
        var view = DungeonViews.Of(dungeon, DateTime.Now, Macros.EmulatorName(_settings), PickedDungeon()?.Name ?? "", id => _files.Atlas?.Get(id)?.Name);
        if (!s.Running)
        {
            if (_files.Data is null)
                view = view with { Tone = ViewTone.Warn, Pill = "확인이 필요해요", Title = "화면 자료를 읽지 못했어요", Sub = _files.Problem + " · 프로그램을 다시 깔아 주세요" };
            else if (_checking)
                view = view with { Title = "화면 확인하는 중이에요", Sub = "잠깐만요" };
            else if (_notice is { } n)
                view = view with { Tone = n.Tone, Pill = n.Pill, Title = n.Title, Sub = n.Sub };
        }
        else if (buying)
            view = view with
            {
                Tone = s.StopAsked ? ViewTone.Warn : ViewTone.Run,
                Pill = s.StopAsked ? "멈추는 중이에요" : digging ? "재료 캐는 중" : "숙제 사는 중",
                Title = digging ? "재료를 캐는 중이에요" : "일일 숙제를 사는 중이에요",
                Sub = digging ? "다 돌거나 멈춘 뒤에 던전을 시작할 수 있어요" : "다 사거나 멈춘 뒤에 던전을 시작할 수 있어요",
            };

        var dot = Br(view.Tone switch
        {
            ViewTone.Run => "Green",
            ViewTone.Break => "AccentText",
            ViewTone.Warn => "Orange",
            _ => "Gray",
        });
        PillDot.Fill = dot;
        PillText.Text = view.Pill;
        RailDot.Fill = dot;
        RailText.Text = view.Pill;
        Tip(RailBox, view.Pill);
        SetTitle(view.Title);
        ScreenSub.Text = view.Sub;
        Tip(ScreenSub, view.Sub.Length > 0 ? view.Sub : null);
        CyclesText.Text = view.Cycles;
        ElapsedText.Text = view.Elapsed;
        BreakLabel.Text = view.BreakLabel;
        BreakText.Text = view.BreakValue;

        // 도는 중엔 못 바꾸는 칸: 잠그고, 잠겼다는 게 보이게 묶음째 흐리게 한다
        SettingsPanel.IsEnabled = !s.Running;
        SettingsPanel.Opacity = s.Running ? 0.5 : 1.0;
        EmuKindBox.IsEnabled = !s.Running;
        EmuDirBtn.IsEnabled = EmuDirAutoBtn.IsEnabled = !s.Running;
        EmuGroup.Opacity = s.Running ? 0.5 : 1.0;
        bool ready = _files.Data is not null && !_checking;
        ProbeBtn.IsEnabled = !s.Running && ready;
        MapProbeBtn.IsEnabled = ProbeBtn.IsEnabled;
        StartBtn.Content = s.Running ? "멈추기" : "시작하기";
        StartBtn.Theme = Th(s.Running ? "BtnStop" : "BtnPri");
        StartBtn.IsEnabled = s.Running ? !s.StopAsked : ready;

        _miniView = MiniViews.Of(s, view, PickedLabel() ?? "", StartBtn.IsEnabled);
        RenderMini();

        AppendLog(s);
        RenderMap(s);
        RenderAuto(s);
        RenderGatherAuto(s);
        RenderAccounts();       // 도는 동안에는 계정을 못 바꾼다 (잠금 · 풀림이 보이게)

        if (s.Running && !_tick.IsEnabled) _tick.Start();
        if (!s.Running && _tick.IsEnabled) _tick.Stop();
        if (_wasRunning && !s.Running)
        {
            // 방금 멈췄다: 기다리던 업데이트가 있으면 이제 바꿔 끼운다
            _flow.NotifyIdle();
            CheckEmulator();
        }
        _wasRunning = s.Running;

        // 매크로가 최근 만난 사람을 남겼으면 블랙리스트 화면도 다시 그린다
        if (_blackOpen && _people.Version != _peopleShown) RenderBlack();
    }

    /// <summary>기록 칸에 새 줄만 덧붙인다. 한 줄 = [시각 (너비 고정)] [내용 (길면 다음 줄)]. 덧붙임 줄(누른 자리 따위)은 흐리게.</summary>
    private void AppendLog(MacroSnapshot s)
    {
        long fresh = Math.Min(s.TotalLines - _shownLines, s.Lines.Count);
        if (fresh <= 0) return;
        _shownLines = s.TotalLines;
        var muted = Br("Muted");
        var ink = Br("Ink");
        for (int i = s.Lines.Count - (int)fresh; i < s.Lines.Count; i++)
        {
            string line = s.Lines[i];
            if (line.Contains("남겼어요: u-", StringComparison.Ordinal)) _unknownDirty = true;
            var row = new Grid { Margin = new Thickness(0, 2, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var time = new TextBlock { Text = DungeonViews.Time(line), Foreground = muted, FontSize = 12.5 };
            time.FontFeatures = Tnum;
            var text = new TextBlock
            {
                Text = Korean.KeepWords(DungeonViews.Message(line)),
                Foreground = DungeonViews.IsDetail(line) ? muted : ink,
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 18,
            };
            Grid.SetColumn(text, 1);
            row.Children.Add(time);
            row.Children.Add(text);
            LogPanel.Children.Add(row);
        }
        while (LogPanel.Children.Count > MacroHost.KeepLines) LogPanel.Children.RemoveAt(0);
        LogCount.Text = $"{LogPanel.Children.Count}줄";
        LogEmpty.IsVisible = false;
        LogScroll.ScrollToEnd();
    }

    private void RenderUpdate()
    {
        var phase = _flow.Phase;
        var offer = _flow.Offer;

        StatusText.Text = phase switch
        {
            UpdatePhase.Idle => "아직 확인하지 않았어요",
            UpdatePhase.Unavailable => "내려받은 앱에서만 확인할 수 있어요",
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
        Tip(StatusText, phase == UpdatePhase.CheckFailed ? _flow.Error : null);
        StatusText.Foreground = Br(phase is UpdatePhase.Offer ? "AccentText" : "Muted");

        var known = phase is UpdatePhase.Offer or UpdatePhase.DownloadFailed or UpdatePhase.Waiting;
        CheckBtn.Content = known ? "업데이트 보기" : "업데이트 확인";
        CheckBtn.Theme = Th(known ? "BtnTintS" : "BtnS");
        CheckBtn.IsEnabled = phase is not (UpdatePhase.Unavailable or UpdatePhase.Checking or UpdatePhase.Downloading or UpdatePhase.Applying);
        // 다른 화면을 보고 있어도 새 버전이 나온 것이 보이게
        NavSettingsDot.IsVisible = known;

        RenderSheet(phase, offer);
    }

    private void RenderSheet(UpdatePhase phase, UpdateOffer? offer)
    {
        if (!_flow.SheetOpen || offer is null) { HideSheet(); return; }

        SheetMeta.Text = $"{_flow.CurrentVersion} → {offer.Version}" + (offer.DownloadBytes > 0 ? $" · {ByteSize.Format(offer.DownloadBytes)}" : "");

        var (title, hint, progress, primary, secondary) = phase switch
        {
            UpdatePhase.Offer when !_flow.CanReplace => ("새 버전이 나왔어요", "받은 앱을 응용 프로그램 폴더에 덮어쓰면 돼요. 설정 · 블랙리스트는 그대로예요.", false, "받는 곳 열기", "나중에"),
            UpdatePhase.Offer => ("새 버전이 나왔어요", "설정 · 블랙리스트는 그대로예요. 채팅 권한은 다시 켜진 뒤에 한 번 더 허용해 주세요.", false, "지금 업데이트", "나중에"),
            UpdatePhase.Downloading => ("새 버전을 내려받고 있어요", null, true, null, "취소"),
            UpdatePhase.Waiting => ("업데이트 준비가 끝났어요", "매크로가 끝나면 바로 바꿔 끼우고 다시 켤게요.", false, null, "닫기"),
            UpdatePhase.Applying => ("다시 켜는 중이에요", "잠깐이면 새 버전으로 다시 열려요.", true, null, null),
            UpdatePhase.DownloadFailed => ("업데이트하지 못했어요", FailText(), false, "다시 시도", "직접 받기"),
            _ => ((string?)null, (string?)null, false, (string?)null, (string?)null),
        };
        if (title is null) { HideSheet(); return; }

        SheetTitle.Text = title;

        // 바뀐 점은 받을지 정할 때와 받는 동안에만 보여 준다
        var notes = phase is UpdatePhase.Offer or UpdatePhase.Downloading ? ReleaseNotes.ToLines(offer.Notes) : [];
        SheetNotesBox.IsVisible = notes.Count > 0;
        SheetNotes.Children.Clear();
        foreach (var line in notes)
        {
            var bullet = line.StartsWith("· ");
            SheetNotes.Children.Add(new TextBlock
            {
                Text = Korean.KeepWords(line),
                TextWrapping = TextWrapping.Wrap,
                FontSize = bullet ? 13 : 12,
                FontWeight = bullet ? FontWeight.Normal : FontWeight.SemiBold,
                Foreground = Br(bullet ? "Ink" : "Muted"),
                LineHeight = 19,
                Margin = new Thickness(0, SheetNotes.Children.Count == 0 ? 0 : 3, 0, 0),
            });
        }

        SheetHint.Text = hint ?? "";
        SheetHint.IsVisible = !(hint is null);
        SheetHint.Foreground = Br(phase == UpdatePhase.DownloadFailed ? "Red" : "Muted");
        Tip(SheetHint, phase == UpdatePhase.DownloadFailed ? _flow.Error : null);

        SheetProgress.IsVisible = progress;
        var percent = phase == UpdatePhase.Applying ? 100 : _flow.Percent;
        SheetPercent.Text = percent + "%";
        // 막대 길이 = 알림 창 안쪽 너비(400 − 좌우 여백 44 − 테두리 2) 에서 숫자 칸(38 + 8)을 뺀 것
        SheetBar.Width = (400 - 44 - 2 - 46) * percent / 100.0;

        SheetPrimary.Content = primary;
        SheetPrimary.IsVisible = !(primary is null);
        SheetSecondary.Content = secondary;
        SheetSecondary.IsVisible = !(secondary is null);
        SheetButtons.IsVisible = !(primary is null && secondary is null);

        ShowSheet();
    }

    /// <summary>실패한 까닭을 사람이 할 수 있는 일로 바꿔 말한다. 원래 오류 글은 도움말(마우스를 올리면)로.</summary>
    private static string FailText() =>
        "다시 시도해도 안 되면 「직접 받기」 로 받은 앱을 응용 프로그램 폴더에 덮어써 주세요. 지금 버전은 그대로 쓸 수 있어요.";

    private void ShowSheet()
    {
        if (_sheetShown) return;
        _sheetShown = true;
        Sheet.IsVisible = true;
        // 알림 창이 떠 있는 동안에는 뒤 화면으로 초점이 안 넘어가게 한다
        KeyboardNavigation.SetTabNavigation(Body, KeyboardNavigationMode.None);
        Body.IsHitTestVisible = false;
        KeyboardNavigation.SetTabNavigation(Sheet, KeyboardNavigationMode.Cycle);
        (SheetPrimary.IsVisible ? SheetPrimary : SheetSecondary).Focus();
        if (!_animate)
        {
            Sheet.Opacity = 1;
            return;
        }
        Run(Sheet, OpacityProperty, 0, 1, 200);
        Run(SheetCard, ScaleTransform.ScaleXProperty, 0.96, 1, 200);
        Run(SheetCard, ScaleTransform.ScaleYProperty, 0.96, 1, 200);
    }

    private static void Run(Control target, AvaloniaProperty property, double from, double to, int ms) =>
        _ = new Avalonia.Animation.Animation
        {
            Duration = TimeSpan.FromMilliseconds(ms),
            Easing = new Avalonia.Animation.Easings.CubicEaseOut(),
            FillMode = Avalonia.Animation.FillMode.Forward,
            Children =
            {
                new Avalonia.Animation.KeyFrame { Cue = new(0), Setters = { new Avalonia.Styling.Setter(property, from) } },
                new Avalonia.Animation.KeyFrame { Cue = new(1), Setters = { new Avalonia.Styling.Setter(property, to) } },
            },
        }.RunAsync(target);

    private void HideSheet()
    {
        if (!_sheetShown) return;
        _sheetShown = false;
        KeyboardNavigation.SetTabNavigation(Body, KeyboardNavigationMode.Continue);
        Body.IsHitTestVisible = true;
        if (CheckBtn.IsEffectivelyVisible) CheckBtn.Focus();
        Sheet.IsVisible = false;
    }
}
