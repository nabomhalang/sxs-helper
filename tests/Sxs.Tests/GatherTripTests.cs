using Sxs.Core.Gather;
using Sxs.Core.Maps;
using Xunit;

namespace Sxs.Tests;

/// <summary>여러 나라를 이어서 도는 몸통 (지어낸 게임).</summary>
public sealed class GatherTripTests
{
    private static readonly (int X, int Y) A = (60, 100), B = (66, 104), C = (72, 108);

    private static int[] Ids(GatherTripRun run) => [.. run.Legs.Select(l => l.Kingdom.Id)];
    private static int Got(GatherLeg leg) => leg.Runs.Sum(r => r.Result?.Got.Count ?? 0);
    private static int Went(Journey.Trip trip, string spot) => trip.Log.Count(l => l.EndsWith($"{spot} 자리로 가요", StringComparison.Ordinal));

    [Fact]
    public async Task 세_나라를_차례로_돌고_잠금은_한_번만_쥔다()
    {
        var game = Journey.Game();
        var trip = Journey.NewTrip(game).MovedByHand();
        var run = await trip.Run(Journey.Stop(game, 11, A), Journey.Stop(game, 12, A), Journey.Stop(game, 13, A));
        Assert.True(run.End == TripEnd.Done, trip.Text);
        Assert.Equal([11, 12, 13], Ids(run));
        Assert.All(run.Legs, l => Assert.True(l.Runs.Count == 1 && Got(l) == 1 && l.Spots == 1 && l.Note.Length == 0, trip.Text));
        Assert.Equal((1, 1), (trip.Taken, trip.Released));
        // 카드에 보일 걸음: 몇 째 나라인가 · 손으로 옮기기를 기다리는 동안에는 언제까지인지
        Assert.Equal([(1, false), (2, false), (2, true), (2, false), (3, false), (3, true), (3, false)], trip.Steps.Select(s => (s.Index, s.WaitUntil is not null)));
        Assert.All(trip.Steps, s => Assert.Equal(3, s.Count));
    }

    [Fact]
    public async Task 스스로_옮기며_세_나라를_손_안_대고_돈다()
    {
        var game = Journey.Game();
        var trip = Journey.NewTrip(game);
        var run = await trip.Run(Journey.Stop(game, 11, A), Journey.Stop(game, 12, A), Journey.Stop(game, 13, A));
        Assert.True(run.End == TripEnd.Done, trip.Text);
        Assert.All(run.Legs, l => Assert.Equal(1, Got(l)));
        Assert.All(trip.Steps, s => Assert.Null(s.WaitUntil));
        Assert.Equal("고른 나라를 다 돌았어요 — 캔 것: 새알 1개 · 오아시스의 별 1개 · 문어 1개 · 숲 1/1곳 · 바위 1/1곳 · 안개 1/1곳", trip.Log[^1]);
    }

    [Fact]
    public async Task 지금_서_있는_나라부터_돈다()
    {
        var game = Journey.Game();
        game.Arrive(game.Row[2], (57, 104));
        var trip = Journey.NewTrip(game).MovedByHand();
        var run = await trip.Run(Journey.Stop(game, 11, A), Journey.Stop(game, 12, A), Journey.Stop(game, 13, A));
        Assert.True(run.End == TripEnd.Done, trip.Text);
        Assert.Equal([13, 11, 12], Ids(run));
    }

    [Fact]
    public async Task 한_나라가_중간에_멈추면_남은_자리를_한_번_더_돌고_다음_나라로_간다()
    {
        var game = Journey.Game();
        var trip = Journey.NewTrip(game);
        trip.OnLine = line =>
        {
            if (line == "새알 (66, 104) 자리로 가요") game.Hidden = true;            // 둘째 자리에서 다른 창이 덮었다
            else if (line.Contains("한 번 더", StringComparison.Ordinal)) game.Hidden = false;        // 그사이 걷혔다
        };
        trip.MovedByHand();
        var run = await trip.Run(Journey.Stop(game, 11, A, B, C), Journey.Stop(game, 12, A));
        Assert.True(run.End == TripEnd.Done, trip.Text);
        Assert.Equal((2, 2), (run.Legs[0].Runs.Count, Got(run.Legs[0])));        // 첫 자리 + 셋째 자리
        Assert.Equal((1, 1, 1), (Went(trip, "새알 (60, 100)"), Went(trip, "새알 (66, 104)"), Went(trip, "새알 (72, 108)")));        // 들른 자리는 다시 안 간다
        Assert.Equal(1, Got(run.Legs[1]));
    }

    [Fact]
    public async Task 두_번_멈춘_나라는_두고_다음_나라로_간다()
    {
        var game = Journey.Game();
        var trip = Journey.NewTrip(game);
        trip.OnLine = line =>
        {
            if (line is "새알 (60, 100) 자리로 가요" or "새알 (66, 104) 자리로 가요") game.Hidden = true;
            else if (line.Contains("한 번 더", StringComparison.Ordinal) || line.Contains("다음 나라로", StringComparison.Ordinal)) game.Hidden = false;
        };
        trip.MovedByHand();
        var run = await trip.Run(Journey.Stop(game, 11, A, B, C), Journey.Stop(game, 12, A));
        Assert.True(run.End == TripEnd.Done, trip.Text);
        Assert.Equal((2, 0), (run.Legs[0].Runs.Count, Got(run.Legs[0])));
        Assert.Contains("중간에 멈췄어요", run.Legs[0].Note, StringComparison.Ordinal);
        Assert.Equal(0, Went(trip, "새알 (72, 108)"));
        Assert.Equal(1, Got(run.Legs[1]));
    }

    [Fact]
    public async Task 다시_봐도_모르는_화면이면_거기서_끝내고_아무것도_안_누른다()
    {
        var game = Journey.Game();
        var trip = Journey.NewTrip(game);
        int after = 0;
        trip.OnLine = line => game.Hidden |= line == "새알 (66, 104) 자리로 가요";
        game.OnPress = (_, _) => after += game.Hidden ? 1 : 0;
        var run = await trip.Run(Journey.Stop(game, 11, A, B), Journey.Stop(game, 12, A));
        Assert.True(run.End == TripEnd.Lost, trip.Text);
        Assert.Equal(1, Got(run.Legs[0]));
        Assert.Empty(run.Legs[1].Runs);
        Assert.Equal(0, after);
        Assert.Equal(1, trip.Released);
    }

    [Fact]
    public async Task 도는_중에_다른_나라로_가_버리면_그_나라에서는_안_캐고_돌아올_때까지_기다린다()
    {
        var game = Journey.Game();
        game.Row[2].Nodes[B] = ("문어", 1);
        var trip = Journey.NewTrip(game);
        var there = new List<(int X, int Y)>();
        game.OnPress = (x, y) =>
        {
            if (game.Here.Kingdom.Id == 13) there.Add((x, y));
        };
        bool once = false;
        trip.OnLine = line =>
        {
            if (once || line != "새알 (66, 104) 자리로 가요") return;
            once = true;
            game.Arrive(game.Row[2], (57, 104));
        };
        trip.MovedByHand();
        var run = await trip.Run(Journey.Stop(game, 11, A, B, C));
        Assert.True(run.End == TripEnd.Done, trip.Text);
        Assert.Contains(trip.Log, l => l.Contains("숲의 나라로 옮겨 주세요", StringComparison.Ordinal));
        Assert.Equal(1, Went(trip, "새알 (72, 108)"));
        Assert.True(game.Row[2].Nodes.ContainsKey(B), "안개의 문어를 캤어요");
        Assert.All(there, p => Assert.True((Math.Abs(p.X - 770) < 40 && Math.Abs(p.Y - 222) < 40) || (Math.Abs(p.X - 93) < 40 && Math.Abs(p.Y - 1524) < 40), $"{p}\n{trip.Text}"));        // 미니맵 · 「<」 만
    }

    [Fact]
    public async Task 한도가_찬_등급은_나라마다_한_번만_보고_나머지는_다_돈다()
    {
        var game = Journey.Game();
        game.FullOf.Add("두두베리");
        GatherStop Both(int nation)
        {
            var stop = Journey.Stop(game, nation, C);
            foreach (var at in new[] { A, B }) game.Row.Single(n => n.Kingdom.Id == nation).Nodes[at] = ("두두베리", 2);
            return stop with
            {
                Spots = [new(GatherKind.Epic, "Rounberry", A.X, A.Y), new(GatherKind.Epic, "Rounberry", B.X, B.Y), .. stop.Spots],
                Room = new Dictionary<GatherKind, int> { [GatherKind.Epic] = 10, [GatherKind.Legendary] = 5 },
            };
        }
        var trip = Journey.NewTrip(game).MovedByHand();
        var run = await trip.Run(Both(11), Both(12));
        Assert.True(run.End == TripEnd.Done, trip.Text);
        Assert.All(run.Legs, l => Assert.Equal(1, Got(l)));
        Assert.Equal(2, trip.Log.Count(l => l.StartsWith("두두베리 ", StringComparison.Ordinal) && l.EndsWith("자리로 가요", StringComparison.Ordinal)));        // 나라마다 한 번
    }

    [Fact]
    public async Task 옮기기를_기다리는_동안_멈추면_바로_끝난다()
    {
        var game = Journey.Game();
        var trip = Journey.NewTrip(game, auto: false);
        DateTime asked = default;
        int presses = 0;
        trip.OnLine = line =>
        {
            if (!line.Contains("옮겨 주세요", StringComparison.Ordinal)) return;
            (asked, presses, trip.Stop) = (trip.Clock.Now, game.Presses.Count, true);
        };
        var run = await trip.Run(Journey.Stop(game, 11, A), Journey.Stop(game, 12, A));
        Assert.True(run.End == TripEnd.Stopped, trip.Text);
        Assert.True((trip.Clock.Now - asked).TotalSeconds <= 3);
        Assert.Equal(presses, game.Presses.Count);
        Assert.Equal(1, Got(run.Legs[0]));
    }

    [Fact]
    public async Task 삼_분_동안_안_옮기면_끝내고_캔_것은_남는다()
    {
        var game = Journey.Game();
        var trip = Journey.NewTrip(game, auto: false);
        var run = await trip.Run(Journey.Stop(game, 11, A), Journey.Stop(game, 12, A));
        Assert.True(run.End == TripEnd.Lost, trip.Text);
        Assert.Equal(1, Got(run.Legs[0]));
        Assert.Empty(run.Legs[1].Runs);
        Assert.Contains("바위의 나라로 안 옮겨져서", run.Why, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 나라_이름이_없는_곳으로_옮겨도_큰_지도로_알아본다()
    {
        var game = Journey.Game();
        game.Row[1].Place = "해변 부락";
        var trip = Journey.NewTrip(game).MovedByHand();
        var run = await trip.Run(Journey.Stop(game, 11, A), Journey.Stop(game, 12, A));
        Assert.True(run.End == TripEnd.Done, trip.Text);
        Assert.Equal(1, Got(run.Legs[1]));
    }

    [Fact]
    public async Task 고르지_않은_나라의_이름_없는_곳에서도_시작한다()
    {
        var game = Journey.Game();
        game.Arrive(game.Row[2], (57, 104));
        game.Row[2].Place = game.Place = "해변 부락";
        var trip = Journey.NewTrip(game);
        var run = await trip.Run(Journey.Stop(game, 11, A), Journey.Stop(game, 12, A));
        Assert.True(run.End == TripEnd.Done, trip.Text);
        Assert.Equal([11, 12], Ids(run));
        Assert.All(run.Legs, l => Assert.Equal(1, Got(l)));
    }

    [Fact]
    public async Task 도는_중에_고르지_않은_나라의_이름_없는_곳으로_가도_돌아와서_이어_간다()
    {
        var game = Journey.Game();
        game.Row[2].Place = "해변 부락";
        var trip = Journey.NewTrip(game);
        bool once = false;
        trip.OnLine = line =>
        {
            if (once || line != "새알 (66, 104) 자리로 가요") return;
            once = true;
            game.Arrive(game.Row[2], (57, 104));
        };
        var run = await trip.Run(Journey.Stop(game, 11, A, B, C), Journey.Stop(game, 12, A));
        Assert.True(run.End == TripEnd.Done, trip.Text);
        Assert.Equal((2, 1), (Got(run.Legs[0]), Got(run.Legs[1])));
    }

    [Fact]
    public async Task 옮긴_직후_화면을_한_번_못_찍어도_이어_간다()
    {
        var game = Journey.Game();
        var trip = Journey.NewTrip(game);
        trip.OnLine = line =>
        {
            if (line.Contains("바위의 나라에 왔어요", StringComparison.Ordinal)) game.FailShots.Add(game.Shots + 1);
        };
        var run = await trip.Run(Journey.Stop(game, 11, A), Journey.Stop(game, 12, A), Journey.Stop(game, 13, A));
        Assert.True(run.End == TripEnd.Done, trip.Text);
        Assert.All(run.Legs, l => Assert.Equal(1, Got(l)));
    }

    [Fact]
    public async Task 시작하지_못한_까닭을_있는_그대로_말한다()
    {
        // 초대 창이 끝까지 안 사라진다
        var game = Journey.Game();
        (game.InviteAtShot, game.InviteShots) = (1, 100_000);
        var trip = Journey.NewTrip(game);
        var run = await trip.Run(Journey.Stop(game, 11, A));
        Assert.Equal(TripEnd.NotStarted, run.End);
        Assert.Contains("초대 창", run.Why, StringComparison.Ordinal);
        Assert.Empty(game.Presses);

        // 이름 없는 곳이라 미니맵을 눌러 봤는데 모르는 화면이 떴다 → 「아무것도 누르지 않았어요」 는 거짓말
        game = Journey.Game();
        game.Place = "해변 부락";
        game.OnPress = (_, _) => game.Hidden = true;
        trip = Journey.NewTrip(game);
        run = await trip.Run(Journey.Stop(game, 11, A));
        Assert.Equal(TripEnd.NotStarted, run.End);
        Assert.Single(game.Presses);
        Assert.DoesNotContain("아무것도 누르지 않았어요", run.Why, StringComparison.Ordinal);

        // 첫 화면을 보는 동안 멈추기
        game = Journey.Game();
        game.Place = "해변 부락";
        trip = Journey.NewTrip(game);
        trip.Request = trip.Request with { StopRequested = () => game.Shots >= 2 };
        run = await trip.Run(Journey.Stop(game, 11, A));
        Assert.Equal(TripEnd.Stopped, run.End);
        Assert.Empty(game.Presses);
    }

    [Fact]
    public async Task 보기만_하는_판이면_처음_누를_곳에서_끝난다()
    {
        var game = Journey.Game();
        var trip = Journey.NewTrip(game, press: false);
        var run = await trip.Run(Journey.Stop(game, 11, A), Journey.Stop(game, 12, A));
        Assert.True(run.End == TripEnd.LookOnly, trip.Text);
        game.Arrive(game.Row[2], (57, 104));        // 고르지 않은 나라에 서 있다 → 옮기는 것도 안 한다
        run = await trip.Run(Journey.Stop(game, 11, A));
        Assert.True(run.End == TripEnd.LookOnly, trip.Text);
        Assert.Empty(game.Presses);
    }

    [Fact]
    public async Task 시작할_수_없으면_까닭을_말하고_안_누른다()
    {
        var game = Journey.Game();
        var stop = Journey.Stop(game, 11, A);
        var trip = Journey.NewTrip(game);
        Assert.Equal(TripEnd.NotStarted, (await trip.Run()).End);
        Assert.Contains("골라", trip.Log[^1], StringComparison.Ordinal);

        trip.Request = trip.Request with { TakeLock = () => null };
        Assert.Contains("다른 매크로", (await trip.Run(stop)).Why, StringComparison.Ordinal);

        trip = Journey.NewTrip(game);
        game.Hidden = true;
        var run = await trip.Run(stop);
        Assert.Equal(TripEnd.NotStarted, run.End);
        Assert.Contains("「맵 탐색」 화면", run.Why, StringComparison.Ordinal);
        Assert.Equal((1, 1), (trip.Taken, trip.Released));
        Assert.Empty(game.Presses);
    }
}
