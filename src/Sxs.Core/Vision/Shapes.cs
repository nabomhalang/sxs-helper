namespace Sxs.Core.Vision;

/// <summary>누를 칸 · 찾은 칸: 왼쪽 위 (X0, Y0) ~ 오른쪽 아래 (X1, Y1).</summary>
public readonly record struct Box(int X0, int Y0, int X1, int Y1)
{
    public override string ToString() => $"{X0},{Y0},{X1},{Y1}";
}

/// <summary>화면 안의 네모 범위: 왼쪽 위 (X, Y) 에서 폭 W · 높이 H.</summary>
public readonly record struct Area(int X, int Y, int W, int H);

/// <summary>같은 색 점이 모인 덩어리 하나: 가운데 (X, Y) 와 크기 (격자 칸 수).</summary>
public readonly record struct Cluster(int X, int Y, int Cells);
