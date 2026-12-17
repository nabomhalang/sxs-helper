using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Styling;
using Sxs.Core;

namespace Sxs.Desktop;

/// <summary>꾸밈 값 · 도움말 · 굴리기처럼 화면마다 되풀이되는 짧은 일.</summary>
public partial class MainWindow
{
    /// <summary>숫자 폭을 같게 (값이 바뀔 때 글자가 흔들리지 않게).</summary>
    private static readonly FontFeatureCollection Tnum = [FontFeature.Parse("+tnum")];

    private static object Res(string key) =>
        Application.Current!.TryGetResource(key, ThemeVariant.Dark, out var found) && found is not null
            ? found
            : throw new InvalidOperationException("꾸밈 값이 없어요: " + key);

    private static IBrush Br(string key) => (IBrush)Res(key);

    private static ControlTheme Th(string key) => (ControlTheme)Res(key);

    private static void Tip(Control control, object? text) => ToolTip.SetTip(control, text is "" ? null : text);

    /// <summary>
    /// 줄이 넘어가는 글자 칸은 한글 낱말 가운데에서 끊기지 않게 한다 (<see cref="Korean.KeepWords"/>).
    /// 창이 살아 있는 동안 계속 있는 칸에 걸어 두면, 글이 바뀔 때마다 다시 이어 준다.
    /// </summary>
    private static void KeepWordsTogether(ILogical element)
    {
        if (element is TextBlock block)
        {
            if (block.TextWrapping == TextWrapping.NoWrap) return;
            void Join()
            {
                string joined = Korean.KeepWords(block.Text ?? "");
                if (!string.Equals(joined, block.Text ?? "", StringComparison.Ordinal)) block.Text = joined;
            }
            block.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) Join(); };
            Join();
            return;
        }
        foreach (var child in element.GetLogicalChildren()) KeepWordsTogether(child);
    }

    /// <summary>칸에 적힌 글 (낱말 붙임 표시 없이).</summary>
    private static string Plain(TextBlock block) => Korean.Plain(block.Text ?? "");

    private async Task CopyAsync(string text)
    {
        if (Clipboard is { } clipboard) await clipboard.SetTextAsync(text);
    }
}

internal static class UiExtensions
{
    /// <summary>
    /// 고르는 칸이 골라졌을 때만 (풀릴 때는 안 부른다). Avalonia 는 새 칸을 켠 뒤에 옛 칸을 끄므로,
    /// 부르기 전에 같은 묶음의 다른 칸을 먼저 꺼서 「지금 고른 것」 이 늘 하나가 되게 한다 (윈도우 판과 같은 차례).
    /// </summary>
    public static void OnChecked(this RadioButton button, Action action) =>
        button.IsCheckedChanged += (_, _) =>
        {
            if (button.IsChecked != true) return;
            if (button.Parent is Panel panel)
                foreach (var other in panel.Children.OfType<RadioButton>())
                    if (!ReferenceEquals(other, button) && other.GroupName == button.GroupName && other.IsChecked == true) other.IsChecked = false;
            action();
        };

    public static void ScrollTo(this ScrollViewer view, double y) => view.Offset = new Vector(view.Offset.X, y);
}
