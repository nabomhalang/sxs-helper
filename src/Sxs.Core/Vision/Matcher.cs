namespace Sxs.Core.Vision;

/// <summary>
/// 그림 비교. PowerShell 판의 SxsMatch (lib/vision.ps1) 를 값이 똑같이 나오게 그대로 옮긴 것이라,
/// 식 · 경계 · 비교 부호를 바꾸면 저장 화면 판정 (tools/parity) 이 어긋난다.
/// </summary>
public static class Matcher
{
    /// <summary>기준 그림이 화면 밖으로 나갈 때 Diff 가 돌려주는 값.</summary>
    public const double OutOfBounds = 999;

    /// <summary>화면의 (x, y) 자리와 기준 그림의 색 차이 합 (채널마다 절댓값). 화면 밖이면 -1.</summary>
    public static long DiffSum(Picture frame, Picture tpl, int x, int y)
    {
        if (x < 0 || y < 0 || x + tpl.Width > frame.Width || y + tpl.Height > frame.Height) return -1;
        int w3 = tpl.Width * 3;
        byte[] f = frame.Rgb, t = tpl.Rgb;
        long sum = 0;
        for (int j = 0; j < tpl.Height; j++)
        {
            int fo = ((y + j) * frame.Width + x) * 3, to = j * w3;
            for (int i = 0; i < w3; i++) sum += Math.Abs(f[fo + i] - t[to + i]);
        }
        return sum;
    }

    /// <summary>화면의 (x, y) 자리와 기준 그림의 평균 색 차이 (0 = 똑같음).</summary>
    public static double Diff(Picture frame, Picture tpl, int x, int y)
    {
        long sum = DiffSum(frame, tpl, x, y);
        if (sum < 0) return OutOfBounds;
        return (double)sum / (tpl.Width * 3 * tpl.Height);
    }

    /// <summary>
    /// 화면의 x 줄에서 y0 ~ y1 사이를 세로로 훑어 기준 그림과 가장 잘 맞는 y (평균 색 차이가 thr 이하일 때만 · 없으면 -1).
    /// 밀리는 목록의 카드처럼 세로 자리가 그때그때 다른 그림에 쓴다.
    /// </summary>
    public static int FindY(Picture frame, Picture tpl, int x, int y0, int y1, double thr)
    {
        if (y0 < 0) y0 = 0;
        if (y1 > frame.Height - tpl.Height) y1 = frame.Height - tpl.Height;
        if (x < 0 || x + tpl.Width > frame.Width || y1 < y0) return -1;
        int w3 = tpl.Width * 3, h = tpl.Height;
        byte[] f = frame.Rgb, t = tpl.Rgb;
        long best = (long)(thr * w3 * h) + 1;
        int bestY = -1;
        for (int y = 0; y <= y1 - y0; y++)
        {
            long sum = 0;
            // 지금까지 가장 낮은 합을 넘으면 그 자리는 바로 버린다
            for (int j = 0; j < h && sum < best; j++)
            {
                int fo = ((y0 + y + j) * frame.Width + x) * 3, to = j * w3;
                for (int i = 0; i < w3; i++) sum += Math.Abs(f[fo + i] - t[to + i]);
            }
            if (sum < best) { best = sum; bestY = y0 + y; }
        }
        return bestY;
    }

    /// <summary>
    /// 범위 안에서 (r, g, b) ± tol 색인 덩어리들을 위에서부터 (높이가 같으면 왼쪽부터) 돌려준다.
    /// step 점마다 하나씩만 보고 (격자), 격자에서 두 칸 안쪽으로 이어진 것을 한 덩어리로 묶는다. 칸 수가 minCells 보다 작은 것은 버린다.
    /// </summary>
    public static List<Cluster> Clusters(Picture frame, Area box, int r, int g, int b, int tol, int step, int minCells)
    {
        if (box.X < 0 || box.Y < 0 || box.W <= 0 || box.H <= 0 || box.X + box.W > frame.Width || box.Y + box.H > frame.Height)
            throw new ArgumentException("찾는 범위가 화면 밖이에요.");
        byte[] f = frame.Rgb;
        int gw = box.W / step + 1, gh = box.H / step + 1;
        var on = new bool[gw, gh];
        for (int gy = 0; gy < gh; gy++)
            for (int gx = 0; gx < gw; gx++)
            {
                int x = gx * step, y = gy * step;
                if (x >= box.W || y >= box.H) continue;
                int o = ((box.Y + y) * frame.Width + box.X + x) * 3;
                if (Math.Abs(f[o] - r) <= tol && Math.Abs(f[o + 1] - g) <= tol && Math.Abs(f[o + 2] - b) <= tol) on[gx, gy] = true;
            }
        var seen = new bool[gw, gh];
        var found = new List<Cluster>();
        var stack = new Stack<(int X, int Y)>();
        for (int gy = 0; gy < gh; gy++)
            for (int gx = 0; gx < gw; gx++)
            {
                if (!on[gx, gy] || seen[gx, gy]) continue;
                stack.Push((gx, gy));
                seen[gx, gy] = true;
                long sx = 0, sy = 0;
                int n = 0;
                while (stack.Count > 0)
                {
                    var a = stack.Pop();
                    sx += a.X; sy += a.Y; n++;
                    for (int dx = -2; dx <= 2; dx++)
                        for (int dy = -2; dy <= 2; dy++)
                        {
                            int nx = a.X + dx, ny = a.Y + dy;
                            if (nx < 0 || ny < 0 || nx >= gw || ny >= gh) continue;
                            if (on[nx, ny] && !seen[nx, ny]) { seen[nx, ny] = true; stack.Push((nx, ny)); }
                        }
                }
                if (n >= minCells) found.Add(new Cluster(box.X + (int)(sx * step / n), box.Y + (int)(sy * step / n), n));
            }
        // 위에서부터, 높이가 같으면 왼쪽부터.
        // (PowerShell 판은 높이가 같은 덩어리의 순서가 정해져 있지 않았다 — 정렬이 같은 값의 순서를 지켜 주지 않아서)
        return found.OrderBy(c => c.Y).ThenBy(c => c.X).ToList();
    }
}
