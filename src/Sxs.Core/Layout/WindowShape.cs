namespace Sxs.Core.Layout;

/// <summary>칸 하나의 폭. 나눠 쓰는 칸(Share)은 남는 폭을 Size 비율로, 아니면 Size 만큼.</summary>
public readonly record struct Track(double Size, bool Share = true, double Min = 0, double Max = double.PositiveInfinity);

/// <summary>두 칸을 어떻게 놓나. Stacked 면 위아래로 세우고(폭은 안 쓴다), RightFirst 면 오른쪽 칸이 위로 간다.</summary>
public sealed record Split(double Gap, Track Left, Track Right, bool Stacked = false, bool RightFirst = false)
{
    public static Split Stack(double gap, bool rightFirst = false) => new(gap, new Track(1), new Track(1), true, rightFirst);
}

/// <summary>
/// 창 폭마다의 배치. 윈도우 · 맥 창이 같은 표를 쓰고, 창은 여기 적힌 대로 칸을 놓기만 한다.
/// 좁음 = 화면마다 한 줄로 세우고 화면째 굴린다 · 보통 = 두 칸 · 넓음 = 설정 · 숙제 칸이 하나씩 더 갈라진다.
/// </summary>
public sealed record WindowShape
{
    /// <summary>보이는 창의 가장 작은 크기 (그림자 자리 빼고).</summary>
    public const double MinWidth = 480, MinHeight = 460;

    public const double DefaultWidth = 1052, DefaultHeight = 792;

    /// <summary>이 폭부터 두 칸 · 메뉴 글자 · 넓은 배치.</summary>
    public const double TwoFrom = 720, MenuFrom = 900, WideFrom = 1360;

    private WindowShape() { }

    /// <summary>왼쪽 메뉴를 아이콘만 남긴다.</summary>
    public bool Rail { get; private init; }

    /// <summary>한 줄로 세우고 화면째 굴린다 (칸마다 따로 굴리지 않는다).</summary>
    public bool Narrow { get; private init; }

    public bool Wide { get; private init; }

    /// <summary>던전: 상태 글 | 숫자 · 단추.</summary>
    public required Split Status { get; init; }

    /// <summary>던전: 설정 | 기록.</summary>
    public required Split Dungeon { get; init; }

    /// <summary>던전 설정: 던전 · 제한 | 스위치.</summary>
    public required Split Options { get; init; }

    /// <summary>블랙리스트: 차단한 사람 | 최근 만난 사람.</summary>
    public required Split Black { get; init; }

    /// <summary>일일 숙제: 숙제 줄 | 오늘 숙제 · 대신 하기.</summary>
    public required Split Homework { get; init; }

    /// <summary>일일 숙제 오른쪽: 오늘 숙제 | 대신 하기.</summary>
    public required Split Today { get; init; }

    /// <summary>채집 지도: 지도 | 재료 · 구역.</summary>
    public required Split Gather { get; init; }

    /// <summary>매크로가 아는 화면: 지금 화면 | 아는 화면.</summary>
    public required Split Screens { get; init; }

    /// <summary>계산기: 적는 칸 | 셈한 것. 한 줄이면 이 화면은 화면째 굴린다.</summary>
    public required Split Calc { get; init; }

    /// <summary>채팅 · 설정: 묶음 두 줄.</summary>
    public required Split Forms { get; init; }

    private static readonly WindowShape One = new()
    {
        Rail = true,
        Narrow = true,
        Status = Split.Stack(18),
        Dungeon = Split.Stack(16),
        Options = Split.Stack(16),
        Black = Split.Stack(20),
        Homework = Split.Stack(20, rightFirst: true),       // 숙제 줄이 길어서 진행 · 단추가 먼저 보이게
        Today = Split.Stack(14),
        Gather = Split.Stack(14),
        Screens = Split.Stack(20),
        Calc = Split.Stack(16),
        Forms = Split.Stack(20),
    };

    private static readonly WindowShape Two = new()
    {
        Status = new(28, new(1), new(348, Share: false)),
        // 창이 좁아지면 설정 칸이 먼저 368(던전 넷이 한 줄에 들어가는 폭)까지 줄고, 나머지를 기록 칸이 쓴다
        Dungeon = new(20, new(404, Min: 368, Max: 404), new(368, Min: 190)),
        Options = Split.Stack(16),
        Black = new(20, new(388, Min: 300, Max: 388), new(380, Min: 240)),
        Homework = new(20, new(460, Min: 336, Max: 480), new(320, Min: 200)),
        Today = Split.Stack(14),
        Gather = new(14, new(1), new(254, Share: false)),
        Screens = new(20, new(336, Min: 292, Max: 336), new(420, Min: 240)),
        Calc = new(20, new(320, Min: 260, Max: 320), new(440, Min: 340)),
        Forms = new(20, new(1), new(1)),
    };

    private static readonly WindowShape Three = new()
    {
        Wide = true,
        Status = new(40, new(1), new(420, Share: false)),
        Dungeon = new(20, new(1.6, Min: 752, Max: 860), new(1, Min: 300)),
        Options = new(16, new(1), new(1)),
        Black = new(20, new(1, Max: 560), new(1, Max: 560)),
        Homework = new(20, new(1, Min: 420, Max: 560), new(1.35, Max: 900)),
        Today = new(14, new(1), new(1)),
        Gather = new(14, new(1), new(300, Share: false)),
        Screens = new(20, new(1, Max: 400), new(2.4)),
        Calc = new(20, new(1, Max: 360), new(2.4, Max: 900)),
        // 줄의 이름과 스위치가 너무 멀어지지 않게
        Forms = new(20, new(1, Max: 600), new(1, Max: 600)),
    };

    // 달력 일곱 칸과 레벨 표는 이 폭에서 반으로 나누면 글자가 잘린다 → 계산기만 한 줄로
    private static readonly WindowShape TwoRail = Two with { Rail = true, Calc = Split.Stack(16) };

    /// <param name="width">보이는 창의 폭 (그림자 자리 빼고).</param>
    public static WindowShape Of(double width) => width < TwoFrom ? One : width < MenuFrom ? TwoRail : width < WideFrom ? Two : Three;

    /// <summary>한 줄일 때 채집 지도의 높이: 창에 다 들어오면서 아래 재료 칸이 조금 보이게.</summary>
    public static double MapHeight(double windowHeight) => Math.Clamp(windowHeight - 290, 250, 620);
}
