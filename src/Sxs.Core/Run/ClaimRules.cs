using System.Text.RegularExpressions;
using Sxs.Core.Vision;

namespace Sxs.Core.Run;

/// <summary>글자 읽기가 읽어 준 한 줄: 글자와 그 줄의 위쪽 y (읽힌 그림 안 좌표).</summary>
/// <param name="X">줄의 왼쪽 (낱말 칸들 중 가장 왼쪽 · 자리 찾기용).</param>
public sealed record TextLine(string Text, int Y, int X = 0);

/// <summary>
/// 보상 수령 확인 창을 알아보는 규칙. PowerShell 판의 lib/claim.ps1.
/// <para>
/// 확인 창은 기준 그림으로 못 알아본다 (다 뜬 뒤의 자리 · 크기를 모른다). 그래서 글자로 읽고, 「확인」 단추는 그때그때 노란 덩어리로 찾는다.
/// 같은 꼴의 다른 창(루나를 쓰는 길드 기부 · 보상 수령 횟수 「구매」 · 임대 확인)은 글자로 걸러 낸다.
/// </para>
/// 글자를 실제로 읽는 일(Windows 글자 읽기)은 밖에서 받는다 — 여기는 읽힌 줄을 보고 판단하는 부분이라 어디서나 시험할 수 있다.
/// </summary>
public static partial class ClaimRules
{
    /// <summary>확인 창을 찾는 범위 (900 x 1600) — 창이 뜨는 화면 가운데.</summary>
    public static readonly Area Area = new(60, 420, 780, 720);

    /// <summary>글자를 읽어 볼 배율 (범위를 이만큼 키운 그림으로). 1배에서 못 찾으면 2배.</summary>
    public static readonly IReadOnlyList<int> Scales = [1, 2];

    /// <summary><see cref="TextY"/>: 확인 창의 글이 아니다.</summary>
    public const int NotConfirm = -1;

    /// <summary><see cref="TextY"/>: 다른 창의 말(루나 · 구매 · 기부 · 임대)이 보인다 — 더 읽어 보지 않고 「아니다」.</summary>
    public const int OtherDialog = -2;

    [GeneratedRegex(@"\s")]
    private static partial Regex Space();

    private static string Tight(string text) => Space().Replace(text, "");

    /// <summary>
    /// 읽은 줄들이 「보상 수령 횟수 1회를 소모하여 … 수령하시겠습니까?」 확인 창의 글인가.
    /// 맞으면 「수령하시겠습니까」 줄의 위쪽 y, 아니면 <see cref="NotConfirm"/> · <see cref="OtherDialog"/>.
    /// 꼭 있어야 하는 말 둘 · 있으면 안 되는 말 넷. 숫자(남은 횟수)는 안 본다.
    /// </summary>
    public static int TextY(IReadOnlyList<TextLine> lines)
    {
        string all = Tight(string.Concat(lines.Select(l => l.Text)));
        if (all.Contains("루나", StringComparison.Ordinal) || all.Contains("구매", StringComparison.Ordinal)
            || all.Contains("기부", StringComparison.Ordinal) || all.Contains("임대", StringComparison.Ordinal)) return OtherDialog;
        if (!all.Contains("소모하여", StringComparison.Ordinal)) return NotConfirm;
        foreach (var line in lines)
            if (Tight(line.Text).Contains("수령하시겠습니까", StringComparison.Ordinal)) return line.Y;
        return NotConfirm;
    }

    /// <summary>
    /// rect 안에서 노란 점(빨강 · 초록은 밝고 파랑은 그보다 뚜렷이 낮음)이 모인 가로로 긴 덩어리 하나.
    /// 한 줄에 노란 점이 minRow 개 넘는 줄을 위아래로 이어 묶어 가장 두꺼운 묶음을 고르고,
    /// 그 묶음 안에서 노란 점이 minCol 개 넘는 칸의 왼쪽 · 오른쪽 끝을 잰다. 없으면 null.
    /// </summary>
    public static Area? YellowBox(Picture src, Area rect, int minRow, int minCol)
    {
        int x0 = Math.Max(rect.X, 0), y0 = Math.Max(rect.Y, 0);
        int x1 = Math.Min(rect.X + rect.W, src.Width), y1 = Math.Min(rect.Y + rect.H, src.Height);
        int w = x1 - x0, h = y1 - y0;
        if (w <= 0 || h <= 0) return null;
        var on = new bool[w * h];
        var rows = new int[h];
        for (int y = 0; y < h; y++)
        {
            int n = 0;
            for (int x = 0; x < w; x++)
            {
                int o = ((y0 + y) * src.Width + x0 + x) * 3;
                int r = src.Rgb[o], g = src.Rgb[o + 1], b = src.Rgb[o + 2];
                if (r > 170 && g > 170 && r - b > 45)
                {
                    on[y * w + x] = true;
                    n++;
                }
            }
            rows[y] = n;
        }
        int bestTop = -1, bestLen = 0, top = -1;
        for (int y = 0; y <= h; y++)
        {
            bool hit = y < h && rows[y] > minRow;
            if (hit)
            {
                if (top < 0) top = y;
            }
            else if (top >= 0)
            {
                if (y - top > bestLen)
                {
                    bestLen = y - top;
                    bestTop = top;
                }
                top = -1;
            }
        }
        if (bestTop < 0) return null;
        int left = -1, right = -1;
        for (int x = 0; x < w; x++)
        {
            int n = 0;
            for (int y = bestTop; y < bestTop + bestLen; y++)
                if (on[y * w + x]) n++;
            if (n > minCol)
            {
                if (left < 0) left = x;
                right = x;
            }
        }
        if (left < 0) return null;
        return new Area(x0 + left, y0 + bestTop, right - left + 1, bestLen);
    }

    /// <summary>
    /// 확인 창의 글(화면 좌표 textY) 아래에서 노란 「확인」 단추를 찾는다: 글 아래 40 ~ 420, 화면 오른쪽 절반 (「취소」 는 왼쪽 · 회색).
    /// 단추만 한 크기(가로 180 ~ 380 · 세로 40 ~ 110)일 때만. Tap = 단추 안쪽 (가로 18% · 세로 20% 씩 들여서).
    /// </summary>
    public static ClaimConfirm? Button(Picture frame, int textY)
    {
        if (YellowBox(frame, new Area(420, textY + 40, 420, 380), 120, 15) is not { } box) return null;
        if (box.W < 180 || box.W > 380 || box.H < 40 || box.H > 110) return null;
        // PowerShell 의 [int] 처럼 반올림한다 (절반은 짝수 쪽)
        int dx = Human.ToInt(box.W * 0.18), dy = Human.ToInt(box.H * 0.2);
        int right = box.X + box.W, bottom = box.Y + box.H;
        return new ClaimConfirm(new Box(box.X, box.Y, right, bottom), new Box(box.X + dx, box.Y + dy, right - dx, bottom - dy));
    }

    /// <summary>
    /// 이 화면이 보상 수령 확인 창이면 「확인」 단추, 아니면 null.
    /// readLines(배율) = 찾는 범위를 그 배율로 키운 그림에서 읽은 줄들. 1배에서 글을 못 찾으면 2배로 한 번 더 읽는다
    /// (다른 창의 말이 한 번이라도 읽혔으면 크게 다시 읽어 보지 않는다).
    /// </summary>
    public static ClaimConfirm? Find(Picture frame, Func<int, IReadOnlyList<TextLine>> readLines)
    {
        int textY = -1;
        foreach (int scale in Scales)
        {
            int y = TextY(readLines(scale));
            if (y == OtherDialog) return null;
            if (y >= 0)
            {
                textY = Area.Y + Human.ToInt((double)y / scale);
                break;
            }
        }
        return textY < 0 ? null : Button(frame, textY);
    }
}
