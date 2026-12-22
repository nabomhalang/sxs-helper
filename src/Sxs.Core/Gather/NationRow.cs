using Sxs.Core.Vision;

namespace Sxs.Core.Gather;

/// <summary>
/// 큰 지도 맨 아래에 나란히 있는 나라 단추 (초심의 섬 · 숲 · 바위 · 안개). 누르면 **지도만** 그 나라로 바뀐다 — 캐릭터는 안 옮겨진다.
/// 자리를 외우지 않고 단추의 글자 칸을 그림으로 찾는다: 새 나라가 열리면 단추가 늘어 자리가 밀린다.
/// </summary>
public static class NationRow
{
    /// <summary>글자 칸의 크기 · 세로 자리 (12-20 ~ 12-23 의 큰 지도 스무 장에서 한 점도 안 달랐다).</summary>
    public const int Width = 100, Height = 24, Top = 1503;

    /// <summary>세로로 이만큼 흔들려도 찾는다 · 가로로 훑는 곳 (「<」 단추 오른쪽부터 화면 끝까지).</summary>
    private const int Shake = 4, Left = 180;

    /// <summary>찾은 것으로 치는 색 차이 · 그 밖의 가장 비슷한 곳은 이만큼 더 달라야 한다 (실제 화면: 0.0 · 같은 줄의 다른 단추는 25 이상).</summary>
    private const double MaxDiff = 6, MinLead = 12;

    /// <summary>나라마다의 글자 칸 그림 (data/gather/nation-11.png …). 못 읽은 나라는 빠진다.</summary>
    public static IReadOnlyDictionary<int, Picture> Load(string dataDir) =>
        GatherRoutes.Nations.Select(id => (Id: id, Label: WorldReader.LoadExtra(dataDir, $"nation-{id}.png")))
            .Where(n => n.Label is { Width: Width, Height: Height }).ToDictionary(n => n.Id, n => n.Label!);

    /// <summary>그 나라 단추의 가운데. 없거나 · 크기가 달라졌거나 · 비슷한 것이 둘이면 null.</summary>
    public static (int X, int Y)? Find(Picture frame, Picture label)
    {
        (double Diff, int X, int Y) best = (double.MaxValue, 0, 0);
        var row = new List<(double Diff, int X)>();
        for (int x = Left; x + label.Width <= frame.Width; x++)
        {
            double here = double.MaxValue;
            for (int y = Top - Shake; y <= Top + Shake; y++)
            {
                double diff = Matcher.Diff(frame, label, x, y);
                here = Math.Min(here, diff);
                if (diff < best.Diff) best = (diff, x, y);
            }
            row.Add((here, x));
        }
        if (best.Diff > MaxDiff || row.Any(r => Math.Abs(r.X - best.X) > label.Width / 2 && r.Diff < best.Diff + MinLead)) return null;
        return (best.X + label.Width / 2, best.Y + label.Height / 2);
    }
}
