using Sxs.Core.Vision;

namespace Sxs.Core.Gather;

/// <summary>
/// 「차원문」 창: 큰 지도의 차원문 표시를 누르면 뜨는 창 (그림 · 제목 「차원문」 · 「고대의 차원문, 활성화하면 공간 이동이 가능합니다.」 · 「전송」 단추).
/// 12-23 실제 게임에서 숲 → 바위 → 안개로 옮기며 찍은 네 장: 두 나라 다 같은 자리이고, 드는 재화는 없었다.
/// </summary>
public static class GateWindow
{
    /// <summary>제목 「차원문」 조각(data/gather/gate.png · 100 × 55)이 놓인 자리.</summary>
    public const int MarkX = 40, MarkY = 950;

    /// <summary>제목 조각과의 색 차이가 이만큼까지면 그 창이다 (실제 화면 네 장: 0.0 ~ 1.1).</summary>
    public const double MaxDiff = 6;

    /// <summary>「전송」 단추의 가운데 (단추는 x 238 ~ 662 · y 1109 ~ 1175).</summary>
    public static readonly (int X, int Y) Send = (450, 1142);

    public static Picture? Load(string dataDir) => WorldReader.LoadExtra(dataDir, "gate.png");

    /// <summary>「차원문」 창이 떠 있고 「전송」 단추도 있나 (활성화하지 않은 차원문이면 단추가 없거나 다를 수 있다 — 그러면 누르지 않는다).</summary>
    public static bool Shown(Picture frame, Picture? mark)
    {
        if (mark is null || Matcher.Diff(frame, mark, MarkX, MarkY) > MaxDiff) return false;
        // 단추의 바탕: 글자(가운데)를 피한 왼쪽 · 오른쪽 열두 점이 다 노란빛 연두 (204 ~ 217, 207 ~ 219, 102 ~ 108)
        foreach (int x in new[] { 270, 310, 350, 550, 590, 630 })
            foreach (int y in new[] { 1130, 1152 })
            {
                int o = (y * frame.Width + x) * 3;
                if (frame.Rgb[o] is < 180 or > 235 || frame.Rgb[o + 1] is < 180 or > 235 || frame.Rgb[o + 2] is < 70 or > 150) return false;
            }
        return true;
    }
}
