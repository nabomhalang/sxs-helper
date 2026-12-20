using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Sxs.Core;
using Sxs.Core.Accounts;
using Sxs.Core.Calc;
using Sxs.Core.Homework;

namespace Sxs.App;

/// <summary>
/// 계정: 왼쪽 메뉴의 계정 목록(둘 이상일 때) · 설정 화면의 계정 묶음. 목록 다루기 · 글은 <see cref="AccountBook"/> · <see cref="AccountViews"/> 가 하고,
/// 여기서는 칸을 놓고, 계정이 바뀌면 계정마다 따로인 화면(던전 · 일일 숙제 · 계산기)을 새 계정 것으로 다시 채운다.
/// </summary>
public partial class MainWindow
{
    private string _acctShown = "";             // 그려 둔 계정 줄 (바뀌었을 때만 다시 만든다)
    private bool _acctRail;                     // 왼쪽 메뉴가 아이콘만인가
    private string? _acctRemoveAsk;             // 「지우기」 를 한 번 누른 계정 (한 번 더 누르면 지운다)
    private DispatcherTimer? _acctRemoveTimer;
    private const double AcctRoom = 40;         // 왼쪽 메뉴의 계정 칸이 이보다 낮으면(한 줄이 다 안 보임) 감춘다

    /// <summary>설정 화면을 보고 있나 (창을 안 띄운 시험에서도 맞게: 보이기 값으로 본다).</summary>
    private bool OnSettingsPage => PageSettings.Visibility == Visibility.Visible;

    /// <summary>도움말: 빈 글이면 없앤다. 못 누르는 것(잠김)에도 까닭이 뜨게 한다.</summary>
    private static void Tip(FrameworkElement control, string? text)
    {
        control.ToolTip = string.IsNullOrEmpty(text) ? null : text;
        ToolTipService.SetShowOnDisabled(control, true);
    }

    /// <summary>설정 파일이 있는 폴더 (계정마다의 기록 파일도 이 아래).</summary>
    private string DataDir => System.IO.Path.GetDirectoryName(_store.FilePath) is { Length: > 0 } dir ? dir : AppPaths.DataRoot;

    private void InitAccounts()
    {
        AcctFoot.Text = AccountViews.Foot;
        AcctRemoveSub.Text = AccountViews.RemoveSub;
        AcctOpen.Tag = CalcViews.PlaceholderDate;      // 빈 칸의 본보기 글
        AcctAddBtn.Click += (_, _) => AddAccount();
        AcctRemoveBtn.Click += (_, _) => PressRemoveAccount();
        AcctName.TextChanged += (_, _) => TypeAccountName();
        AcctName.LostFocus += (_, _) => LeaveAccountName();
        AcctOpen.TextChanged += (_, _) => TypeAccountOpen();
        // 창이 아주 낮아 한 줄도 안 들어가면 잘린 조각을 보이지 않는다 (자리를 바꾸지 않게 투명하게만 — 설정 화면에서는 그대로 바꿀 수 있다)
        AcctPanel.SizeChanged += (_, _) =>
        {
            bool fits = AcctPanel.ActualHeight >= AcctRoom;
            AcctPanel.Opacity = fits ? 1.0 : 0.0;
            AcctPanel.IsHitTestVisible = fits;
        };

        if (_files.Homework is { } table)
            foreach (var tier in table.Tiers)
            {
                var radio = new RadioButton { GroupName = "accttier", Content = tier.Name, Tag = tier.Id, Style = Look("Seg"), Padding = new Thickness(4, 0, 4, 0) };
                AutomationProperties.SetName(radio, "과금 단계 " + tier.Name);
                Tip(radio, tier.Sub);
                radio.Checked += (_, _) =>
                {
                    if (_filling) return;
                    ChangeHomework(HomeworkPlan.ChooseTier(table, _settings.Homework, (string)radio.Tag));
                    RenderAccounts();
                };
                AcctTierBox.Children.Add(radio);
            }
        else AcctTierLine.Visibility = AcctTierRow.Visibility = Visibility.Collapsed;
        RenderAccounts(fill: true);
    }

    /// <summary>계정 줄 · 지금 계정 칸을 지금 설정에 맞춘다. 글자 칸(이름 · 열린 날)은 <paramref name="fill"/> 일 때만 옮겨 적는다 (계정이 바뀐 뒤 · 설정 화면에 들어올 때).</summary>
    private void RenderAccounts(bool fill = false)
    {
        var view = AccountViews.Build(_settings, _files.Homework, Today(), _host.Snapshot().Running);
        bool asking = _acctRemoveAsk == view.Current.Id;
        string shown = string.Join('\n', view.Rows.Select(r => $"{r.Id}\t{r.Name}\t{r.Sub}\t{r.Current}")) + $"\n{view.Locked}\t{_acctRail}";
        if (shown != _acctShown)
        {
            _acctShown = shown;
            DrawAccountMenu(view);
            DrawAccountRows(view);
        }
        AcctPanel.Visibility = Seen(view.Many);
        AcctCount.Text = view.Count;
        AcctAddBtn.IsEnabled = view.CanAdd;
        AcctAddBtn.Opacity = view.CanAdd ? 1.0 : 0.5;
        // 못 더하는 까닭(도는 중 · 여덟 개 다 참)은 도움말이 아니라 줄에 적는다
        AcctAddSub.Text = view.AddTip.Length > 0 ? view.AddTip : AccountViews.AddSub;

        // 지금 계정 칸: 설정 화면을 보고 있을 때만 옮겨 적는다 (다른 화면에서 같은 값을 적는 중일 수 있으므로)
        if (fill || OnSettingsPage)
        {
            // 글자 칸은 계정이 바뀌었거나 설정 화면에 들어올 때만 옮겨 적는다 — 적고 있는 글(못 쓰는 이름 포함)을 도중에 되돌리지 않게
            if (fill)
            {
                if ((AcctName.Text ?? "") != view.Current.Name) AcctName.Text = view.Current.Name;
                if ((AcctOpen.Text ?? "") != _settings.Calc.Open) AcctOpen.Text = _settings.Calc.Open;
                AcctNameHint.Visibility = Visibility.Collapsed;
            }
            bool keep = _filling;
            _filling = true;        // 단계 칸만 옮기고 숙제를 다시 고르지 않게
            try
            {
                foreach (var radio in AcctTierBox.Children.OfType<RadioButton>()) radio.IsChecked = radio.Tag as string == view.Tier;
            }
            finally
            {
                _filling = keep;
            }
            AcctTierSub.Text = view.TierSub;
            var open = CalcText.Date(_settings.Calc.Open, Today());
            string hint = _settings.Calc.Open.Trim().Length == 0 ? "" : open is { } day ? $"{day.Year}년 {day.Month}월 {day.Day}일" : "날짜로 읽지 못했어요 · " + CalcViews.PlaceholderDate;
            AcctOpenHint.Text = hint;
            AcctOpenHint.Foreground = Br(hint.Length > 0 && open is null ? "Red" : "Muted");
            AcctOpenHint.Visibility = Seen(hint.Length > 0);
        }
        AcctForm.IsEnabled = !view.Locked;
        AcctForm.Opacity = view.Locked ? 0.5 : 1.0;
        Tip(AcctForm, view.Locked ? AccountViews.LockTip : null);
        AcctRemoveLine.Visibility = AcctRemoveRow.Visibility = Seen(view.Many);
        AcctRemoveBtn.IsEnabled = view.CanRemove;
        AcctRemoveBtn.Content = asking ? AccountViews.RemoveAsk : "지우기";
        AcctRemoveBtn.Foreground = Br(asking ? "Red" : "Ink");
        AcctRemoveSub.Text = asking ? $"「{view.Current.Name}」 계정을 지워요 · 한 번 더 누르면 되돌릴 수 없어요" : AccountViews.RemoveSub;
        Tip(AcctRemoveSub, AcctRemoveSub.Text);
    }

    /// <summary>왼쪽 메뉴의 계정 목록: 누르면 그 계정으로. 메뉴가 아이콘만이면 이름의 첫 글자만.</summary>
    private void DrawAccountMenu(AccountsView view)
    {
        AcctHead.Visibility = Seen(!_acctRail);
        AcctList.Children.Clear();
        AcctList.Opacity = view.Locked ? 0.5 : 1.0;
        Button? now = null;
        foreach (var row in view.Rows)
        {
            var name = new TextBlock
            {
                Text = _acctRail ? row.Initial : row.Name,
                FontSize = 12.5,
                FontWeight = row.Current ? FontWeights.SemiBold : FontWeights.Medium,
                Foreground = Br(row.Current ? "Ink" : "Muted"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = _acctRail ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            };
            FrameworkElement content = name;
            if (!_acctRail)
            {
                var grid = Columns(GridLength.Auto, new GridLength(1, GridUnitType.Star));
                grid.Children.Add(new Ellipse
                {
                    Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(1, 0, 9, 0),
                    Fill = row.Current ? Br("AccentText") : Brushes.Transparent, Stroke = row.Current ? null : Br("Gray"), StrokeThickness = 1.2,
                });
                Grid.SetColumn(name, 1);
                grid.Children.Add(name);
                content = grid;
            }
            var button = new Button { Style = Look("ListBtn"), Content = content, Margin = new Thickness(0, 1, 0, 1), IsEnabled = !view.Locked };
            if (row.Current) button.Background = Br("Fill");
            AutomationProperties.SetName(button, "계정 " + row.Name);
            Tip(button, view.Locked ? AccountViews.LockTip : row.Current ? $"{row.Name} · 지금 쓰는 계정이에요" : $"{row.Name} · 누르면 이 계정으로 바꿔요");
            string id = row.Id;
            button.Click += (_, _) => SwitchAccount(id);
            AcctList.Children.Add(button);
            if (row.Current) now = button;
        }
        // 계정이 많아 목록이 굴러가면 쓰는 계정이 보이는 자리로
        var shown = now;
        if (shown is not null) Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(shown.BringIntoView));
    }

    /// <summary>설정 화면의 계정 줄: 이름 · 요약 · 「쓰는 중」 이거나 「이 계정으로」.</summary>
    private void DrawAccountRows(AccountsView view)
    {
        AcctRows.Children.Clear();
        foreach (var row in view.Rows)
        {
            var grid = Columns(GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto);
            grid.Children.Add(new Ellipse
            {
                Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0),
                Fill = row.Current ? Br("AccentText") : Brushes.Transparent, Stroke = row.Current ? null : Br("Gray"), StrokeThickness = 1.3,
            });
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            var title = new TextBlock { Text = row.Name, Style = Look("RowTitle") };
            var sub = new TextBlock { Text = row.Sub, Style = Look("RowSub") };
            Tip(title, row.Name);
            Tip(sub, row.Sub);
            words.Children.Add(title);
            words.Children.Add(sub);
            Grid.SetColumn(words, 1);
            grid.Children.Add(words);
            FrameworkElement right;
            if (row.Current)
                right = new TextBlock { Text = "쓰는 중", Foreground = Br("AccentText"), FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };
            else
            {
                var pick = new Button { Style = Look("BtnS"), Content = "이 계정으로", VerticalAlignment = VerticalAlignment.Center, IsEnabled = !view.Locked, Opacity = view.Locked ? 0.5 : 1.0 };
                AutomationProperties.SetName(pick, $"{row.Name} 계정으로 바꾸기");
                Tip(pick, view.Locked ? AccountViews.LockTip : null);
                string id = row.Id;
                pick.Click += (_, _) => SwitchAccount(id);
                right = pick;
            }
            Grid.SetColumn(right, 2);
            grid.Children.Add(right);
            AcctRows.Children.Add(new Border { Style = Look("Row"), Child = grid });
            AcctRows.Children.Add(new Border { Style = Look("RowLine") });
        }
    }

    // ───── 바꾸기 · 더하기 · 이름 · 지우기 ─────

    /// <summary>그 계정으로 바꾼다. 매크로가 도는 동안에는 안 바꾼다 (돌고 있는 것은 시작한 계정의 설정 · 장부로 도는 중이라).</summary>
    internal void SwitchAccount(string id)
    {
        if (_host.Snapshot().Running) return;
        var next = AccountBook.Switch(_settings, id);
        if (ReferenceEquals(next, _settings) || next.AccountId == AccountBook.Current(_settings).Id) return;
        Save(next);
        AccountChanged();
    }

    private void AddAccount()
    {
        if (_host.Snapshot().Running) return;
        var added = AccountBook.Add(_settings);
        if (!added.Ok) return;      // 까닭은 줄에 이미 적혀 있다 (여덟 개 다 참)
        // 지운 계정의 id 를 물려받았을 수 있다 → 옛 기록(오늘 한 것 · 산 장부)을 잇지 않게 먼저 비운다
        AccountFiles.Forget(DataDir, added.Id);
        Save(AccountBook.Switch(added.Settings, added.Id));
        AccountChanged();
        // 이름부터 고치게: 이름 칸으로 가서 통째로 골라 둔다
        NavSettings.IsChecked = true;
        AcctName.Focus();
        AcctName.SelectAll();
    }

    /// <summary>이름 칸에 적는 대로 적어 둔다. 못 쓰는 이름(빈칸 · 겹침)이면 까닭만 보이고 적어 둔 이름은 그대로.</summary>
    private void TypeAccountName()
    {
        var current = AccountBook.Current(_settings);
        string text = AcctName.Text ?? "";
        if (text.Trim() == current.Name)
        {
            AcctNameHint.Visibility = Visibility.Collapsed;
            return;
        }
        if (!OnSettingsPage) return;    // 사람이 적은 것만 (이 칸은 설정 화면에서만 적을 수 있다)
        var change = AccountBook.Rename(_settings, current.Id, text);
        AcctNameHint.Text = change.Problem;
        AcctNameHint.Visibility = Seen(!change.Ok);
        if (!change.Ok || _host.Snapshot().Running) return;
        Save(change.Settings);
        RenderAccounts();
        UpdateHeader();
    }

    /// <summary>이름 칸을 떠날 때: 못 쓰는 이름을 적다 말았으면 적어 둔 이름으로 되돌린다.</summary>
    private void LeaveAccountName()
    {
        string name = AccountBook.Current(_settings).Name;
        if ((AcctName.Text ?? "") != name) AcctName.Text = name;
        AcctNameHint.Visibility = Visibility.Collapsed;
    }

    /// <summary>서버가 열린 날: 계산기의 같은 칸과 한 값이다 (여기서 적으면 계산기 칸도 같이 바뀐다).</summary>
    private void TypeAccountOpen()
    {
        string text = AcctOpen.Text ?? "";
        // 설정 화면에서 사람이 적은 것만: 계산기에서 같은 값을 적는 중에 이쪽이 되돌리면 안 된다
        if (text == _settings.Calc.Open || !OnSettingsPage || _host.Snapshot().Running) return;
        Save(_settings with { Calc = _settings.Calc with { Open = text } });
        if (_calcFields.TryGetValue("open", out var field) && (field.Box.Text ?? "") != text) field.Box.Text = text;
        RenderAccounts();
    }

    /// <summary>「지우기」: 한 번 누르면 묻고, 몇 초 안에 한 번 더 누르면 지운다 (그 계정의 기록 파일도).</summary>
    private void PressRemoveAccount()
    {
        if (_host.Snapshot().Running) return;
        var current = AccountBook.Current(_settings);
        if (_acctRemoveAsk != current.Id)
        {
            _acctRemoveAsk = current.Id;
            _acctRemoveTimer ??= new DispatcherTimer { Interval = AccountViews.RemoveWait };
            _acctRemoveTimer.Tick -= ForgetRemoveAsk;
            _acctRemoveTimer.Tick += ForgetRemoveAsk;
            _acctRemoveTimer.Stop();
            _acctRemoveTimer.Start();
            RenderAccounts();
            return;
        }
        var gone = AccountBook.Remove(_settings, current.Id);
        if (!gone.Ok)
        {
            ForgetRemoveAsk(null, EventArgs.Empty);
            return;
        }
        Save(gone.Settings);
        AccountFiles.Forget(DataDir, current.Id);
        AccountChanged();
    }

    private void ForgetRemoveAsk(object? sender, EventArgs e)
    {
        _acctRemoveTimer?.Stop();
        if (_acctRemoveAsk is null) return;
        _acctRemoveAsk = null;
        RenderAccounts();
    }

    // ───── 창 없이 시험할 때 ─────

    /// <summary>계정 화면의 단추 · 칸을 사람처럼 누른다. 잠겼거나 안 보이는 것은 사람도 못 누르므로 그대로 둔다.</summary>
    private void PressAccount(string what)
    {
        var click = new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent);
        static int At(string text) => int.Parse(text[(text.IndexOf(':', StringComparison.Ordinal) + 1)..], System.Globalization.CultureInfo.InvariantCulture);
        switch (what)
        {
            case "add":
                if (AcctAddBtn.IsEnabled) AcctAddBtn.RaiseEvent(click);
                break;
            case "remove":
                if (AcctRemoveRow.Visibility == Visibility.Visible && AcctRemoveBtn.IsEnabled && AcctForm.IsEnabled) AcctRemoveBtn.RaiseEvent(click);
                break;
            case "forget":      // 「정말 지우기」 를 안 누르고 기다린 것
                ForgetRemoveAsk(null, EventArgs.Empty);
                break;
            case "blur":
                LeaveAccountName();     // 창을 안 띄운 시험에서는 칸이 포커스를 못 받아서 떠나는 일을 직접 부른다
                break;
            case var menu when menu.StartsWith("menu:", StringComparison.Ordinal):
                if (AcctPanel.Visibility == Visibility.Visible && AcctList.Children.OfType<Button>().ElementAtOrDefault(At(menu)) is { IsEnabled: true } item) item.RaiseEvent(click);
                break;
            case var row when row.StartsWith("row:", StringComparison.Ordinal):
                if (AcctRows.Children.OfType<Border>().Where(b => b.Child is Grid).ElementAtOrDefault(At(row))?.Child is Grid grid
                    && grid.Children.OfType<Button>().FirstOrDefault() is { IsEnabled: true } pick) pick.RaiseEvent(click);
                break;
            case var name when name.StartsWith("name=", StringComparison.Ordinal):
                if (!AcctForm.IsEnabled) break;
                AcctName.Text = name[5..];      // TextChanged 가 바로 온다
                break;
            case var open when open.StartsWith("open=", StringComparison.Ordinal):
                if (!AcctForm.IsEnabled) break;
                AcctOpen.Text = open[5..];
                break;
            case var tier when tier.StartsWith("tier:", StringComparison.Ordinal):
                if (AcctForm.IsEnabled && AcctTierRow.Visibility == Visibility.Visible) AcctTierBox.Children.OfType<RadioButton>().First(r => r.Tag as string == tier[5..]).IsChecked = true;
                break;
            default: throw new ArgumentException("모르는 계정 단추: " + what);
        }
    }

    /// <summary>던전 화면에 골라져 있는 것.</summary>
    internal string DescribeDungeonPick() => $"dungeon={Picked(DungeonGrid)} difficulty={Picked(DiffGrid)}";

    /// <summary>계산기의 「서버가 열린 날」 칸에 적혀 있는 글.</summary>
    internal string CalcOpenText => _calcFields.TryGetValue("open", out var open) ? open.Box.Text ?? "" : "";

    /// <summary>계정 화면에 보이는 것 (왼쪽 메뉴 · 설정의 줄 · 지금 계정 칸).</summary>
    internal string DescribeAccounts()
    {
        static string Text(object? c) => c switch { TextBlock t => Plain(t), Grid g => string.Join("", g.Children.OfType<TextBlock>().Select(Plain)), _ => "" };
        var menu = AcctList.Children.OfType<Button>().Select(b => Text(b.Content) + (ReferenceEquals(b.Background, Br("Fill")) ? "*" : ""));
        var rows = AcctRows.Children.OfType<Border>().Where(b => b.Child is Grid).Select(b => (Grid)b.Child).Select(g =>
        {
            var words = g.Children.OfType<StackPanel>().First().Children.OfType<TextBlock>().Select(Plain).ToArray();
            string right = g.Children.OfType<Button>().FirstOrDefault() is { } pick ? (pick.IsEnabled ? "[이 계정으로]" : "[잠김]") : "쓰는 중";
            return $"{words[0]}|{words[1]}|{right}";
        });
        string tier = AcctTierBox.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as string ?? "-";
        return $"menu={AcctPanel.Visibility == Visibility.Visible}[{string.Join(",", menu)}] rows=[{string.Join(" / ", rows)}] count={AcctCount.Text} name=[{AcctName.Text}] hint=[{(AcctNameHint.Visibility == Visibility.Visible ? AcctNameHint.Text : "")}] " +
               $"open=[{AcctOpen.Text}] openHint=[{(AcctOpenHint.Visibility == Visibility.Visible ? AcctOpenHint.Text : "")}] tier={tier} remove={(AcctRemoveRow.Visibility == Visibility.Visible ? AcctRemoveBtn.Content : "-")} " +
               $"add={AcctAddBtn.IsEnabled} addSub=[{Plain(AcctAddSub)}] locked={!AcctForm.IsEnabled} head=[{Plain(SubTitle)}] saved={AccountBook.Current(_settings).Name}/{_settings.Calc.Open}/{_settings.Homework.Tier}/{_settings.Dungeon.DifficultyId}";
    }

    /// <summary>
    /// 지금 계정이 바뀐 뒤 (바꾸기 · 더하기 · 지우기): 계정마다 따로인 것을 다시 읽고, 던전 · 일일 숙제 · 계산기의 칸을 새 계정 것으로 채운다.
    /// </summary>
    private void AccountChanged()
    {
        _acctRemoveTimer?.Stop();
        _acctRemoveAsk = null;
        _notice = null;
        try
        {
            FillDungeonControls();
        }
        catch (Exception e)
        {
            CrashLog.Write(e);
        }
        if (_files.Homework is { } table)
        {
            // 오늘 한 것 · 대신 사기의 확인과 지난 결과는 계정마다 따로
            _todayPath = AccountFiles.Today(DataDir, AccountBook.Current(_settings).Id);
            _today = HomeworkTodo.Load(_todayPath, Clock(), table.ResetHour);
            _hwConfirm = null;
            _hwLast = null;
            _hwLastFresh = false;
            RenderHomework();
        }
        if (_files.Calc is { } calc) FillCalcForms(calc);
        RenderAccounts(fill: true);
        UpdateHeader();
        RenderCalc();
        RenderMacro();
    }
}
