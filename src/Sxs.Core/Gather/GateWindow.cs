using Sxs.Core.Vision;

namespace Sxs.Core.Gather;

/// <summary>「차원문」 창을 알아보는 두 조각: 제목 「차원문」 · 단추의 글자 「전송」.</summary>
public sealed record GateMark(Picture Title, Picture Send);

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

    /// <summary>단추의 글자 「전송」 조각(data/gather/gate-send.png · 100 × 40)이 놓인 자리.</summary>
    public const int SendX = 400, SendY = 1122;

    /// <summary>글자 조각과의 색 차이의 끝 (실제 화면: 가만히 있을 때 0.0 · 눌려서 단추가 조금 커진 순간 8.1 · 글자 없는 단추 24.4 · 다른 낱말을 적어 넣으면 25 이상).</summary>
    public const double MaxSendDiff = 12;

    /// <summary>「전송」 단추의 가운데 (단추는 x 238 ~ 662 · y 1109 ~ 1175).</summary>
    public static readonly (int X, int Y) Send = (450, 1142);

    /// <summary>자료 폴더에서 두 조각을 읽는다. 하나라도 없으면 null (스스로 안 옮기고 손으로 옮기기를 기다린다).</summary>
    public static GateMark? Load(string dataDir) =>
        WorldReader.LoadExtra(dataDir, "gate.png") is { } title && WorldReader.LoadExtra(dataDir, "gate-send.png") is { } send ? new(title, send) : null;

    /// <summary>
    /// 「차원문」 창이 떠 있고 단추에 「전송」 이라고 적혀 있나. 제목과 단추 색만으로는 모자라다 —
    /// 활성화하지 않은 차원문이면 같은 창의 같은 단추에 「활성화」 나 값이 적혀 있을 수 있다 (본 적은 없다). 그러면 누르지 않는다.
    /// </summary>
    public static bool Shown(Picture frame, GateMark? mark)
    {
        if (mark is null || Matcher.Diff(frame, mark.Title, MarkX, MarkY) > MaxDiff || Matcher.Diff(frame, mark.Send, SendX, SendY) > MaxSendDiff) return false;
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
