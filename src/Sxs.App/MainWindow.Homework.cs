using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using Sxs.Core;
using Sxs.Core.Homework;

namespace Sxs.App;

/// <summary>
/// 일일 숙제 화면: 과금 단계 · 숙제마다 횟수 → 오늘 드는 루나 (PowerShell 판 gui.ps1 의 Initialize-Homework · New-HwRow · Update-Homework 자리).
/// 지금은 정해 보는 화면까지다 — 게임은 누르지 않는다. 계산 · 글은 <see cref="HomeworkViews"/> 가 만들고 여기는 칸에 적기만 한다.
/// </summary>
public partial class MainWindow
{
    /// <summary>숙제 한 줄의 바뀌는 칸들.</summary>
    private sealed record HwRow(Border Row, TextBlock Count, TextBlock Cost, Button Minus, Button Plus, Dictionary<string, RadioButton> Options);

    private readonly Dictionary<string, HwRow> _hwRows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextBlock> _hwSides = new(StringComparer.Ordinal);
    private readonly List<(Border Row, bool Guild)> _hwFree = [];
    private CheckBox? _guildToggle;

    private void InitHomework()
    {
        if (_files.Homework is not { } table)
        {
            HwPanel.Children.Add(EmptyLine("숙제 표를 읽지 못했어요" + (_files.HomeworkProblem.Length > 0 ? " · " + _files.HomeworkProblem : "") + " · 프로그램을 다시 깔아 주세요"));
            HwTotal.Text = "0";
            HwNote.Text = "";
            return;
        }
        HwNote.Text = $"12-10 조사 기준 값이에요 · 매일 {table.ResetHour:00}시에 처음 값으로\n숙제를 대신 사 주는 기능은 만드는 중이에요 (지금은 던전만)";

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
                if (row.Id == group.GuildSwitchBefore) AddRow(panel, GuildRow(table));
                AddRow(panel, HomeworkRow(table, table.Item(row.Id)!));
            }
        }

        foreach (var free in table.Free)
        {
            var label = RowLabel(free.Name, free.Sub, unsure: "");
            label.Margin = new Thickness(0);
            var row = new Border { Padding = new Thickness(16, 7, 16, 7), MinHeight = 44, Child = label };
            AddRow(HwFree, row);
            _hwFree.Add((row, free.Guild));
        }
        RenderHomework();
    }

    /// <summary>줄 왼쪽: 이름(+ 「확인 전」) / 설명. 길면 … (마우스를 올리면 전체).</summary>
    private StackPanel RowLabel(string title, string sub, string unsure)
    {
        var box = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        // DockPanel: 이름이 길면 이름이 줄고(…), 짧으면 딱지가 이름 바로 뒤에 붙는다
        var head = new DockPanel { LastChildFill = false };
        var name = new TextBlock { Text = title, Style = (Style)FindResource("RowTitle"), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = title };
        DockPanel.SetDock(name, Dock.Left);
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
                Child = new TextBlock { Text = "확인 전", Foreground = (Brush)FindResource("Orange"), FontSize = 10.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                ToolTip = unsure + " · 게임 화면으로 확인하면 지울 표시예요",
            };
            DockPanel.SetDock(tag, Dock.Left);
            head.Children.Add(tag);
        }
        box.Children.Add(head);
        if (sub.Length > 0) box.Children.Add(new TextBlock { Text = sub, Style = (Style)FindResource("RowSub"), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = sub });
        return box;
    }

    /// <summary>숙제 한 줄: 이름 / 설명 · [등급] · 드는 루나 · [−] 횟수 [+].</summary>
    private Border HomeworkRow(HomeworkTable table, HomeworkItem item)
    {
        var grid = new Grid();
        foreach (var width in new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        grid.Children.Add(RowLabel(item.Name, item.Sub, item.Unsure));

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
            Grid.SetColumn(box, 1);
            grid.Children.Add(box);
        }

        var cost = new TextBlock { Style = (Style)FindResource("RowValue"), FontSize = 12.5, MinWidth = 62, TextAlignment = TextAlignment.Right, Margin = new Thickness(12, 0, 12, 0) };
        Grid.SetColumn(cost, 2);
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
        Grid.SetColumn(stepper, 3);
        grid.Children.Add(stepper);

        var row = new Border { Style = (Style)FindResource("Row"), MinHeight = 50, Child = grid };
        _hwRows[item.Id] = new HwRow(row, count, cost, minus, plus, options);
        return row;
    }

    /// <summary>「길드에 들어가 있어요」 스위치 줄 (길드 묶음의 첫 줄).</summary>
    private Border GuildRow(HomeworkTable table)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(RowLabel("길드에 들어가 있어요", "끄면 길드 기부 · 도구 대여를 빼요", unsure: ""));
        var toggle = new CheckBox { Style = (Style)FindResource("Switch"), VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(toggle, "길드에 들어가 있어요");
        toggle.Click += (_, _) =>
        {
            if (_filling) return;
            ChangeHomework(HomeworkPlan.SetGuild(table, _settings.Homework, toggle.IsChecked == true));
        };
        Grid.SetColumn(toggle, 1);
        grid.Children.Add(toggle);
        _guildToggle = toggle;
        return new Border { Style = (Style)FindResource("Row"), MinHeight = 50, Child = grid };
    }

    private void ChangeHomework(HomeworkSettings next)
    {
        Save(_settings with { Homework = next });
        RenderHomework();
    }

    /// <summary>횟수 · 값 · 합계를 다시 적는다.</summary>
    private void RenderHomework()
    {
        if (_files.Homework is not { } table) return;
        var view = HomeworkViews.Build(table, _settings.Homework);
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
                }
            }
        }
        finally
        {
            _filling = keep;
        }

        TierSub.Text = view.TierSub;
        TierSub.ToolTip = view.TierSub;
        HwTotal.Text = view.Total;
        HwMonth.Text = view.Month;
        HwBreak.Children.Clear();
        foreach (var line in view.Breakdown)
        {
            if (HwBreak.Children.Count > 0) HwBreak.Children.Add(new Border { Height = 1, Background = (Brush)FindResource("Hair") });
            var row = new Grid { Height = 30, Margin = new Thickness(0, 0, 20, 0) };
            row.Children.Add(new TextBlock { Text = line.Name, Foreground = (Brush)FindResource("Ink"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 90, 0) });
            var value = new TextBlock { Text = line.Text, Foreground = (Brush)FindResource("Muted"), FontSize = 13, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
            row.Children.Add(value);
            HwBreak.Children.Add(row);
        }
        for (int i = 0; i < _hwFree.Count && i < view.Free.Count; i++) _hwFree[i].Row.Opacity = view.Free[i].On ? 1.0 : 0.42;
        if (NavHomework.IsChecked == true) UpdateHeader();
    }

    /// <summary>제목 줄 아래 한 줄 (일일 숙제 화면일 때).</summary>
    private string HomeworkHeader() =>
        _files.Homework is { } table ? HomeworkViews.Build(table, _settings.Homework).HeaderSub : "숙제 표를 읽지 못했어요";

    // ───── 창 없이 시험할 때 ─────

    /// <summary>일일 숙제 화면의 칸들을 한 줄로.</summary>
    internal string DescribeHomework()
    {
        string tier = TierGrid.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as string ?? "";
        string counts = string.Join("/", _hwRows.Values.Select(r => r.Count.Text));
        string sides = string.Join("|", _hwSides.Values.Select(s => s.Text));
        string opt = string.Join(",", _hwRows.Where(r => r.Value.Options.Count > 0).Select(r => r.Key + ":" + r.Value.Options.FirstOrDefault(o => o.Value.IsChecked == true).Key));
        return $"tier={tier} counts={counts} total={HwTotal.Text} sides=[{sides}] opt={opt} guild={_guildToggle?.IsChecked} " +
               $"dim={_hwRows.Values.Count(r => r.Row.Opacity < 1)} freeDim={_hwFree.Count(f => f.Row.Opacity < 1)} head=[{Korean.Plain(SubTitle.Text)}] sub=[{TierSub.Text}]";
    }

    /// <summary>숙제 화면 단추: tier:mid · plus:arena_ticket · minus:… · opt:guild_tool:top · guild.</summary>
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
