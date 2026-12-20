using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Sxs.Core;
using Sxs.Core.Calc;

namespace Sxs.App;

/// <summary>계산기 화면: 경험치 · 서버 일정 · 최초의 별. 셈과 글은 <see cref="CalcViews"/> 가, 여기서는 칸을 놓고 그리기만 한다.</summary>
public partial class MainWindow
{
    /// <summary>적는 칸 하나.</summary>
    private sealed record CalcField(FrameworkElement Row, TextBox Box, TextBlock Side, TextBlock Hint);

    private readonly Dictionary<string, CalcField> _calcFields = new(StringComparer.Ordinal);
    private DispatcherTimer? _calcMinute;           // 켜 두는 동안 1분마다 다시 셈한다
    private Border? _calcStarBefore;                // 「지난 시즌까지 모은 별」 줄 (시즌 1 에는 없다)
    private DateOnly _calcMonth, _calcDay, _calcToday;      // 달력에서 보는 달 · 고른 날 · 그때의 오늘
    private IReadOnlyList<ExpRow>? _calcRowsShown;
    private double _calcFilled;

    private void InitCalc()
    {
        CalcExpFoot.Text = CalcViews.ExpFoot;
        CalcServerFoot.Text = CalcViews.ServerFoot;
        CalcStarFoot.Text = CalcViews.StarFoot;
        CalcSiteBtn.Click += (_, _) => Browse(CalcViews.Page(CalcTab()));
        if (_files.Calc is not { } table)
        {
            CalcProblem.Text = "계산기 자료를 읽지 못했어요 · " + _files.CalcProblem;
            CalcProblem.Visibility = Seen(true);
            CalcExp.Visibility = Seen(false);
            return;
        }
        CalcMonthPrev.Click += (_, _) => TurnMonth(-1);
        CalcMonthNext.Click += (_, _) => TurnMonth(1);
        CalcMonthNow.Click += (_, _) => PickDay(Today());
        foreach (char day in CalcText.Weekdays)
            CalcWeek.Children.Add(new TextBlock { Text = day.ToString(), Foreground = Br("Muted"), FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 4) });
        ((Border)CalcStarBar.Parent!).SizeChanged += (_, _) => FitStarBar();
        FillCalcForms(table);
        CalcTabExp.Checked += (_, _) => Calc(c => c with { Tab = "exp" });
        CalcTabServer.Checked += (_, _) => Calc(c => c with { Tab = "server" });
        CalcTabStar.Checked += (_, _) => Calc(c => c with { Tab = "star" });
    }

    /// <summary>적는 칸을 지금 계정에 적어 둔 것으로 다시 만든다 (처음 · 계정을 바꾼 뒤). 칸을 새로 만들므로 적어 둔 것과 어긋날 일이 없다.</summary>
    private void FillCalcForms(CalcTable table)
    {
        var s = _settings.Calc;
        _calcFields.Clear();
        _calcRowsShown = null;
        foreach (var form in new[] { CalcExpForm, CalcServerForm, CalcStarForm }) form.Children.Clear();

        // 경험치
        CalcExpForm.Children.Add(CalcSeasons("시즌", table.ExpSeasons, s.ExpSeason, "calcexp", id => Calc(c => c with { ExpSeason = id })));
        CalcExpForm.Children.Add(CalcRow("level", "지금 레벨", "예: 95", s.Level, (c, t) => c with { Level = t }));
        CalcExpForm.Children.Add(CalcRow("exp", "지금 경험치", "0", s.Exp, (c, t) => c with { Exp = t }));
        CalcExpForm.Children.Add(CalcRow("rate", "시간당 경험치", "예: 12,000", s.PerHour, (c, t) => c with { PerHour = t }));
        CalcExpForm.Children.Add(CalcRow("goal", "목표 레벨", "", s.Goal, (c, t) => c with { Goal = t }));
        var boost = new CheckBox { Style = Look("Switch"), IsChecked = s.Boost, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(boost, "매일 무료 2시간 가속");
        boost.Click += (_, _) => Calc(c => c with { Boost = boost.IsChecked == true });
        CalcExpForm.Children.Add(CalcLine("무료 2시간 가속", "매일 아침 8시에 받는 것으로 셈해요", boost));

        // 서버 일정
        CalcServerForm.Children.Add(CalcOpenDay(s.Open));
        _calcDay = _calcMonth = _calcToday = Today();

        // 최초의 별
        CalcStarForm.Children.Add(CalcSeasons("시즌", [.. table.Seasons.Select(x => x.Id)], s.StarSeason, "calcstar", id => Calc(c => c with { StarSeason = id })));
        foreach (var part in StarPlan.Parts) CalcStarForm.Children.Add(CalcWide(part, CalcViews.Typed(s, part)));
        _calcStarBefore = CalcRow("before", "지난 시즌까지 모은 별", "0", s.Before, (c, t) => c with { Before = t });
        CalcStarForm.Children.Add(_calcStarBefore);

        (s.Tab switch { "server" => CalcTabServer, "star" => CalcTabStar, _ => CalcTabExp }).IsChecked = true;
    }

    private static DateOnly Today() => DateOnly.FromDateTime(Clock());

    private string CalcTab() => CalcTabServer.IsChecked == true ? "server" : CalcTabStar.IsChecked == true ? "star" : "exp";

    /// <summary>적은 것을 적어 두고 다시 셈한다.</summary>
    private void Calc(Func<CalcSettings, CalcSettings> change)
    {
        var next = change(_settings.Calc);
        if (next != _settings.Calc) Save(_settings with { Calc = next });
        RenderCalc();
    }

    private void RenderCalc()
    {
        if (_files.Calc is not { } table || NavCalc.IsChecked != true) { _calcMinute?.Stop(); return; }
        string tab = CalcTab();
        CalcExp.Visibility = Seen(tab == "exp");
        CalcServer.Visibility = Seen(tab == "server");
        CalcStar.Visibility = Seen(tab == "star");
        UpdateHeader();
        switch (tab)
        {
            case "server": RenderServer(table); break;
            case "star": RenderStar(table); break;
            default: RenderExp(table); break;
        }
        if (_calcMinute is null)
        {
            _calcMinute = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            _calcMinute.Tick += (_, _) => { if (IsVisible) RenderCalc(); };
        }
        if (!_calcMinute.IsEnabled) _calcMinute.Start();
    }

    // ---------- 경험치

    private void RenderExp(CalcTable table)
    {
        var s = _settings.Calc;
        var view = CalcViews.Exp(table, s, Clock());
        CalcHint("exp", view.Hint, view.Bad);
        _calcFields["goal"].Box.Tag = CalcText.Level(s.Level) is { } level ? CalcViews.DefaultGoal(level).ToString(CultureInfo.InvariantCulture) : "예: 110";
        CalcExpTitle.Text = view.Title;
        CalcExpSub.Text = view.Sub;
        CalcMarks.Visibility = Seen(view.Marks.Count > 0);
        CalcMarkRows.Children.Clear();
        foreach (var mark in view.Marks) AddRow(CalcMarkRows, CalcItem(mark.Name, mark.When, mark.Level, "", Br("Accent")));

        // 글자 하나 적을 때마다 부르므로, 바뀐 것이 없으면 줄을 다시 만들지 않는다
        if (_calcRowsShown is not null && _calcRowsShown.SequenceEqual(view.Rows)) return;
        _calcRowsShown = view.Rows;
        CalcExpRows.Children.Clear();
        CalcExpRows.Children.Add(CalcCells(["레벨", view.LeftHead, view.TimeHead, view.Rows.Any(r => r.When.Length > 0) ? "도착" : ""], head: true));
        foreach (var row in view.Rows)
        {
            var line = new StackPanel();
            line.Children.Add(CalcCells([row.Level.ToString(CultureInfo.InvariantCulture), row.Left, row.Time, row.When], head: false));
            if (row.Marks.Length > 0) line.Children.Add(CalcSmall(row.Marks + " 여는 날 예상", "AccentText", new Thickness(10, 0, 10, 6)));
            CalcExpRows.Children.Add(new Border { Child = line, CornerRadius = new CornerRadius(8), Background = Br(row.Goal ? "AccentSoft" : "Clear") });
        }
    }

    /// <summary>표의 한 줄: 레벨 | 경험치 | 시간 | 도착. 좁아도 마지막 칸이 안 잘리게 앞 칸부터 줄어든다.</summary>
    private static Grid CalcCells(string[] cells, bool head)
    {
        var grid = CalcColumns(new GridLength(42), new GridLength(1, GridUnitType.Star), new GridLength(1.05, GridUnitType.Star), cells[3].Length > 0 ? new GridLength(108) : new GridLength(0));
        grid.Height = head ? 28 : 30;
        grid.Margin = new Thickness(10, 0, 10, 0);
        for (int i = 0; i < cells.Length; i++)
        {
            var cell = new TextBlock
            {
                Text = cells[i], FontSize = head ? 11.5 : 12.5, Foreground = Br(head || i == 1 ? "Muted" : "Ink"), FontWeight = !head && i == 0 ? FontWeights.SemiBold : FontWeights.Normal,
                TextAlignment = i == 0 ? TextAlignment.Left : TextAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
        return grid;
    }

    // ---------- 서버 일정

    private void RenderServer(CalcTable table)
    {
        var (s, now, today) = (_settings.Calc, Clock(), Today());
        if (today != _calcToday)
        {
            // 켜 둔 채 날이 바뀌면, 오늘을 보고 있던 달력은 새 오늘로
            if (_calcDay == _calcToday) _calcDay = _calcMonth = today;
            _calcToday = today;
        }
        var view = CalcViews.Server(table, s, now);
        CalcServerTitle.Text = view.Title;
        CalcServerSub.Text = view.Sub;
        CalcServerSub.Foreground = Br(view.Bad ? "Red" : "Muted");
        CalcNext.Visibility = CalcMonthBox.Visibility = Seen(view.Ready);
        CalcNextRows.Children.Clear();
        foreach (var line in view.Next) AddRow(CalcNextRows, CalcItem(line.Name, line.Note, line.Away, line.When, KindBrush(line.Kind), wrap: true));
        var days = view.Ready ? CalcViews.Days(table, s, today) : null;
        if (days is not null) RenderMonth(table, days, today);
        CalcTimeline.Children.Clear();
        foreach (var group in CalcViews.Timeline(table, days, today))
        {
            var head = new Grid { Margin = new Thickness(0, CalcTimeline.Children.Count == 0 ? 0 : 16, 0, 0) };
            head.Children.Add(CalcClass(group.Title, "GroupHead"));
            head.Children.Add(CalcClass(group.Sub, "GroupSide"));
            CalcTimeline.Children.Add(head);
            var rows = new StackPanel();
            foreach (var line in group.Lines) AddRow(rows, CalcItem(line.Name, line.Note, line.When, line.Away, KindBrush(line.Kind), faded: line.Away == "지남", wrap: true));
            CalcTimeline.Children.Add(CalcGroup(rows));
        }
    }

    private void RenderMonth(CalcTable table, ServerDays days, DateOnly today)
    {
        CalcMonthTitle.Text = CalcViews.MonthTitle(_calcMonth);
        CalcDays.Children.Clear();
        foreach (var cell in CalcViews.Month(days, _calcMonth, today))
        {
            var top = new Grid();
            top.Children.Add(new TextBlock { Text = cell.Date.Day.ToString(CultureInfo.InvariantCulture), FontSize = 12.5, FontWeight = cell.Today ? FontWeights.Bold : FontWeights.Medium, Foreground = Br(cell.Today ? "AccentText" : "Ink") });
            if (cell.ServerDay > 0) top.Children.Add(new TextBlock { Text = cell.ServerDay.ToString(CultureInfo.InvariantCulture), FontSize = 10, Foreground = Br("Muted"), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 2, 0, 0) });
            var body = new StackPanel { Opacity = cell.InMonth ? 1 : 0.4 };
            body.Children.Add(top);
            foreach (var (text, kind) in cell.Marks.Take(2))
                body.Children.Add(new TextBlock { Text = text, FontSize = 10, Foreground = KindBrush(kind), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) });
            var button = new Button { Style = Look("DayBtn"), Content = body, Tag = cell.Date };
            if (cell.Date == _calcDay) button.BorderBrush = Br("AccentRing");
            if (cell.Today) button.Background = Br("AccentSoft");
            button.ToolTip = cell.Tip.Length > 0 ? cell.Tip : null;
            AutomationProperties.SetName(button, $"{cell.Date.Month}월 {cell.Date.Day}일 {cell.Tip.Replace('\n', ' ')}");
            button.Click += (_, _) => PickDay(cell.Date);
            CalcDays.Children.Add(button);
        }
        var detail = CalcViews.Detail(table, days, _calcDay);
        CalcDayTitle.Text = detail.Title;
        CalcDaySub.Text = detail.Sub;
        CalcDayRows.Children.Clear();
        foreach (var line in detail.Lines) AddRow(CalcDayRows, CalcItem(line.Name, line.Note, "", "", line.Warn ? Br("Orange") : KindBrush(line.Kind), wrap: true));
        if (detail.Lines.Count == 0) CalcDayRows.Children.Add(CalcSmall("새로 열리는 것이 없어요", "Muted", new Thickness(0, 9, 0, 9)));
    }

    private void PickDay(DateOnly day)
    {
        _calcDay = _calcMonth = day;
        RenderCalc();
    }

    private void TurnMonth(int by)
    {
        _calcMonth = new DateOnly(_calcMonth.Year, _calcMonth.Month, 1).AddMonths(by);
        RenderCalc();
    }

    private void MoveOpen(int by)
    {
        var today = Today();
        var next = (CalcText.Date(_settings.Calc.Open, today) ?? today).AddDays(by);
        if (next > today) return;
        _calcFields["open"].Box.Text = next.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static Brush KindBrush(OpenKind? kind) => Br(kind switch
    {
        OpenKind.Season or OpenKind.Land => "AccentText", OpenKind.Dungeon => "Orange", OpenKind.Score or OpenKind.Map => "Green", null => "Muted", _ => "CalcPink",
    });

    // ---------- 최초의 별

    private void RenderStar(CalcTable table)
    {
        var view = CalcViews.Star(table, _settings.Calc);
        _calcStarBefore!.Visibility = Seen(_settings.Calc.StarSeason > 1);
        foreach (var (part, side) in view.Parts)
        {
            _calcFields[part.ToString()].Side.Text = side.Score;
            _calcFields[part.ToString()].Box.Tag = side.Sample;
            CalcHint(part.ToString(), side.Hint, side.Bad);
        }
        CalcStarTitle.Text = view.Title;
        CalcStarSub.Text = view.Sub;
        _calcFilled = view.Filled;
        FitStarBar();
        CalcStarNext.Text = view.NextTitle;
        CalcStarNextSub.Text = view.NextSub;
        CalcStarNextSub.Visibility = Seen(view.NextSub.Length > 0);
        CalcStarWays.Visibility = Seen(view.Ways.Count > 0);
        CalcStarWays.Children.Clear();
        foreach (var (name, levels) in view.Ways)
        {
            var way = new StackPanel { Orientation = Orientation.Horizontal };
            way.Children.Add(new TextBlock { Text = name, FontSize = 12, Foreground = Br("Muted"), VerticalAlignment = VerticalAlignment.Center });
            way.Children.Add(new TextBlock { Text = levels, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Br("Ink"), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            CalcStarWays.Children.Add(new Border { Child = way, Background = Br("Raised"), CornerRadius = new CornerRadius(9), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 6) });
        }
        CalcStarHead.Text = $"시즌 {_settings.Calc.StarSeason} 별 보상";
        CalcStarRows.Children.Clear();
        foreach (var row in view.Rows)
        {
            var grid = CalcColumns(new GridLength(64), new GridLength(1, GridUnitType.Star), GridLength.Auto);
            grid.Height = 32;
            grid.Margin = new Thickness(10, 0, 10, 0);
            grid.Children.Add(new TextBlock { Text = row.Stars, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Br("Ink"), VerticalAlignment = VerticalAlignment.Center });
            var effect = new TextBlock { Text = row.Effect, FontSize = 12.5, Foreground = Br("Ink"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            effect.ToolTip = row.Effect;
            Grid.SetColumn(effect, 1);
            grid.Children.Add(effect);
            var state = new TextBlock { Text = row.State, FontSize = 12, FontWeight = FontWeights.Medium, Foreground = Br(row.Got ? "Green" : "AccentText"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            Grid.SetColumn(state, 2);
            grid.Children.Add(state);
            CalcStarRows.Children.Add(new Border { Child = grid, CornerRadius = new CornerRadius(8), Background = Br(row.Next ? "AccentSoft" : "Clear") });
        }
    }

    private void FitStarBar() => CalcStarBar.Width = _calcFilled * ((Border)CalcStarBar.Parent!).ActualWidth;

    // ---------- 칸

    /// <summary>이름 | 적는 칸 한 줄 (아래에 알림 한 줄).</summary>
    private Border CalcRow(string key, string name, string sample, string text, Func<CalcSettings, string, CalcSettings> write)
    {
        var box = CalcBox(key, name, sample, text, write);
        box.Width = 118;
        box.TextAlignment = TextAlignment.Right;
        var hint = CalcSmall("", "Muted", new Thickness(0, 1, 0, 5));
        hint.TextWrapping = TextWrapping.Wrap;
        hint.HorizontalAlignment = HorizontalAlignment.Right;
        hint.Visibility = Seen(false);
        var row = CalcLine(name, "", box);
        var all = new StackPanel();
        all.Children.Add(row);
        all.Children.Add(hint);
        var border = new Border { Child = all };
        _calcFields[key] = new CalcField(border, box, new TextBlock(), hint);
        return border;
    }

    /// <summary>서버가 열린 날: 이름 아래에 날짜 칸 · 하루씩 옮기는 단추.</summary>
    private Border CalcOpenDay(string text)
    {
        const string name = "서버가 열린 날";
        var box = CalcBox("open", name, CalcViews.PlaceholderDate, text, (c, t) => c with { Open = t });
        var line = CalcColumns(new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto);
        line.Margin = new Thickness(0, 7, 0, 0);
        Button less = CalcStep("M1,1 L11,1", "하루 전으로", -1), more = CalcStep("M6,1 L6,11 M1,6 L11,6", "하루 뒤로", 1);
        less.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(less, 1);
        Grid.SetColumn(more, 2);
        line.Children.Add(box);
        line.Children.Add(less);
        line.Children.Add(more);
        var all = new StackPanel { Margin = new Thickness(0, 5, 0, 5) };
        all.Children.Add(CalcClass(name, "RowTitle"));
        all.Children.Add(line);
        var border = new Border { Child = all };
        _calcFields["open"] = new CalcField(border, box, new TextBlock(), new TextBlock());
        return border;
    }

    /// <summary>최초의 별 한 가지: 이름 · 점수 아래에 넓은 칸 (칸마다의 레벨을 다 적을 수 있게).</summary>
    private Border CalcWide(StarPart part, string text)
    {
        string name = CalcViews.PartName(part), sub = CalcViews.PartSub(part);
        var head = CalcColumns(GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto);
        head.Children.Add(CalcClass(name, "RowTitle"));
        var small = CalcSmall(sub, "Muted", new Thickness(7, 2, 0, 0));
        Grid.SetColumn(small, 1);
        head.Children.Add(small);
        var score = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Br("Ink"), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(score, 2);
        head.Children.Add(score);
        var box = CalcBox(part.ToString(), name, "", text, (c, t) => CalcViews.Typing(c, part, t));
        box.Margin = new Thickness(0, 5, 0, 0);
        var hint = CalcSmall("", "Muted", new Thickness(2, 4, 0, 0));
        var all = new StackPanel { Margin = new Thickness(0, 7, 0, 7) };
        all.Children.Add(head);
        all.Children.Add(box);
        all.Children.Add(hint);
        var border = new Border { Child = all };
        _calcFields[part.ToString()] = new CalcField(border, box, score, hint);
        return border;
    }

    private TextBox CalcBox(string key, string name, string sample, string text, Func<CalcSettings, string, CalcSettings> write)
    {
        var box = new TextBox { Style = Look("Input"), Height = 32, MaxLength = 120, Text = text, Tag = sample, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(box, name);
        box.TextChanged += (_, _) => { if (_calcFields.ContainsKey(key)) Calc(c => write(c, box.Text ?? "")); };
        return box;
    }

    private void CalcHint(string key, string text, bool bad)
    {
        var hint = _calcFields[key].Hint;
        hint.Text = text;
        hint.Foreground = Br(bad ? "Red" : "Muted");
        hint.Visibility = Seen(text.Length > 0);
    }

    private static Border CalcSeasons(string name, IReadOnlyList<int> ids, int now, string group, Action<int> pick)
    {
        var seg = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (int id in ids)
        {
            var button = new RadioButton { GroupName = group, Style = Look("Seg"), Content = id.ToString(CultureInfo.InvariantCulture), Tag = id, Padding = new Thickness(13, 0, 13, 0), IsChecked = id == now };
            AutomationProperties.SetName(button, $"시즌 {id}");
            button.Checked += (_, _) => pick(id);
            seg.Children.Add(button);
        }
        return new Border { Child = CalcLine(name, "", new Border { Style = Look("SegBox"), Child = seg }) };
    }

    private Button CalcStep(string mark, string name, int by)
    {
        var button = new Button { Style = Look("Step"), Content = new System.Windows.Shapes.Path { Data = Geometry.Parse(mark), Stroke = Br("Ink"), StrokeThickness = 1.7, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        button.ToolTip = name;
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => MoveOpen(by);
        return button;
    }

    /// <summary>이름(아래에 작은 글) | 오른쪽에 놓는 것.</summary>
    private static Grid CalcLine(string name, string sub, UIElement right)
    {
        var grid = CalcColumns(new GridLength(1, GridUnitType.Star), GridLength.Auto);
        grid.MinHeight = 42;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        var title = CalcClass(name, "RowTitle");
        title.ToolTip = name;
        words.Children.Add(title);
        if (sub.Length > 0)
        {
            var small = CalcClass(sub, "RowSub");
            small.ToolTip = sub;
            words.Children.Add(small);
        }
        grid.Children.Add(words);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        return grid;
    }

    /// <summary>점 · 이름(아래에 작은 글) · 오른쪽에 큰 글과 작은 글.</summary>
    private static Grid CalcItem(string name, string sub, string right, string small, Brush dot, bool faded = false, bool wrap = false)
    {
        var grid = CalcColumns(GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto);
        grid.MinHeight = 44;
        grid.Opacity = faded ? 0.5 : 1;
        grid.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = dot, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 11, 0) });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 10, 6) };
        Grid.SetColumn(words, 1);
        foreach (var (text, style) in new[] { (name, "RowTitle"), (sub, "RowSub") })
        {
            if (text.Length == 0) continue;
            var block = CalcClass(wrap ? Korean.KeepWords(text) : text, style);
            if (wrap) block.TextWrapping = TextWrapping.Wrap;
            else block.ToolTip = text;
            words.Children.Add(block);
        }
        grid.Children.Add(words);
        var side = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(side, 2);
        if (right.Length > 0) side.Children.Add(new TextBlock { Text = right, FontSize = 12.5, FontWeight = FontWeights.Medium, Foreground = Br("Ink"), HorizontalAlignment = HorizontalAlignment.Right });
        if (small.Length > 0) side.Children.Add(new TextBlock { Text = small, FontSize = 11.5, Foreground = Br("Muted"), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 2, 0, 0) });
        grid.Children.Add(side);
        return grid;
    }

    /// <summary>줄 사이에 실선을 넣어 가며 쌓는다.</summary>
    private static void AddRow(StackPanel to, UIElement row)
    {
        if (to.Children.Count > 0) to.Children.Add(new Border { Height = 1, Background = Br("Hair"), Margin = new Thickness(18, 0, 0, 0) });
        to.Children.Add(row);
    }

    private static Style Look(string key) => (Style)Application.Current.FindResource(key);

    private static Brush Br(string key) => (Brush)Application.Current.FindResource(key);

    private static string Plain(TextBlock block) => Korean.Plain(block.Text);

    private static TextBlock CalcSmall(string text, string brush, Thickness margin) =>
        new() { Text = text, FontSize = 11.5, Foreground = Br(brush), Margin = margin, TextTrimming = TextTrimming.CharacterEllipsis };

    private static TextBlock CalcClass(string text, string style) => new() { Text = text, Style = Look(style) };

    private static Border CalcGroup(UIElement child) => new() { Style = Look("Group"), Padding = new Thickness(16, 5, 16, 5), Child = child };

    private static Grid CalcColumns(params GridLength[] widths)
    {
        var grid = new Grid();
        foreach (var width in widths) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        return grid;
    }

    // ---------- 창 없이 시험할 때

    internal string DescribeCalc() =>
        $"tab={CalcTab()} exp={CalcExp.Visibility == Visibility.Visible} server={CalcServer.Visibility == Visibility.Visible} star={CalcStar.Visibility == Visibility.Visible} title=[{Plain(CalcTab() switch { "server" => CalcServerTitle, "star" => CalcStarTitle, _ => CalcExpTitle })}] " +
        $"hint=[{_calcFields["exp"].Hint.Text}] rows={CalcExpRows.Children.Count} marks={(CalcMarks.Visibility == Visibility.Visible ? CalcMarkRows.Children.OfType<Grid>().Count() : 0)} month=[{(CalcMonthBox.Visibility == Visibility.Visible ? CalcMonthTitle.Text : "")}] day=[{CalcDayTitle.Text}] " +
        $"groups={CalcTimeline.Children.Count} next=[{Plain(CalcStarNext)}] before={_calcStarBefore!.Visibility == Visibility.Visible} saved={_settings.Calc.Level}/{_settings.Calc.Open}/{_settings.Calc.StarSeason}";

    /// <summary>tab:star · type:level=95 · season:calcexp=2 · boost · step:-1 · month:1 · day:2026-12-23 · site.</summary>
    internal void PressCalc(string what)
    {
        var click = new RoutedEventArgs(Button.ClickEvent);
        string[] part = what.Split([':', '='], 3);
        switch (part[0])
        {
            case "tab": (part[1] switch { "server" => CalcTabServer, "star" => CalcTabStar, _ => CalcTabExp }).IsChecked = true; break;
            case "type": _calcFields[part[1]].Box.Text = part[2]; break;
            case "season":
                var form = part[1] == "calcexp" ? CalcExpForm : CalcStarForm;
                var line = (Grid)((Border)form.Children[0]).Child!;
                ((StackPanel)((Border)line.Children[1]).Child!).Children.OfType<RadioButton>().First(r => (int)r.Tag! == int.Parse(part[2], CultureInfo.InvariantCulture)).IsChecked = true;
                break;
            case "boost":
                var boost = ((Grid)CalcExpForm.Children[^1]).Children.OfType<CheckBox>().First();
                boost.IsChecked = boost.IsChecked != true;
                boost.RaiseEvent(click);
                break;
            case "step": ((Grid)_calcFields["open"].Box.Parent!).Children.OfType<Button>().ElementAt(part[1] == "1" ? 1 : 0).RaiseEvent(click); break;
            case "month": (part[1] == "1" ? CalcMonthNext : part[1] == "0" ? CalcMonthNow : CalcMonthPrev).RaiseEvent(click); break;
            case "day": CalcDays.Children.OfType<Button>().First(b => ((DateOnly)b.Tag!).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) == part[1]).RaiseEvent(click); break;
            case "site": CalcSiteBtn.RaiseEvent(click); break;
            default: throw new ArgumentException("모르는 단추: " + what);
        }
    }
}
