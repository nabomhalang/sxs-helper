using Sxs.Core.Vision;

namespace Sxs.Core.Run;

/// <summary>한 번 누르기: (X, Y) 에서 (X2, Y2) 로 DurationMs 동안.</summary>
public readonly record struct Tap(int X, int Y, int X2, int Y2, int DurationMs)
{
    /// <summary>기록에 적는 꼴: 「442,1419 · 108ms」.</summary>
    public string Shown => $"{X},{Y} · {DurationMs}ms";
}

/// <summary>
/// 사람처럼 누르기: 칸 안 아무 데나(가운데로 몰리게) · 누르는 시간 · 손 떨림 · 반응 시간. PowerShell 판의 lib/human.ps1.
/// 난수를 부르는 순서와 계산을 옛 판과 똑같이 둔다 — 같은 씨앗이면 같은 값이 나와야 재생으로 두 판을 맞춰 볼 수 있다.
/// </summary>
public static class Human
{
    /// <summary>
    /// PowerShell 의 <c>[int]</c>: 가장 가까운 정수로, 딱 가운데면 짝수 쪽으로 (0.5 → 0 · 1.5 → 2 · 2.5 → 2).
    /// C# 의 <c>(int)</c> 는 버림이라 그대로 옮기면 값이 달라진다.
    /// </summary>
    public static int ToInt(double value) => (int)Math.Round(value, MidpointRounding.ToEven);

    /// <summary>정규 분포 (난수 둘을 쓴다).</summary>
    public static double Gauss(IRandom random, double mean, double sd)
    {
        double u1 = 1.0 - random.NextDouble();
        double u2 = random.NextDouble();
        return mean + sd * Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }

    /// <summary>로그 정규 분포: 가운데 값이 median, min ~ max 로 자른다 (사람의 반응 시간 꼴).</summary>
    public static double LogNormal(IRandom random, double median, double sigma, double min, double max)
    {
        double value = median * Math.Exp(Gauss(random, 0, 1) * sigma);
        return Math.Min(max, Math.Max(min, value));
    }

    public static double Uniform(IRandom random, double a, double b) => a + (b - a) * random.NextDouble();

    /// <summary>
    /// 칸 안의 누를 점. 가운데 쪽으로 몰리고, 가장자리(가로 12% · 세로 15%)는 안 누른다.
    /// 끝점은 2점까지 떨리고, 누르는 시간은 95ms 쯤(45 ~ 250).
    /// </summary>
    public static Tap PickTap(IRandom random, Box box)
    {
        double cx = (box.X0 + box.X1) / 2.0, cy = (box.Y0 + box.Y1) / 2.0;
        int w = box.X1 - box.X0, h = box.Y1 - box.Y0;
        int x = ToInt(Math.Round(Math.Min(box.X1 - w * 0.12, Math.Max(box.X0 + w * 0.12, Gauss(random, cx, w / 6.0)))));
        int y = ToInt(Math.Round(Math.Min(box.Y1 - h * 0.15, Math.Max(box.Y0 + h * 0.15, Gauss(random, cy, h / 6.0)))));
        int x2 = x + random.Next(-2, 3);
        int y2 = y + random.Next(-2, 3);
        int duration = ToInt(LogNormal(random, 95, 0.35, 45, 250));
        return new Tap(x, y, x2, y2, duration);
    }

    /// <summary>
    /// 버튼을 보고 누르기까지 걸리는 시간(ms). 남을 기다리게 하는 수락 · 끝난 판 나가기는 빠르게,
    /// 그 밖은 1.1초쯤이고 dawdle 인 화면은 스무 번에 한 번 3 ~ 9초 더 (딴 데 보다가 누름).
    /// </summary>
    public static int ReactionMs(IRandom random, string action, bool dawdle)
    {
        if (action is "accept" or "result") return ToInt(LogNormal(random, 300, 0.5, 100, 900));
        double ms = LogNormal(random, 1100, 0.45, 400, 4000);
        if (dawdle && random.NextDouble() < 0.05) ms += Uniform(random, 3000, 9000);
        return ToInt(ms);
    }
}
