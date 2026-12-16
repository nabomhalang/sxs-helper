using Sxs.Core.Run;
using Sxs.Core.Screens;
using Sxs.Core.Vision;

namespace Sxs.Tests;

/// <summary>
/// 지도대로 화면이 바뀌는 가짜 게임: 지금 화면(Current)의 조각을 빈 화면에 붙여 찍어 주고,
/// 누른 점이 그 화면 길(links · back)의 자리 ±25 안이면 · 키가 그 화면 뒤로 키이면 그 화면으로 바꾼다. Current = null 은 모르는 화면.
/// </summary>
internal sealed class AtlasGame
{
    public static readonly Atlas Map = Atlas.Load(Path.Combine(Paint.DataDir, "atlas"));

    public ScriptEmulator Emu { get; } = new();
    public string? Current { get; set; }

    /// <summary>늘 있지는 않은 단추(지도의 marks)를 안 보이게.</summary>
    public bool HideMarks { get; set; }

    /// <summary>눌러도 아무 일도 없음.</summary>
    public bool Stuck { get; set; }

    /// <summary>걸음대로 가는 대신 나올 화면 (가는 화면 id → 실제로 나올 화면 id).</summary>
    public Dictionary<string, string?> Instead { get; } = [];

    /// <summary>지도의 길보다 먼저 보는 누르기 (true = 여기서 처리함) — 구매 창 안의 단추 같은 것.</summary>
    public Func<int, int, bool>? Extra { get; set; }

    /// <summary>누를 때마다 (가는 화면이 정해진 뒤 · 그 화면 id).</summary>
    public List<string> Moves { get; } = [];

    public AtlasGame(string? start)
    {
        Current = start;
        Emu.BeforeCapture = _ => Emu.Now = Draw(Current, HideMarks);
        Emu.OnPress = (x, y) =>
        {
            if (Extra?.Invoke(x, y) == true) return;
            Move(Map.Get(Current ?? "")?.Links.Concat(Back()).FirstOrDefault(s => s.Tap is { } t && Math.Abs(t.X - x) <= 25 && Math.Abs(t.Y - y) <= 25));
        };
        Emu.OnKey = key => Move(Back().FirstOrDefault(s => s.Key == key));
    }

    private IEnumerable<AtlasStep> Back() => Map.Get(Current ?? "")?.Back is { } b ? [b] : [];

    private void Move(AtlasStep? step)
    {
        if (Stuck || step is null) return;
        Current = Instead.TryGetValue(step.To, out var other) ? other : step.To;
        Moves.Add(Current ?? "?");
    }

    public static Picture Draw(string? id, bool hideMarks = false)
    {
        var frame = Paint.Blank();
        if (id is null) return frame;
        var screen = Map.Get(id)!;
        foreach (var piece in screen.Need.Concat(hideMarks ? [] : screen.Marks.Values)) frame = frame.With(piece.Picture, piece.X, piece.Y);
        return frame;
    }

    public Navigator Navigator(int maxWrong = 3, Func<bool>? stop = null, List<string>? said = null) => new(new NavigatorParts
    {
        Emulator = Emu,
        Atlas = Map,
        Clock = new VirtualClock(new DateTime(2026, 12, 12, 9, 0, 0)),
        Random = new SystemRandom(7),
        Say = line => said?.Add(line),
        StopRequested = stop ?? (() => false),
        MaxWrong = maxWrong,
    });
}

public class NavigatorTests
{
    [Fact]
    public async Task 저택에서_철석_광굴까지_지도대로_간다()
    {
        var game = new AtlasGame("home");
        var result = await game.Navigator().GoAsync("realm_iron");
        Assert.True(result.Ok, result.Why);
        Assert.Equal("realm_iron", game.Current);
        Assert.Equal(AtlasGame.Map.Route("home", "realm_iron")!.Count, result.Steps);
        Assert.Equal(["note", "material", "realm_iron"], game.Moves);
    }

    [Fact]
    public async Task 비경_안에서_다른_비경으로는_목록을_거쳐_간다()
    {
        var game = new AtlasGame("realm_iron");
        var result = await game.Navigator().GoAsync("realm_sand");
        Assert.True(result.Ok, result.Why);
        Assert.Equal(["material", "realm_sand"], game.Moves);
    }

    [Fact]
    public async Task 구매_창에서는_취소로_나와서_간다()
    {
        var game = new AtlasGame("buy_gold");
        var result = await game.Navigator().GoAsync("note");
        Assert.True(result.Ok, result.Why);
        Assert.Equal("realm_gold", game.Moves[0]);
        // 「취소」 자리 (284,1042) 둘레만 눌렀다 — 「구매」(612,1042) 쪽이 아님
        var (x, y) = game.Emu.Presses[0];
        Assert.InRange(x, 284 - Navigator.StepHalfWidth, 284 + Navigator.StepHalfWidth);
        Assert.InRange(y, 1042 - Navigator.StepHalfHeight, 1042 + Navigator.StepHalfHeight);
    }

    [Fact]
    public async Task 이미_그_화면이면_아무것도_안_누른다()
    {
        var game = new AtlasGame("arena");
        var result = await game.Navigator().GoAsync("arena");
        Assert.True(result.Ok);
        Assert.Equal(0, result.Steps);
        Assert.Empty(game.Emu.Presses);
    }

    [Fact]
    public async Task 모르는_화면이면_아무것도_안_누르고_멈춘다()
    {
        var game = new AtlasGame(null);
        var result = await game.Navigator().GoAsync("realm_iron");
        Assert.False(result.Ok);
        Assert.Contains("지도에 없는 화면", result.Why, StringComparison.Ordinal);
        Assert.Empty(game.Emu.Presses);
        Assert.Empty(game.Emu.Keys);
    }

    [Fact]
    public async Task 가는_길에_모르는_화면이_나오면_거기서_멈춘다()
    {
        var game = new AtlasGame("home");
        game.Instead["material"] = null;
        var result = await game.Navigator().GoAsync("realm_iron");
        Assert.False(result.Ok);
        Assert.Equal(2, game.Emu.Presses.Count + game.Emu.Keys.Count); // 저택 → 노트 · 노트 → (모르는 화면) 뒤로는 안 누름
    }

    [Fact]
    public async Task 지도에_없는_곳으로는_안_간다()
    {
        var game = new AtlasGame("home");
        var result = await game.Navigator().GoAsync("nowhere");
        Assert.False(result.Ok);
        Assert.Empty(game.Emu.Presses);
    }

    [Fact]
    public async Task 누르기_직전에_창이_뜨면_그_걸음은_안_누르고_창부터_닫는다()
    {
        var game = new AtlasGame("note");
        // 두 번째 찍기(누르기 직전 확인)에서 「내 정보」 창이 떠 있음
        var paint = game.Emu.BeforeCapture!;
        game.Emu.BeforeCapture = i =>
        {
            if (i == 1) game.Current = "profile";
            paint(i);
        };
        var result = await game.Navigator().GoAsync("material");
        Assert.True(result.Ok, result.Why);
        Assert.Equal(4, game.Emu.Keys[0]);            // 처음 누른 것은 창의 뒤로 키
        Assert.Equal("home", game.Moves[0]);          // 창 → 저택
        Assert.Equal(["home", "note", "material"], game.Moves);
    }

    [Fact]
    public async Task 눌러도_그대로면_세_번째에_멈춘다()
    {
        var game = new AtlasGame("note") { Stuck = true };
        var said = new List<string>();
        var result = await game.Navigator(said: said).GoAsync("material");
        Assert.False(result.Ok);
        Assert.Contains("안 바뀌어서", result.Why, StringComparison.Ordinal);
        Assert.Equal(3, game.Emu.Presses.Count);
        Assert.Contains(said, l => l.Contains("그대로예요 (2번째)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 다른_화면이_나오면_센다_한_번에_멈추게도_할_수_있다()
    {
        var game = new AtlasGame("note");
        game.Instead["material"] = "contest";
        var result = await game.Navigator(maxWrong: 1).GoAsync("material");
        Assert.False(result.Ok);
        Assert.Contains("대신 경기 화면", result.Why, StringComparison.Ordinal);
        Assert.Single(game.Emu.Presses);
    }

    [Fact]
    public async Task 멈춰_달라고_하면_누르지_않는다()
    {
        var game = new AtlasGame("home");
        var result = await game.Navigator(stop: () => true).GoAsync("realm_iron");
        Assert.False(result.Ok);
        Assert.Empty(game.Emu.Presses);
    }

    [Fact]
    public async Task 못_찍으면_멈춘다()
    {
        var game = new AtlasGame("home");
        game.Emu.BeforeCapture = _ => game.Emu.Now = null;
        var result = await game.Navigator().GoAsync("note");
        Assert.False(result.Ok);
        Assert.Contains("못 찍어서", result.Why, StringComparison.Ordinal);
        Assert.Empty(game.Emu.Presses);
    }
}
