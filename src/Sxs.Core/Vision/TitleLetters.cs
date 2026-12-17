namespace Sxs.Core.Vision;

/// <summary>
/// 제목 그림에서 글자의 흰 속과 어두운 테두리만 맞춰 본다. 배경은 안 본다.
/// 제목을 글자 폭만 한 칸들로 나눠 가장 안 맞는 칸의 차이를 준다 — 「일반」 과 「악몽」 처럼 두 글자만 다른 제목도 그 칸에서 걸린다.
/// 속과 테두리는 따로 잰다 — 같이 재면 하얗기만 한 화면도 맞는 것처럼 나온다.
/// </summary>
public sealed class TitleLetters
{
    /// <summary>
    /// 이 값 이하면 맞음. 정답을 아는 제목 여섯 장(세 던전의 일반 · 어려움)을 하나씩 빼고 만들어 재면
    /// 맞는 제목은 37 아래, 다른 제목은 75 위, 한 가지 색 화면은 98 위였다 (12-17).
    /// </summary>
    public const double Threshold = 55;

    private const int CellWidth = 31, MinPixels = 40, RingFrom = 1, RingTo = 3;

    private readonly Picture _title;
    private readonly List<int[]> _parts = [];      // 칸마다 속 · 테두리의 점 (제목 그림에서 몇 번째 점인가)

    public TitleLetters(Picture title)
    {
        _title = title;
        int w = title.Width, h = title.Height;
        var inside = new bool[w * h];
        for (int i = 0; i < inside.Length; i++)
        {
            byte r = title.Rgb[i * 3], g = title.Rgb[i * 3 + 1], b = title.Rgb[i * 3 + 2];
            int low = Math.Min(r, Math.Min(g, b)), high = Math.Max(r, Math.Max(g, b));
            inside[i] = low > 205 && high - low < 14;
        }
        int first = -1, last = -1;
        for (int x = 0; x < w; x++)
        {
            int count = 0;
            for (int y = 0; y < h; y++) if (inside[y * w + x]) count++;
            if (count <= 2) continue;
            if (first < 0) first = x;
            last = x;
        }
        if (first < 0) throw new InvalidDataException("제목 그림에 글자가 없어요.");

        // 가장 가까운 속까지 몇 점 떨어졌나 (가로 · 세로 중 먼 쪽 · RingTo 보다 멀면 안 본다)
        int Away(int x, int y)
        {
            int best = RingTo + 1;
            for (int j = Math.Max(0, y - RingTo); j <= Math.Min(h - 1, y + RingTo); j++)
                for (int i = Math.Max(0, x - RingTo); i <= Math.Min(w - 1, x + RingTo); i++)
                    if (inside[j * w + i]) best = Math.Min(best, Math.Max(Math.Abs(i - x), Math.Abs(j - y)));
            return best;
        }

        int cells = Math.Max(1, (int)Math.Round((last - first) / (double)CellWidth));
        double from = first - RingTo, step = (last + RingTo + 1 - from) / cells;
        for (int c = 0; c < cells; c++)
        {
            List<int> fill = [], ring = [];
            for (int x = Math.Max(0, (int)(from + c * step)); x < Math.Min(w, (int)(from + (c + 1) * step)); x++)
                for (int y = 0; y < h; y++)
                {
                    int away = Away(x, y);
                    if (away == 0) fill.Add(y * w + x);
                    else if (away is > RingFrom and <= RingTo) ring.Add(y * w + x);
                }
            foreach (var part in new[] { fill, ring }) if (part.Count >= MinPixels) _parts.Add([.. part]);
        }
        if (_parts.Count == 0) throw new InvalidDataException("제목 그림의 글자가 너무 작아요.");
    }

    /// <summary>화면의 (x, y) 자리에서 가장 안 맞는 칸의 평균 색 차이. 화면 밖이면 <see cref="Matcher.OutOfBounds"/>.</summary>
    public double Worst(Picture frame, int x, int y)
    {
        if (x < 0 || y < 0 || x + _title.Width > frame.Width || y + _title.Height > frame.Height) return Matcher.OutOfBounds;
        byte[] f = frame.Rgb, t = _title.Rgb;
        double worst = 0;
        foreach (var part in _parts)
        {
            long sum = 0;
            foreach (int at in part)
            {
                int to = at * 3, fo = ((y + at / _title.Width) * frame.Width + x + at % _title.Width) * 3;
                sum += Math.Abs(f[fo] - t[to]) + Math.Abs(f[fo + 1] - t[to + 1]) + Math.Abs(f[fo + 2] - t[to + 2]);
            }
            worst = Math.Max(worst, sum / (3.0 * part.Length));
        }
        return worst;
    }
}
