using Sxs.Core.Maps;

namespace Sxs.Core.Gather;

/// <summary>이어서 도는 판의 지금 걸음: Count 나라 중 Index 째 (1부터) · WaitUntil = 손으로 옮기기를 기다리는 중이면 언제까지.</summary>
public sealed record GatherTripStep(int Index, int Count, GatherKingdom Kingdom, DateTime? WaitUntil = null);

public enum TripEnd
{
    /// <summary>고른 나라를 다 돌았다 (중간에 멈춘 나라가 있으면 그 나라의 Note 에).</summary>
    Done,
    Stopped,
    /// <summary>모르는 화면 · 안 옮겨짐 · 화면을 못 찍음 — 통째로 멈췄다.</summary>
    Lost,
    LookOnly,
    /// <summary>시작하지 못했다 (아무것도 누르지 않았다).</summary>
    NotStarted,
}

/// <summary>나라 하나를 돈 것: 고른 자리 수 · 돈 판들 (중간에 멈춰 한 번 더 돌면 둘 · 못 간 나라는 빈 것) · 다 못 돈 까닭 (다 돌았으면 빈칸).</summary>
public sealed record GatherLeg(GatherKingdom Kingdom, int Spots, IReadOnlyList<GatherRun> Runs, string Note);

/// <param name="Legs">돈 차례대로 (못 간 나라도 들어 있다).</param>
public sealed record GatherTripRun(TripEnd End, IReadOnlyList<GatherLeg> Legs, string Why);

/// <summary>
/// 여러 나라를 이어서 한 바퀴: 지금 있는 나라부터 나라마다 <see cref="GatherSession"/> 을 돌리고, 다 돌면 다음 나라로 옮긴다 (<see cref="GatherMover"/>).
/// 한 나라가 중간에 멈추면 잠깐 뒤 화면을 다시 보고, 아는 화면이면 남은 자리를 한 번 더 돈다 — 또 멈추면 그 나라는 두고 다음 나라로 간다.
/// 다시 봐도 모르는 화면이면 거기서 끝낸다. 잠금은 처음부터 끝까지 한 번만 쥔다.
/// </summary>
public static class GatherTrip
{
    /// <summary>한 나라가 중간에 멈춘 뒤 화면을 다시 보기까지.</summary>
    public const int RetryMs = 5_000;

    /// <param name="r">나라마다 같은 것들 (Kingdom · Spots · Room 은 나라마다 바꿔 넣는다).</param>
    public static async Task<GatherTripRun> RunAsync(GatherRequest r, IReadOnlyList<GatherStop> stops, CancellationToken ct = default)
    {
        GatherTripRun NotStarted(string why)
        {
            r.Say(why);
            return new GatherTripRun(TripEnd.NotStarted, [.. stops.Select(s => new GatherLeg(s.Kingdom, s.Spots.Count, [], ""))], why);
        }

        if (stops.Count == 0) return NotStarted("캘 재료를 하나 이상 골라 주세요");
        foreach (var stop in stops)
            if (GatherSession.Missing(For(stop, stop.Spots, stop.Room)) is { } missing) return NotStarted(missing.Why);
        using var held = r.TakeLock();
        if (held is null) return NotStarted("다른 매크로가 이미 돌고 있어서 시작하지 않아요");
        if ((await GatherSession.ProbeAsync(r, ct).ConfigureAwait(false)).Problem is { } off) return NotStarted(off.Why);

        var mover = new GatherMover(GatherSession.Parts(r), [.. stops.Select(s => s.Kingdom)], r.NationLabels, r.GateMark);
        var place = await mover.WhereAsync(ct).ConfigureAwait(false);
        if (r.StopRequested())
        {
            var stopped = new GatherTripRun(TripEnd.Stopped, [.. stops.Select(s => new GatherLeg(s.Kingdom, s.Spots.Count, [], ""))], "");
            r.Say(GatherAutoViews.EndLine(stopped));
            return stopped;
        }
        if (Unknown(place))
        {
            if (place.Look.Frame is { } frame) r.Shots?.Keep("start", frame);
            return NotStarted(mover.Lost(place));
        }

        var order = GatherRoutes.From(stops, place.Nation);
        var legs = new List<GatherLeg>();
        r.Say($"{string.Join(" → ", order.Select(s => GatherNames.Kingdom(s.Kingdom).Short))} · {order.Sum(s => s.Spots.Count)}곳을 이어서 돌아요");
        for (int n = 0; n < order.Count; n++)
        {
            var stop = order[n];
            string name = GatherNames.Kingdom(stop.Kingdom).Full;
            var runs = new List<GatherRun>();
            string note = "";
            var (spots, room) = (stop.Spots, stop.Room);

            GatherTripRun Finish(TripEnd end, string why)
            {
                legs.Add(new GatherLeg(stop.Kingdom, stop.Spots.Count, runs, end == TripEnd.Stopped ? "" : why));
                legs.AddRange(order.Skip(n + 1).Select(s => new GatherLeg(s.Kingdom, s.Spots.Count, [], "")));
                var run = new GatherTripRun(end, legs, why);
                if (end is TripEnd.Lost && runs.Count == 0) r.Say(why);
                r.Say(GatherAutoViews.EndLine(run));
                return run;
            }

            r.OnStep?.Invoke(new GatherTripStep(n + 1, order.Count, stop.Kingdom));
            for (int tries = 0; ; tries++)
            {
                if (place.Nation != stop.Kingdom.Id)
                {
                    var (moved, why) = await mover.GoAsync(stop.Kingdom, until => r.OnStep?.Invoke(new GatherTripStep(n + 1, order.Count, stop.Kingdom, until)), ct).ConfigureAwait(false);
                    if (moved == MoveEnd.Stopped) return Finish(TripEnd.Stopped, "");
                    if (moved == MoveEnd.LookOnly) return Finish(TripEnd.LookOnly, why);
                    if (moved != MoveEnd.There) return Finish(TripEnd.Lost, why);
                    r.OnStep?.Invoke(new GatherTripStep(n + 1, order.Count, stop.Kingdom));
                }
                var run = await GatherSession.RunAsync(For(stop, spots, room), ct).ConfigureAwait(false);
                runs.Add(run);
                if (run.Result is { End: GatherEnd.Done }) break;
                if (run.Result is { End: GatherEnd.Stopped }) return Finish(TripEnd.Stopped, "");
                if (run.Result is { End: GatherEnd.LookOnly }) return Finish(TripEnd.LookOnly, run.Why);
                // 다시 해 볼 만한 것: 다른 화면이 끼어들었다 (Lost) · 시작하려고 보니 다른 나라거나 다른 화면이다 · 시작 점검의 한 장을 못 찍었다 (아래에서 세 번까지 다시 찍어 본다).
                // 그 밖(도는 중에 세 번 이어서 못 찍음 · 초대 창 · 에뮬레이터가 꺼짐)은 통째로 멈춘다
                if (run.Result is { End: GatherEnd.NoShot } or { Invited: true } || (run.Result is null && run.Start is not (GatherStart.WrongKingdom or GatherStart.WrongScreen or GatherStart.NoCapture))) return Finish(TripEnd.Lost, run.Why);
                if (run.Result is { } result) (spots, room) = (result.Rest, result.Left);
                bool again = tries == 0 && spots.Count > 0;
                if (!again) note = $"중간에 멈췄어요 — {run.Why}";
                if (!again && n == order.Count - 1) break;
                r.Say(again ? $"{name}에서 중간에 멈췄어요 — 잠깐 뒤 남은 자리 {spots.Count}곳을 한 번 더 돌아요"
                    : $"{name}는 여기까지 하고 다음 나라로 가요");
                if (!await mover.PauseAsync(RetryMs, ct).ConfigureAwait(false)) return Finish(TripEnd.Stopped, "");
                place = await mover.WhereAsync(ct).ConfigureAwait(false);
                if (r.StopRequested()) return Finish(TripEnd.Stopped, "");
                if (Unknown(place)) return Finish(TripEnd.Lost, run.Why);
                if (!again) break;
            }
            legs.Add(new GatherLeg(stop.Kingdom, stop.Spots.Count, runs, note));
            if (note.Length == 0) place = place with { Nation = stop.Kingdom.Id };
        }
        var done = new GatherTripRun(TripEnd.Done, legs, "");
        r.Say(GatherAutoViews.EndLine(done));
        return done;

        GatherRequest For(GatherStop stop, IReadOnlyList<GatherTarget> spots, IReadOnlyDictionary<GatherKind, int> room) =>
            r with { Kingdom = stop.Kingdom, Spots = spots, Room = room, TakeLock = () => new GatherSession.Nothing() };

        // 나라를 몰라도 맵 탐색 화면이나 고르지 않은 나라의 큰 지도면 거기서 옮겨 갈 수 있다
        static bool Unknown(GatherPlace place) => place is { Nation: null, LookOnly: false, Elsewhere: false } && place.Look.Kind != GatherScreen.World;
    }
}
