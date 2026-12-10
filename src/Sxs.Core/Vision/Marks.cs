namespace Sxs.Core.Vision;

/// <summary>기준 그림 한 장으로는 못 찾는 것들: 로비 맵의 투표 칸 · 결과 화면의 따봉 버튼 (900 × 1600 화면 기준).</summary>
public static class Marks
{
    /// <summary>로비 맵에서 노란 테두리 칸을 찾는 범위.</summary>
    public static readonly Area LobbyArea = new(100, 560, 750, 640);

    /// <summary>로비 맵의 노란 테두리 칸들 (위에서부터).</summary>
    public static List<Cluster> LobbyCells(Picture frame) => Matcher.Clusters(frame, LobbyArea, 204, 207, 103, 28, 6, 8);

    /// <summary>
    /// 로비 맵에서 투표할 칸: 노란 테두리 칸들 중 맨 위 것 (맨 아래는 지금 있는 칸). 맨 위 줄에 칸이 여럿이면 왼쪽 것.
    /// 두 개 넘게 안 잡히면 null.
    /// </summary>
    public static Box? LobbyBox(Picture frame)
    {
        var cells = LobbyCells(frame);
        if (cells.Count < 2) return null;
        return new Box(cells[0].X - 28, cells[0].Y - 28, cells[0].X + 28, cells[0].Y + 28);
    }

    /// <summary>결과 화면 따봉 버튼 네 칸의 왼쪽 위 자리 (내 칸에는 버튼이 없다).</summary>
    public static readonly (int X, int Y)[] ThumbSlots = [(103, 1010), (305, 1010), (507, 1010), (710, 1010)];

    /// <summary>따봉 그림과의 평균 색 차이가 이 값 이하면 아직 안 누른 흰 따봉.</summary>
    public const double ThumbThreshold = 15;

    /// <summary>아직 안 누른 흰 따봉 버튼의 누를 칸들 (왼쪽부터).</summary>
    public static List<Box> ThumbBoxes(Picture frame, Picture thumbOff)
    {
        var boxes = new List<Box>();
        foreach (var (x, y) in ThumbSlots)
            if (Matcher.Diff(frame, thumbOff, x, y) <= ThumbThreshold) boxes.Add(new Box(x, y + 2, x + 87, y + 29));
        return boxes;
    }
}
