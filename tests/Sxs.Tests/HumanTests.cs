using System.Globalization;
using Sxs.Core.Run;
using Sxs.Core.Vision;

namespace Sxs.Tests;

public class HumanTests
{
    private static string[] Fixture(int seed) =>
        File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"human-{seed}.txt"))
            .Where(line => line.Length > 0 && !line.StartsWith('#')).ToArray();

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    private static void Close(double expected, double actual) =>
        Assert.True(Math.Abs(expected - actual) <= 1e-9 * Math.Max(1, Math.Abs(expected)), $"{expected:R} != {actual:R}");

    /// <summary>옛 판 스크립트(human.ps1)를 같은 씨앗으로 돌려 얻은 값과 한 줄씩 같아야 한다 — 부르는 순서까지.</summary>
    [Theory]
    [InlineData(12345)]
    [InlineData(7)]
    public void 같은_씨앗이면_PowerShell_판과_같은_값이_나온다(int seed)
    {
        var random = new SystemRandom(seed);
        int checkedLines = 0;
        foreach (var line in Fixture(seed))
        {
            var parts = line.Split(' ');
            switch (parts[0])
            {
                case "SEED":
                    Assert.Equal(seed, int.Parse(parts[1]));
                    break;
                case "GAUSS":
                    Close(Number(parts[1]), Human.Gauss(random, 0, 1));
                    break;
                case "GAUSS2":
                    Close(Number(parts[1]), Human.Gauss(random, 450, 37.5));
                    break;
                case "LOGN":
                    Close(Number(parts[1]), Human.LogNormal(random, 95, 0.35, 45, 250));
                    break;
                case "LOGN2":
                    Close(Number(parts[1]), Human.LogNormal(random, 1100, 0.45, 400, 4000));
                    break;
                case "UNI":
                    Close(Number(parts[1]), Human.Uniform(random, 250, 800));
                    break;
                case "INT":
                    Assert.Equal(int.Parse(parts[1]), Human.ToInt(Human.Uniform(random, 0, 1200)));
                    break;
                case "SHELL":
                    continue;       // 바로 뒤 TAP 줄이 같은 값을 본다
                case "TAP":
                {
                    var b = parts[1].Split(',').Select(int.Parse).ToArray();
                    var tap = Human.PickTap(random, new Box(b[0], b[1], b[2], b[3]));
                    Assert.Equal($"{parts[2]} {parts[3]}", $"{tap.X},{tap.Y} {tap.DurationMs}");
                    break;
                }
                case "REACT":
                    Assert.Equal(int.Parse(parts[4]), Human.ReactionMs(random, parts[1], parts[2] == "1"));
                    break;
                case "REACT400":
                {
                    int hits = 0, sum = 0;
                    for (int i = 0; i < 400; i++)
                    {
                        int ms = Human.ReactionMs(random, "must", dawdle: true);
                        sum += ms;
                        if (ms > 4000) hits++;
                    }
                    Assert.Equal((int.Parse(parts[1]), int.Parse(parts[2])), (hits, sum));
                    break;
                }
                case "NEXT":
                    Assert.Equal((int.Parse(parts[1]), int.Parse(parts[2]), int.Parse(parts[3])), (random.Next(5, 12), random.Next(), random.Next()));
                    break;
                case "ROUND":
                    Assert.Equal(parts[1..].Select(int.Parse), new[] { 0.5, 1.5, 2.5, 3.5, -0.5, -1.5, 2.4999, 2.5001 }.Select(Human.ToInt));
                    break;
                default:
                    Assert.Fail("모르는 줄: " + line);
                    break;
            }
            checkedLines++;
        }
        Assert.True(checkedLines > 40, checkedLines.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void 누르는_끝점까지_옛_판의_명령과_같다()
    {
        // 정답 자료의 SHELL 줄: input swipe x y x2 y2 ms
        var random = new SystemRandom(12345);
        var lines = Fixture(12345);
        // TAP 앞까지 난수를 같은 만큼 쓴다
        for (int i = 0; i < 4; i++) Human.Gauss(random, 0, 1);
        for (int i = 0; i < 4; i++) Human.Gauss(random, 450, 37.5);
        for (int i = 0; i < 4; i++) Human.LogNormal(random, 95, 0.35, 45, 250);
        for (int i = 0; i < 4; i++) Human.LogNormal(random, 1100, 0.45, 400, 4000);
        for (int i = 0; i < 4; i++) Human.Uniform(random, 250, 800);
        for (int i = 0; i < 6; i++) Human.Uniform(random, 0, 1200);
        string? shell = null;
        int seen = 0;
        foreach (var line in lines)
        {
            if (line.StartsWith("SHELL ", StringComparison.Ordinal)) shell = line[6..];
            if (!line.StartsWith("TAP ", StringComparison.Ordinal)) continue;
            var b = line.Split(' ')[1].Split(',').Select(int.Parse).ToArray();
            var tap = Human.PickTap(random, new Box(b[0], b[1], b[2], b[3]));
            Assert.Equal(shell, $"input swipe {tap.X} {tap.Y} {tap.X2} {tap.Y2} {tap.DurationMs}");
            seen++;
        }
        Assert.Equal(6, seen);
    }

    [Fact]
    public void 누를_점은_늘_칸_안쪽이고_누르는_시간은_범위_안이다()
    {
        var random = new SystemRandom(99);
        var box = new Box(300, 1380, 600, 1470);
        for (int i = 0; i < 5000; i++)
        {
            var tap = Human.PickTap(random, box);
            Assert.InRange(tap.X, 336, 564);        // 가로 12% 안쪽
            Assert.InRange(tap.Y, 1393, 1457);      // 세로 15% 안쪽 (반올림 1점)
            Assert.InRange(tap.X2 - tap.X, -2, 2);
            Assert.InRange(tap.Y2 - tap.Y, -2, 2);
            Assert.InRange(tap.DurationMs, 45, 250);
        }
        Assert.Equal("442,1419 · 108ms", new Tap(442, 1419, 441, 1421, 108).Shown);
    }

    [Fact]
    public void 반응_시간은_범위_안이다()
    {
        var random = new SystemRandom(3);
        for (int i = 0; i < 3000; i++)
        {
            Assert.InRange(Human.ReactionMs(random, "accept", false), 100, 900);
            Assert.InRange(Human.ReactionMs(random, "result", true), 100, 900);
            Assert.InRange(Human.ReactionMs(random, "must", false), 400, 4000);
            Assert.InRange(Human.ReactionMs(random, "must", true), 400, 13000);
        }
    }

    [Fact]
    public async Task 가짜_시계는_기다린_만큼만_간다()
    {
        var clock = new VirtualClock(new DateTime(2026, 1, 1, 9, 0, 0));
        await clock.Delay(1500);
        await clock.Delay(0);
        clock.Advance(500);
        Assert.Equal(new DateTime(2026, 1, 1, 9, 0, 2), clock.Now);
        Assert.Equal([1500, 0], clock.Delays);
    }
}
