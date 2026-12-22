using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Sxs.Core;
using Sxs.Core.Homework;
using Sxs.Core.Run;

namespace Sxs.App;

/// <summary>
/// 일일 숙제 화면 = 오늘 할 일 목록: 숙제마다 둥근 체크(오늘 했나 · 08시에 풀림) · 과금 단계 · 숙제마다 횟수 → 드는 루나
/// (PowerShell 판 gui.ps1 의 Initialize-Homework · New-HwRow · Update-Homework 자리 + 체크).
/// 오른쪽 「대신 하기」 카드에서 실제 게임에서 끝까지 본 숙제(verified)를 골라(전체 선택 포함) 「시작하기」 → 한 번 더 확인 → 매크로 손잡이(<see cref="MacroHost"/>)가 산다.
/// 끝까지 산 숙제는 저절로 체크된다. 계산 · 글은 <see cref="HomeworkViews"/> · <see cref="HomeworkAutoViews"/> · <see cref="HomeworkTodo"/> 가 만들고 여기는 칸에 적기만 한다.
/// </summary>
public partial class MainWindow
{
    /// <summary>줄 왼쪽 글: 이름 / 설명 (체크하면 설명 자리에 「했어요 · 16:20」).</summary>
    private sealed record HwLabel(StackPanel Box, TextBlock Name, TextBlock Sub, string SubText);

    /// <summary>숙제 한 줄의 바뀌는 칸들.</summary>
    private sealed record HwRow(Border Row, TextBlock Count, TextBlock Cost, Button Minus, Button Plus, Dictionary<string, RadioButton> Options, CheckBox Tick, HwLabel Label);

    /// <summary>루나 안 드는 숙제 한 줄.</summary>
    private sealed record HwFreeRow(string Id, Border Row, CheckBox Tick, HwLabel Label);

    /// <summary>체크 줄 사이 실선이 시작하는 자리 (체크 동그라미 뒤 이름 첫 글자에 맞춤).</summary>
    private const double HwInset = 48;

    /// <summary>지금 시각 (창 없이 시험할 때 바꿔 끼움 — 08시 넘어가기 · 체크 시각).</summary>
    internal static Func<DateTime> Clock { get; set; } = () => DateTime.Now;

    private readonly Dictionary<string, HwRow> _hwRows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextBlock> _hwSides = new(StringComparer.Ordinal);
    private readonly List<HwFreeRow> _hwFree = [];
    private TextBlock? _hwFreeSide;
    private HomeworkToday _today = new(default, []);     // 오늘 한 숙제 (자료 폴더 homework-today.json)
    private string _todayPath = "";
    private DispatcherTimer? _dayTick;                  // 창을 켜 둔 채 08시가 지나면 체크를 비운다
    private IReadOnlyList<BuyRequest>? _hwRunItems;     // 돌고 있는 대신 사기의 살 목록 (끝나면 끝까지 산 숙제를 체크)
    private DateOnly _hwRunDay;                         // 그 대신 사기를 시작한 게임 날짜 (08시를 넘겨 끝나면 새 날에 체크하지 않는다)
    /// <summary>「대신 하기」 고르는 줄 하나: 네모 체크 · 이름 · 오른쪽 글(최대 루나 · 못 하는 까닭).</summary>
    private sealed record HwPick(CheckBox Box, TextBlock Name, TextBlock Detail);
    private readonly Dictionary<string, HwPick> _hwPicks = new(StringComparer.Ordinal);
    private HwPick? _hwPickAll;
    private PickList? _hwPickList;
    private CheckBox? _guildToggle;
    private IReadOnlyList<BuyRequest>? _hwConfirm;      // 「시작하기」 를 눌러 확인을 기다리는 살 목록 (누른 때 그대로 산다)
    private AutoLast? _hwLast;                          // 지난번 숙제 사기가 끝난 모습
    private bool _hwLastFresh;                          // 지난번 결과를 카드 제목에 보이나 (숙제를 고치면 끔)
    private AutoCardView? _hwCard;
    private string _hwLinesShown = "";

    private void InitHomework()
    {
        if (_files.Homework is not { } table)
        {
            HwPanel.Children.Add(EmptyLine("숙제 표를 읽지 못했어요" + (_files.HomeworkProblem.Length > 0 ? " · " + _files.HomeworkProblem : "") + " · 프로그램을 다시 깔아 주세요"));
            HwNote.Text = "";
            return;
        }
        // 체크는 설정 파일 옆 (설정과 따로 · 하루치 · 계정마다 따로)
        _todayPath = Sxs.Core.Accounts.AccountFiles.Today(DataDir, Sxs.Core.Accounts.AccountBook.Current(_settings).Id);
        _today = HomeworkTodo.Load(_todayPath, Clock(), table.ResetHour);
        HwReset.Text = $"{table.ResetHour:00}시에 새로";
        HwNote.Text = $"다 한 숙제는 왼쪽 동그라미를 눌러 체크해요 · 매일 {table.ResetHour:00}시에 체크가 풀려요 · 값은 12-10 조사 기준이에요\n" +
                      "「대신 하기」 의 「시험 중」 은 아직 실제 게임에서 끝까지 확인하지 못한 숙제예요 · 처음에는 지켜봐 주세요 · 끝까지 산 숙제는 저절로 체크돼요";
        _dayTick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _dayTick.Tick += (_, _) => CheckHomeworkDay();
        _dayTick.Start();
        Closed += (_, _) => _dayTick.Stop();
        HwAutoGo.Click += (_, _) => PressAuto();
        HwAutoCancel.Click += (_, _) => CancelAuto();
        InitPicks(table);

        // 단계: 넷 + 「직접」
        foreach (var tier in table.Tiers.Append(new HomeworkTier(HomeworkTable.CustomTier, "직접", "")))
        {
            var radio = new RadioButton { GroupName = "tier", Content = tier.Name, Tag = tier.Id, Style = (Style)FindResource("Seg"), Padding = new Thickness(4, 0, 4, 0) };
            System.Windows.Automation.AutomationProperties.SetName(radio, tier.Name);
            radio.Checked += (_, _) =>
            {
                if (_filling) return;
                ChangeHomework(HomeworkPlan.ChooseTier(table, _settings.Homework, (string)radio.Tag));
            };
            TierGrid.Children.Add(radio);
        }

        // 묶음마다: 제목 줄(이름 / 합계) + 둥근 판 하나에 숙제 줄들. 길드 스위치는 길드 숙제 첫 줄 앞에
        var view = HomeworkViews.Build(table, _settings.Homework);
        foreach (var group in view.Groups)
        {
            var head = new Grid { Margin = new Thickness(0, HwPanel.Children.Count == 0 ? 0 : 16, 0, 0) };
            head.Children.Add(new TextBlock { Text = group.Name, Style = (Style)FindResource("GroupHead"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(4, 0, 120, 7) });
            var side = new TextBlock { Style = (Style)FindResource("GroupSide") };
            head.Children.Add(side);
            _hwSides[group.Name] = side;
            HwPanel.Children.Add(head);
            var panel = new StackPanel();
            HwPanel.Children.Add(new Border { Style = (Style)FindResource("Group"), Child = panel });
            foreach (var row in group.Rows)
            {
                if (row.Id == group.GuildSwitchBefore) AddHwRow(panel, GuildRow(table));
                AddHwRow(panel, HomeworkRow(table, table.Item(row.Id)!));
            }
        }

        // 루나 안 드는 숙제: 목록 맨 아래 묶음 (체크만)
        if (table.Free.Count > 0)
        {
            var head = new Grid { Margin = new Thickness(0, 16, 0, 0) };
            head.Children.Add(new TextBlock { Text = HomeworkViews.FreeGroup, Style = (Style)FindResource("GroupHead"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(4, 0, 120, 7) });
            _hwFreeSide = new TextBlock { Style = (Style)FindResource("GroupSide") };
            head.Children.Add(_hwFreeSide);
            HwPanel.Children.Add(head);
            var panel = new StackPanel();
            HwPanel.Children.Add(new Border { Style = (Style)FindResource("Group"), Child = panel });
            foreach (var free in table.Free)
            {
                var label = RowLabel(free.Name, free.Sub, unsure: "");
                var tick = TickBox(free.Id, free.Name);
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.Children.Add(tick);
                Grid.SetColumn(label.Box, 1);
                grid.Children.Add(label.Box);
                var row = new Border { Padding = new Thickness(16, 7, 16, 7), MinHeight = 48, Child = grid };
                AddHwRow(panel, row);
                _hwFree.Add(new HwFreeRow(free.Id, row, tick, label));
            }
        }
        HwPanel.SizeChanged += (_, e) => { if (e.WidthChanged) FitHomeworkRows(); };
        RenderHomework();
    }

    /// <summary>「하루 3,665 루나 · 남은 것 2,310 루나」 를 좁을 때 「·」 에서만 줄을 바꾸게 (한 덩이 안의 빈칸은 안 끊기는 빈칸으로).</summary>
    private static string KeepParts(string text) =>
        string.Join(" · ", text.Split(" · ").Select(part => part.Replace(' ', '\u00A0')));

    /// <summary>목록이 이보다 좁으면 줄마다 값 칸을 숨긴다 (체크 · 이름 · 「값 확인 전」 · 횟수가 먼저 · 값은 묶음 머리 · 오른쪽 카드에 있음).</summary>
    private const double HwNarrow = 420;

    private void FitHomeworkRows()
    {
        bool narrow = HwPanel.ActualWidth > 0 && HwPanel.ActualWidth < HwNarrow;
        foreach (var row in _hwRows.Values) row.Cost.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>체크 줄 사이 실선은 이름 첫 글자부터.</summary>
    private void AddHwRow(Panel panel, UIElement row)
    {
        if (panel.Children.Count > 0) panel.Children.Add(new Border { Style = (Style)FindResource("RowLine"), Margin = new Thickness(HwInset, 0, 0, 0) });
        panel.Children.Add(row);
    }

    /// <summary>줄 맨 왼쪽 둥근 체크 (오늘 했나). 누르면 바로 저장 · 설정과 따로.</summary>
    private CheckBox TickBox(string id, string name)
    {
        var tick = new CheckBox { Style = (Style)FindResource("Tick"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-5, 0, 7, 0), ToolTip = "오늘 했어요" };
        System.Windows.Automation.AutomationProperties.SetName(tick, $"{name} 오늘 했어요");
        tick.Click += (_, _) =>
        {
            if (_filling) return;
            SetTick(id, tick.IsChecked == true);
        };
        return tick;
    }

    /// <summary>줄 왼쪽: 이름(+ 「값 확인 전」) / 설명. 길면 … (마우스를 올리면 전체).</summary>
    private HwLabel RowLabel(string title, string sub, string unsure)
    {
        var box = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        // 왼쪽 붙임 Grid [이름 * | 딱지 Auto]: 딱지는 늘 다 보이고 이름이 먼저 줄며(…), 짧으면 딱지가 이름 바로 뒤에 붙는다
        var head = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var name = new TextBlock { Text = title, Style = (Style)FindResource("RowTitle"), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = title };
        head.Children.Add(name);
        if (unsure.Length > 0)
        {
            // 게임 화면으로 아직 다 못 본 값
            var tag = new Border
            {
                Background = (Brush)FindResource("Fill"),
                CornerRadius = new CornerRadius(9),
                Height = 18,
                Padding = new Thickness(7, 0, 7, 0),
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "값 확인 전", Foreground = (Brush)FindResource("Orange"), FontSize = 10.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                ToolTip = unsure + " · 게임 화면으로 확인하면 지울 표시예요",
            };
            Grid.SetColumn(tag, 1);
            head.Children.Add(tag);
        }
        box.Children.Add(head);
        var subText = new TextBlock { Text = sub, Style = (Style)FindResource("RowSub"), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = sub.Length > 0 ? sub : null };
        if (sub.Length == 0) subText.Visibility = Visibility.Collapsed;
        box.Children.Add(subText);
        return new HwLabel(box, name, subText, sub);
    }

    /// <summary>숙제 한 줄: (체크) · 이름 / 설명 · [등급] · 드는 루나 · [−] 횟수 [+].</summary>
    private Border HomeworkRow(HomeworkTable table, HomeworkItem item)
    {
        var grid = new Grid();
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        var tick = TickBox(item.Id, item.Name);
        grid.Children.Add(tick);
        var label = RowLabel(item.Name, item.Sub, item.Unsure);
        Grid.SetColumn(label.Box, 1);
        grid.Children.Add(label.Box);

        // 등급을 고르는 숙제 (길드 도구 150 / 450)
        var options = new Dictionary<string, RadioButton>(StringComparer.Ordinal);
        if (item.Options.Count > 0)
        {
            var seg = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var option in item.Options)
            {
                var radio = new RadioButton { GroupName = "hwopt_" + item.Id, Content = option.Name, Tag = option.Id, ToolTip = option.Tip, Style = (Style)FindResource("Seg"), Height = 24, Padding = new Thickness(9, 0, 9, 0) };
                System.Windows.Automation.AutomationProperties.SetName(radio, $"{item.Name} {option.Name}");
                radio.Checked += (_, _) =>
                {
                    if (_filling) return;
                    ChangeHomework(HomeworkPlan.ChooseOption(table, _settings.Homework, item.Id, (string)radio.Tag));
                };
                seg.Children.Add(radio);
                options[option.Id] = radio;
            }
            var box = new Border { Style = (Style)FindResource("SegBox"), CornerRadius = new CornerRadius(14), Child = seg };
            Grid.SetColumn(box, 2);
            grid.Children.Add(box);
        }

        var cost = new TextBlock { Style = (Style)FindResource("RowValue"), FontSize = 12.5, MinWidth = 62, TextAlignment = TextAlignment.Right, Margin = new Thickness(12, 0, 12, 0) };
        Grid.SetColumn(cost, 3);
        grid.Children.Add(cost);

        // [−] 횟수 [+] 를 알약 하나에
        Button Step(int delta)
        {
            var mark = new Path
            {
                Data = Geometry.Parse(delta < 0 ? "M0,5 L10,5" : "M0,5 L10,5 M5,0 L5,10"),
                Stroke = (Brush)FindResource("Ink"),
                StrokeThickness = 1.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Width = 10,
                Height = 10,
            };
            var button = new Button { Style = (Style)FindResource("Step"), Content = mark, ToolTip = delta < 0 ? "한 번 줄이기" : "한 번 늘리기" };
            System.Windows.Automation.AutomationProperties.SetName(button, $"{item.Name} {(delta < 0 ? "줄이기" : "늘리기")}");
            button.Click += (_, _) => ChangeHomework(HomeworkPlan.Step(table, _settings.Homework, item.Id, delta));
            return button;
        }
        var minus = Step(-1);
        var plus = Step(+1);
        var count = new TextBlock { Foreground = (Brush)FindResource("Ink"), FontSize = 13.5, FontWeight = FontWeights.SemiBold, Width = 22, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Typography.SetNumeralAlignment(count, FontNumeralAlignment.Tabular);
        var stepper = new Border
        {
            Background = (Brush)FindResource("Fill"),
            CornerRadius = new CornerRadius(14),
            Height = 28,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { minus, count, plus } },
        };
        Grid.SetColumn(stepper, 4);
        grid.Children.Add(stepper);

        var row = new Border { Style = (Style)FindResource("Row"), MinHeight = 50, Child = grid };
        _hwRows[item.Id] = new HwRow(row, count, cost, minus, plus, options, tick, label);
        return row;
    }

    /// <summary>「길드에 들어가 있어요」 스위치 줄 (길드 묶음의 첫 줄).</summary>
    private Border GuildRow(HomeworkTable table)
    {
        var grid = SwitchGrid();
        var label = RowLabel("길드에 들어가 있어요", "끄면 길드 기부 · 도구 대여 · 길드 토벌을 빼요", unsure: "");
        Grid.SetColumn(label.Box, 1);
        grid.Children.Add(label.Box);
        var toggle = new CheckBox { Style = (Style)FindResource("Switch"), VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(toggle, "길드에 들어가 있어요");
        toggle.Click += (_, _) =>
        {
            if (_filling) return;
            ChangeHomework(HomeworkPlan.SetGuild(table, _settings.Homework, toggle.IsChecked == true));
        };
        Grid.SetColumn(toggle, 2);
        grid.Children.Add(toggle);
        _guildToggle = toggle;
        return new Border { Style = (Style)FindResource("Row"), MinHeight = 50, Child = grid };
    }

    // ───── 대신 하기: 고르기 (전체 선택 + 대신 하는 흐름이 있는 숙제마다 한 줄) ─────

    /// <summary>
    /// 카드의 고르는 줄을 만든다. 줄 전체가 누르는 자리 (네모 체크 · 이름 · 오른쪽 글). 고르면 설정에 남고(ChangeHomework — 확인 중이던 것은 닫힘),
    /// 확인 전 숙제는 흐리게 · 못 누름. 흐름이 없는 숙제는 줄이 없고 아래 한 줄로 알린다.
    /// </summary>
    private void InitPicks(HomeworkTable table)
    {
        HwPick Make(string name, string automation)
        {
            var title = new TextBlock { Text = name, Foreground = (Brush)FindResource("Ink"), FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            var detail = new TextBlock { Foreground = (Brush)FindResource("Muted"), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
            Typography.SetNumeralAlignment(detail, FontNumeralAlignment.Tabular);
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(title);
            Grid.SetColumn(detail, 1);
            grid.Children.Add(detail);
            var box = new CheckBox { Style = (Style)FindResource("Pick"), Content = grid };
            System.Windows.Automation.AutomationProperties.SetName(box, automation);
            return new HwPick(box, title, detail);
        }

        _hwPickAll = Make("전체 선택", "대신 할 숙제 전체 선택");
        _hwPickAll.Name.FontWeight = FontWeights.SemiBold;
        _hwPickAll.Box.Click += (_, _) =>
        {
            if (_filling || _hwPickList is not { } list) return;
            // 다 골랐으면 다 풀고, 아니면(일부 · 없음) 고를 수 있는 것을 다 고른다 — 확인한 숙제만 (HomeworkPlan.PickAll)
            ChangeHomework(HomeworkPlan.PickAll(table, _settings.Homework, on: list.All != PickAllState.All));
        };
        HwPickAllHost.Content = _hwPickAll.Box;

        foreach (var row in HomeworkAutoViews.Picks(table, _settings.Homework).Rows)
        {
            var pick = Make(row.Name, $"{row.Name} 대신 하기");
            string id = row.Id;
            pick.Box.Click += (_, _) =>
            {
                if (_filling) return;
                ChangeHomework(HomeworkPlan.SetAutoBuy(table, _settings.Homework, id, pick.Box.IsChecked == true));
            };
            HwPickRows.Children.Add(pick.Box);
            _hwPicks[id] = pick;
        }
        HwPickFoot.Text = _hwPicks.Count < table.Paid.Count + table.Free.Count ? "나머지 숙제는 아직 대신 못 해요 · 왼쪽 목록에서 손으로 체크해요" : "";
        HwPickFoot.Visibility = HwPickFoot.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_hwPicks.Count == 0) HwPicks.Visibility = Visibility.Collapsed;
    }

    /// <summary>고르는 줄을 지금 모습으로: 고름 · 못 누름(확인 전 · 사는 중) · 오른쪽 글(오늘 하면 최대 루나 · 아니면 까닭 흐리게).</summary>
    private void RenderPicks(HomeworkTable table, bool buying)
    {
        var list = HomeworkAutoViews.Picks(table, _settings.Homework, _today);
        _hwPickList = list;
        bool keep = _filling;
        _filling = true;
        try
        {
            foreach (var row in list.Rows)
            {
                if (!_hwPicks.TryGetValue(row.Id, out var pick)) continue;
                pick.Box.IsChecked = row.Picked;
                pick.Box.IsEnabled = row.CanPick && !buying;
                pick.Box.ToolTip = $"{row.Name} · {row.Tip}";     // 좁으면 이름이 … 로 잘려서 전체 이름도 같이
                pick.Detail.Text = row.Detail;
                pick.Detail.Foreground = (Brush)FindResource(row.Ready ? "Ink" : "Muted");
                pick.Name.Foreground = (Brush)FindResource(row.CanPick && !row.Ready ? "Muted" : "Ink");
            }
            if (_hwPickAll is { } all)
            {
                all.Box.IsChecked = list.All switch { PickAllState.All => true, PickAllState.Some => null, _ => false };
                all.Box.IsEnabled = list.Pickable > 0 && !buying;
                all.Box.ToolTip = list.Pickable == 0 ? "고를 수 있는 숙제가 아직 없어요" : list.All == PickAllState.All ? "다 풀기" : "고를 수 있는 숙제를 다 고르기";
                all.Detail.Text = $"{list.Picked}/{list.Pickable}";
            }
        }
        finally
        {
            _filling = keep;
        }
    }

    /// <summary>스위치 줄 칸: [체크 자리만큼 비움] 글 * | 스위치 — 글이 위 숙제 이름과 같은 자리에서 시작한다.</summary>
    private static Grid SwitchGrid()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(HwInset - 16) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        return grid;
    }

    // ───── 오늘 한 숙제 (체크) ─────

    /// <summary>체크 · 풀기 → 바로 저장 · 다시 그림. 설정 길(ChangeHomework)은 안 탄다 — 지난 결과 · 단계는 그대로.</summary>
    private void SetTick(string id, bool done)
    {
        if (_files.Homework is not { } table) return;
        CheckHomeworkDay(render: false);
        _today = HomeworkTodo.Set(table, _settings.Homework, _today, id, done, Clock());
        // 확인 중이던 살 목록에 든 숙제면 확인은 닫는다 (체크로 살 목록이 바뀌므로)
        if (_hwConfirm?.Any(r => r.Item == id) == true) _hwConfirm = null;
        SaveToday();
        RenderHomework();
    }

    private void SaveToday()
    {
        if (_todayPath.Length == 0) return;
        try
        {
            HomeworkTodo.Save(_todayPath, _today);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            // 하루치 체크라 못 적어도 창은 그대로 쓴다 (다음에 켜면 다시 누르면 된다)
            CrashLog.Write(e);
        }
    }

    /// <summary>게임 날짜가 바뀌었으면(매일 08시) 체크를 비우고 다시 그린다. 창을 켜 둔 채 넘어갈 때 · 체크 · 대신 사기 전에.</summary>
    internal void CheckHomeworkDay(bool render = true)
    {
        if (_files.Homework is not { } table) return;
        var fresh = HomeworkTodo.For(_today, Clock(), table.ResetHour);
        if (ReferenceEquals(fresh, _today)) return;
        _today = fresh;
        SaveToday();
        if (render) RenderHomework();
    }

    private void ChangeHomework(HomeworkSettings next)
    {
        // 숙제를 고치면 확인 중이던 것은 닫는다 (확인한 목록과 달라질 수 있으니) · 지난번 결과는 제목에서 내린다
        _hwConfirm = null;
        _hwLastFresh = false;
        Save(_settings with { Homework = next });
        RenderHomework();
    }

    // ───── 대신 하기 카드 ─────

    /// <summary>큰 단추: 「시작하기」 → 확인 · 「사기 시작」 → 켬 · 「멈추기」 → 멈춰 달라고.</summary>
    private void PressAuto()
    {
        if (_files.Homework is not { } table || _hwCard is not { PrimaryEnabled: true } card) return;
        CheckHomeworkDay();
        if (card.PrimaryStop)
        {
            _host.Stop();
            return;
        }
        if (card.State == "confirm" && _hwConfirm is { Count: > 0 } items)
        {
            StartHomework(items);
            return;
        }
        var requests = HomeworkPlan.AutoRequests(table, _settings.Homework, _today);
        if (requests.Count == 0) return;
        _hwConfirm = requests;
        RenderAuto(_host.Snapshot());
    }

    private void CancelAuto()
    {
        _hwConfirm = null;
        RenderAuto(_host.Snapshot());
    }

    private void StartHomework(IReadOnlyList<BuyRequest> items)
    {
        if (KeyBlocks()) return;      // 키 화면으로 잠겨 있으면 (또는 키가 끊겨 지금 잠그면) 아무것도 켜지 않는다
        _hwConfirm = null;
        _hwLastFresh = false;
        _notice = null;
        _hwRunItems = items;
        _hwRunDay = _files.Homework is { } runTable ? Ledger.GameDay(Clock(), runTable.ResetHour) : default;
        var (files, settings) = (_files, _settings);
        bool press = !LookOnly;
        _host.StartHomework(hooks => Macros.Homework(files, settings, hooks, items, press));
        RenderMacro();
    }

    /// <summary>
    /// 손잡이가 방금 숙제 사기를 끝냈을 때 (RenderMacro 가 부른다): 결과를 들고 있고(던전을 켜면 손잡이 쪽은 지워지므로),
    /// 고른 횟수까지 산 숙제(다 삼 · 이미 함)는 체크한다.
    /// </summary>
    private void KeepHomeworkResult(MacroSnapshot s)
    {
        var now = Clock();
        CheckHomeworkDay(render: false);
        _hwLast = new AutoLast(s.Homework, s.Problem, s.Lines.Count > 0 ? s.Lines[^1] : "", now);
        _hwLastFresh = true;
        // 08시 전에 산 것은 그 전날 숙제 — 08시를 넘겨 끝났으면 새 날에는 체크하지 않는다 (게임 횟수도 새로 시작)
        if (_files.Homework is { } table && s.Homework?.Outcome is { } outcome && _hwRunItems is { } items
            && Ledger.GameDay(now, table.ResetHour) == _hwRunDay)
        {
            _today = HomeworkTodo.FromOutcome(HomeworkTodo.For(_today, now, table.ResetHour), outcome, items, now);
            SaveToday();
        }
        _hwRunItems = null;
        RenderHomework();
    }

    /// <summary>카드를 지금 모습으로 (설정 · 손잡이가 바뀔 때마다). 숙제를 사는 동안엔 숙제 줄을 잠근다.</summary>
    private void RenderAuto(MacroSnapshot s)
    {
        if (_files.Homework is not { } table)
        {
            HwAuto.Visibility = Visibility.Collapsed;
            return;
        }
        var card = HomeworkAutoViews.Build(table, _settings.Homework, s, _host.CanRunHomework, _hwConfirm, _hwLast, _hwLastFresh, _today);
        _hwCard = card;
        HwAutoDot.Fill = (Brush)FindResource(card.Tone switch
        {
            ViewTone.Run => "Green",
            ViewTone.Break => "AccentText",
            ViewTone.Warn => "Orange",
            _ => "Gray",
        });
        HwAutoPill.Text = card.Pill;
        HwAutoTitle.Text = card.Title;
        HwAutoTitle.ToolTip = card.Title;
        HwAutoSub.Text = card.Sub;
        HwAutoSub.ToolTip = card.Sub.Length > 0 ? card.Sub : null;
        HwAutoGo.Content = card.Primary;
        HwAutoGo.Style = (Style)FindResource(card.PrimaryStop ? "BtnStop" : "BtnPri");
        HwAutoGo.IsEnabled = card.PrimaryEnabled;
        HwAutoCancel.Visibility = card.ShowCancel ? Visibility.Visible : Visibility.Collapsed;

        // 숙제마다 한 것 (바뀌었을 때만 다시 만든다 — 도는 동안 1초마다 불린다)
        string key = card.ResultHead + "|" + string.Join("|", card.Results.Select(r => r.Name + r.Text + r.Warn));
        if (key != _hwLinesShown)
        {
            _hwLinesShown = key;
            HwAutoLines.Children.Clear();
            foreach (var line in card.Results)
            {
                var box = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
                box.Children.Add(new TextBlock { Text = line.Name, Foreground = (Brush)FindResource("Ink"), FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = line.Name });
                box.Children.Add(new TextBlock
                {
                    Text = Korean.KeepWords(line.Text),
                    Foreground = (Brush)FindResource(line.Warn ? "Orange" : "Muted"),
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 17,
                    Margin = new Thickness(0, 1, 0, 0),
                });
                HwAutoLines.Children.Add(box);
            }
            HwAutoHead.Text = card.ResultHead;
            HwAutoResults.Visibility = card.Results.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // 사는 동안엔 숙제를 못 고친다 (돌고 있는 목록은 누른 때 그대로라서 — 고쳐도 소용없다는 게 보이게)
        bool buying = s.Running && s.Kind == MacroKind.Homework;
        RenderPicks(table, buying);
        TierGrid.IsEnabled = !buying;
        HwPanel.IsEnabled = !buying;
        TierGrid.Opacity = buying ? 0.5 : 1.0;
        HwScroll.Opacity = buying ? 0.5 : 1.0;
    }

    /// <summary>체크 · 횟수 · 값 · 진행 · 합계를 다시 적는다.</summary>
    private void RenderHomework()
    {
        if (_files.Homework is not { } table) return;
        var view = HomeworkViews.Build(table, _settings.Homework, _today);
        var settings = HomeworkPlan.Normalize(table, _settings.Homework);
        bool keep = _filling;
        _filling = true;     // 칸만 옮기고 다시 저장하지 않게
        try
        {
            foreach (var radio in TierGrid.Children.OfType<RadioButton>()) radio.IsChecked = (string)radio.Tag == view.TierId;
            if (_guildToggle is not null) _guildToggle.IsChecked = settings.Guild;
            foreach (var group in view.Groups)
            {
                if (_hwSides.TryGetValue(group.Name, out var side))
                {
                    side.Text = group.Side;
                    side.ToolTip = group.Side;
                }
                foreach (var r in group.Rows)
                {
                    if (!_hwRows.TryGetValue(r.Id, out var ui)) continue;
                    ui.Count.Text = r.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    ui.Cost.Text = r.Cost;
                    ui.Row.Opacity = r.On ? 1.0 : 0.42;
                    ui.Minus.IsEnabled = r.CanMinus;
                    ui.Plus.IsEnabled = r.CanPlus;
                    // 더 못 누르는 쪽은 기호만 흐리게 (길드가 없어 줄째로 흐린 때는 그대로)
                    ((Path)ui.Minus.Content).Opacity = r.CanMinus || !r.On ? 1.0 : 0.3;
                    ((Path)ui.Plus.Content).Opacity = r.CanPlus || !r.On ? 1.0 : 0.3;
                    ui.Plus.ToolTip = r.PlusTip;
                    foreach (var (id, radio) in ui.Options)
                    {
                        radio.IsChecked = id == r.OptionId;
                        radio.IsEnabled = r.On;
                    }
                    RenderTick(ui.Tick, ui.Label, r.Id, r.Todo, r.Done, r.DoneText, r.On && r.Count == 0 ? "횟수를 1 이상으로 하면 체크할 수 있어요" : "");
                }
            }
            foreach (var row in _hwFree)
                if (view.Free.FirstOrDefault(f => f.Id == row.Id) is { } f)
                {
                    row.Row.Opacity = f.On ? 1.0 : 0.42;
                    RenderTick(row.Tick, row.Label, f.Id, f.Todo, f.Done, f.DoneText, "");
                }
        }
        finally
        {
            _filling = keep;
        }

        TierSub.Text = view.TierSub;
        TierSub.ToolTip = view.TierSub;
        var p = view.Progress ?? new TodoProgress(0, 0, 0);
        HwDoneNum.Text = p.Done.ToString(System.Globalization.CultureInfo.InvariantCulture);
        HwDoneOf.Text = "/ " + p.Total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        HwDoneWord.Text = p.AllDone ? "다 했어요" : "했어요";
        HwBar.ColumnDefinitions[0].Width = new GridLength(p.Done, GridUnitType.Star);
        HwBar.ColumnDefinitions[1].Width = new GridLength(Math.Max(0, p.Total - p.Done) + (p.Total == 0 ? 1 : 0), GridUnitType.Star);
        HwBarFill.Background = (Brush)FindResource(p.AllDone ? "Green" : "Accent");
        HwBarFill.Visibility = p.Done > 0 ? Visibility.Visible : Visibility.Collapsed;
        HwLeft.Text = Korean.KeepWords(KeepParts(view.Left));
        HwLeft.ToolTip = view.Month;
        if (_hwFreeSide is not null) _hwFreeSide.Text = view.Breakdown.LastOrDefault(b => b.Name == HomeworkViews.FreeGroup)?.Text is { } fs ? fs + " 했어요" : "";
        HwBreak.Children.Clear();
        foreach (var line in view.Breakdown)
        {
            if (HwBreak.Children.Count > 0) HwBreak.Children.Add(new Border { Height = 1, Background = (Brush)FindResource("Hair") });
            var row = new Grid { Height = 30, Margin = new Thickness(0, 0, 20, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = line.Name, Foreground = (Brush)FindResource("Ink"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = line.Name, Margin = new Thickness(0, 0, 10, 0) });
            var value = new TextBlock { Text = line.Text, Foreground = (Brush)FindResource("Muted"), FontSize = 13, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
            Grid.SetColumn(value, 1);
            row.Children.Add(value);
            HwBreak.Children.Add(row);
        }
        RenderAuto(_host.Snapshot());
        if (NavHomework.IsChecked == true) UpdateHeader();
    }

    /// <summary>체크 한 칸: 할 숙제가 아니면 못 누름 · 했으면 이름 흐림 + 설명 자리에 「했어요 · 16:20」 (대신 산 것은 파랑).</summary>
    private void RenderTick(CheckBox tick, HwLabel label, string id, bool todo, bool done, string doneText, string whyNot)
    {
        tick.IsChecked = done;
        tick.IsEnabled = todo;
        tick.ToolTip = !todo ? (whyNot.Length > 0 ? whyNot : "오늘 안 하는 숙제예요") : done ? "체크 풀기" : "오늘 했어요";
        label.Name.Foreground = (Brush)FindResource(done ? "Muted" : "Ink");
        string sub = doneText.Length > 0 ? doneText : label.SubText;
        label.Sub.Text = sub;
        label.Sub.ToolTip = sub.Length > 0 ? sub : null;
        label.Sub.Visibility = sub.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        label.Sub.Foreground = (Brush)FindResource(doneText.Length > 0 && _today.Tick(id)?.Auto == true ? "AccentText" : "Muted");
    }

    /// <summary>제목 줄 아래 한 줄 (일일 숙제 화면일 때): 「오늘 2/17 했어요 · 무과금 · 하루 825 루나」.</summary>
    private string HomeworkHeader() =>
        _files.Homework is { } table ? HomeworkViews.Build(table, _settings.Homework, _today).HeaderSub : "숙제 표를 읽지 못했어요";

    // ───── 창 없이 시험할 때 ─────

    /// <summary>일일 숙제 화면의 칸들을 한 줄로.</summary>
    internal string DescribeHomework()
    {
        string tier = TierGrid.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as string ?? "";
        string counts = string.Join("/", _hwRows.Values.Select(r => r.Count.Text));
        string sides = string.Join("|", _hwSides.Values.Select(s => s.Text));
        string opt = string.Join(",", _hwRows.Where(r => r.Value.Options.Count > 0).Select(r => r.Key + ":" + r.Value.Options.FirstOrDefault(o => o.Value.IsChecked == true).Key));
        // auto = 고를 수 있는 줄의 고름 (0.6 · 0.7 의 스위치와 같은 꼴) · picks = 줄마다 고름:누를수있나:오른쪽 글
        string auto = string.Join(",", _hwPicks.Where(p => _hwPickList?.Rows.FirstOrDefault(r => r.Id == p.Key)?.CanPick == true).Select(p => $"{p.Key}:{p.Value.Box.IsChecked}"));
        string picks = string.Join("|", _hwPicks.Select(p => $"{p.Key}:{(p.Value.Box.IsChecked == true ? "on" : "off")}:{(p.Value.Box.IsEnabled ? "can" : "no")}:{p.Value.Detail.Text}"));
        string all = _hwPickAll is { } pa ? $"{(pa.Box.IsChecked switch { true => "all", null => "some", _ => "none" })}:{(pa.Box.IsEnabled ? "can" : "no")}:{pa.Detail.Text}" : "";
        string total = _files.Homework is { } t ? HomeworkViews.Build(t, _settings.Homework).Total : "";
        var tickRows = _hwRows.Select(r => (Id: r.Key, r.Value.Tick, r.Value.Label)).Concat(_hwFree.Select(f => (f.Id, f.Tick, f.Label))).ToList();
        string ticks = string.Join(",", tickRows.Where(r => r.Tick.IsChecked == true).Select(r => r.Id));
        string noTick = string.Join(",", tickRows.Where(r => !r.Tick.IsEnabled).Select(r => r.Id));
        string marks = string.Join("|", tickRows.Where(r => r.Label.Sub.Text != r.Label.SubText).Select(r => $"{r.Id}={r.Label.Sub.Text}"));
        return $"tier={tier} counts={counts} total={total} sides=[{sides}] opt={opt} guild={_guildToggle?.IsChecked} " +
               $"dim={_hwRows.Values.Count(r => r.Row.Opacity < 1)} freeDim={_hwFree.Count(f => f.Row.Opacity < 1)} head=[{Korean.Plain(SubTitle.Text)}] sub=[{TierSub.Text}] " +
               $"todo={HwDoneNum.Text}{HwDoneOf.Text.Replace(" ", "", StringComparison.Ordinal)} ticks=[{ticks}] noTick=[{noTick}] marks=[{marks}] left=[{Korean.Plain(HwLeft.Text).Replace('\u00A0', ' ')}] free=[{_hwFreeSide?.Text}] " +
               $"auto={auto} picks=[{picks}] all={all} locked={!HwPanel.IsEnabled} card={_hwCard?.State} pill={HwAutoPill.Text} cardTitle=[{Korean.Plain(HwAutoTitle.Text)}] cardSub=[{Korean.Plain(HwAutoSub.Text)}] " +
               $"go={HwAutoGo.Content}:{HwAutoGo.IsEnabled} cancel={HwAutoCancel.Visibility == Visibility.Visible} results={HwAutoLines.Children.Count}";
    }

    /// <summary>숙제 화면 단추: tier:mid · plus:arena_ticket · minus:… · opt:guild_tool:top · guild · pick:arena_ticket (= auto:…) · pickall · tick:bed_cart · go · cancel.</summary>
    private void PressHomework(string what)
    {
        var click = new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent);
        var parts = what.Split(':');
        switch (parts[0])
        {
            case "tier":
                TierGrid.Children.OfType<RadioButton>().First(r => (string)r.Tag == parts[1]).IsChecked = true;
                break;
            case "plus" or "minus":
                var row = _hwRows[parts[1]];
                var button = parts[0] == "plus" ? row.Plus : row.Minus;
                if (button.IsEnabled) button.RaiseEvent(click);
                break;
            case "opt":
                var option = _hwRows[parts[1]].Options[parts[2]];
                if (option.IsEnabled) option.IsChecked = true;
                break;
            case "guild":
                if (_guildToggle is null) return;
                _guildToggle.IsChecked = _guildToggle.IsChecked != true;
                _guildToggle.RaiseEvent(click);
                break;
            case "pick" or "auto":
                // 줄이 없거나 못 누르는 줄(확인 전 · 사는 중)이면 사람도 못 누른다
                if (!_hwPicks.TryGetValue(parts[1], out var pick) || !pick.Box.IsEnabled) return;
                pick.Box.IsChecked = pick.Box.IsChecked != true;
                pick.Box.RaiseEvent(click);
                break;
            case "pickall":
                if (_hwPickAll is not { } pickAll || !pickAll.Box.IsEnabled) return;
                pickAll.Box.IsChecked = pickAll.Box.IsChecked != true;
                pickAll.Box.RaiseEvent(click);
                break;
            case "tick":
                // 못 누르는 체크(할 숙제가 아님 · 사는 중 잠김)는 사람도 못 누른다
                var tick = _hwRows.TryGetValue(parts[1], out var paidRow) ? paidRow.Tick : _hwFree.FirstOrDefault(f => f.Id == parts[1])?.Tick;
                if (tick is null || !tick.IsEnabled || !HwPanel.IsEnabled) return;
                tick.IsChecked = tick.IsChecked != true;
                tick.RaiseEvent(click);
                break;
            case "go":
                if (HwAutoGo.IsEnabled) HwAutoGo.RaiseEvent(click);
                break;
            case "cancel":
                if (HwAutoCancel.Visibility == Visibility.Visible) HwAutoCancel.RaiseEvent(click);
                break;
            default: throw new ArgumentException("모르는 단추: " + what);
        }
    }

    /// <summary>창 없이 그림으로 뽑을 때: 일일 숙제 화면으로 바꾸고 단계를 고른다 (설정 파일은 그림용 임시 파일).</summary>
    internal void ShowHomeworkPage(string? tier)
    {
        NavHomework.IsChecked = true;
        if (tier is { Length: > 0 }) PressHomework("tier:" + tier);
    }
}
