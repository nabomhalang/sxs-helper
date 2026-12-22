using System.Text;
using System.Text.Json;
using Sxs.Core.Vision;

namespace Sxs.Core.Maps;

/// <summary>
/// 창 없는 점검 · 그림용 가짜 사이트: 사이트와 같은 꼴의 **지어낸** 지도를 준다 (인터넷을 안 쓴다 · 진짜 자료는 저장소에 안 담는다).
/// </summary>
public sealed class DemoGather : IGatherWeb
{
    private static readonly (int Id, string Name, string[] Items)[] Kingdoms =
    [
        (11, "Verdantglade", ["Potato", "Rounberry", "Bird Egg"]), (12, "Cinder Ridge", ["Prickle Pear", "Chestnut", "Oasis Star"]),
        (13, "Aqualis", ["Aqua Dancer", "Petal Fish", "Octopus"]), (14, "Loong Haven", ["Beans", "Bamboo Shoot", "Bigclaw Crab"]),
        (17, "Aethyris", ["Orchid Spore", "Cloud Conch", "Solberry"]), (19, "Harpadia", ["Pumpkin", "Bounceberry", "Crystal Pineapple"]),
        (21, "Ignis", ["Dragon Fruit", "Frozen Shrimp", "Cryo Berry"]), (23, "Aeperis", ["Azurite Blueberry", "Obsidian Sea Cucumber", "Pink Diamond Fruit"]),
    ];

    private static readonly string[] Numerals = ["I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII"];

    /// <summary>사이트가 안 되는 척.</summary>
    public bool Down { get; set; }

    /// <summary>있으면 이것이 끝날 때까지 답을 안 준다 (받는 중인 모습).</summary>
    public TaskCompletionSource? Hold { get; set; }

    /// <summary>
    /// 단추 점검의 차례 (윈도우 · 맥 창이 같은 차례를 돈다): 이름 · 누를 것(Press 의 이름 · 「site:」 는 가짜 사이트) · DescribeMapSite 에 있어야 할 글.
    /// 처음에 사이트를 붙잡아 둔 채로(<see cref="Hold"/>) 지도 화면을 연다.
    /// </summary>
    public static IReadOnlyList<(string What, string Press, string[] Want)> Script { get; } =
    [
        ("gather-open", "", ["site=True screens=False state=Loading cover=[지도를 받는 중이에요]", "kingdoms=0", "reload=False", "sub=재료가 다시 나는 자리예요"]),
        ("gather-down", "site:down", ["state=Failed cover=[지도를 받지 못했어요]", "kingdoms=0", "reload=True", "foot=[자료: Purrwikimania]"]),
        ("gather-leave-down", "dungeon", ["state=Failed"]),
        ("gather-again-down", "map", ["state=Failed"]),
        ("gather-up", "site:up", ["state=Failed"]),
        ("gather-retry", "map-reload", ["state=Ready cover=[]", "kingdoms=8 head=[숲의 나라 · 채집 자리 84곳] whole=False layers=[Rare+,Epic+,Legendary+,Refined+]", "foot=[자료: Purrwikimania · ", "reload=True"]),
        ("gather-kingdom", "gather:kingdom:14", ["head=[비늘의 나라 · 채집 자리 114곳]", "layers=[Gem+,Rare+,Epic+,Legendary+,Refined+]", "saved=14/ "]),
        ("gather-layer-off", "gather:layer:refined", ["채집 자리 98곳]", "Refined-]", "saved=14/refined "]),
        ("gather-layer-off2", "gather:layer:gem", ["채집 자리 68곳]", "layers=[Gem-,", "saved=14/gem,refined "]),
        ("gather-area", "gather:area:0", ["head=[비늘의 나라 ", "whole=True"]),
        ("gather-hover", "gather:hover", ["tip=[콩]"]),
        ("gather-kind-off", "gather:layer:rare", ["tip=[]"]),
        ("gather-whole", "gather:whole", ["head=[비늘의 나라 · 채집 자리 34곳] whole=False"]),
        ("gather-all-off", "gather:layer:epic", ["채집 자리 12곳]"]),
        ("gather-none", "gather:layer:legendary", ["head=[비늘의 나라 · 오른쪽에서 재료를 켜 주세요]", "areas=0"]),
        ("gather-on", "gather:layer:epic", ["채집 자리 22곳]", "saved=14/gem,rare,legendary,refined "]),
        ("gather-other", "gather:kingdom:21", ["head=[이그니스 · 채집 자리 22곳]", "layers=[Gem-,Rare-,Epic+,Legendary-,Refined-]", "saved=21/"]),
        ("gather-down-again", "site:down", ["state=Ready"]),
        ("gather-reload-down", "map-reload", ["state=Failed cover=[]", "kingdoms=8 head=[이그니스 · 채집 자리 22곳]", "foot=[자료: Purrwikimania · 이번엔 못 받아서 전에 받은 지도예요]"]),
        ("gather-browse", "map-browse", []),
        ("gather-tab", "map-screens", ["site=False screens=True", "kingdoms=0"]),
        ("gather-tab-back", "map-site", ["site=True screens=False", "kingdoms=8 head=[이그니스"]),
        ("gather-up-again", "site:up", []),
    ];

    /// <summary>
    /// 「자동 채집」 카드의 단추 점검 (윈도우 · 맥 창이 같은 차례를 돈다 · <see cref="Script"/> 뒤 · 매크로가 멈춰 있을 때).
    /// 누를 것: Press 의 이름 · 「wait:running」 = 도는 모습이 될 때까지 · 「wait:done」 = 가짜 채집을 놓아주고 끝날 때까지 · 「page:…」 = 그 화면의 Describe 를 본다.
    /// </summary>
    public static IReadOnlyList<(string What, string Press, string[] Want)> AutoScript { get; } =
    [
        ("auto-open", "map", []),
        ("auto-ready", "map-site", ["site=True screens=False", "auto=[ready|멈춰 있어요|이그니스 · 22곳을 돌아요|시작하기:True|cancel=False]", "autoSub=[얼음 새우 22곳 — 지도에 켜 둔 자리만 돌아요 (아직 안 캐는 것: "]),
        ("auto-confirm", "gather:auto", ["auto=[confirm|확인|정말 시작할까요?|채집 시작:True|cancel=True]", "autoSub=[게임에서 이그니스의 「맵 탐색」 화면을 띄워 두세요."]),
        ("auto-pick-closes", "gather:layer:rare", ["채집 자리 56곳]", "auto=[ready|멈춰 있어요|이그니스 · 22곳을 돌아요|시작하기:True|cancel=False]"]),      // 고른 것을 바꾸면 확인은 닫힘 · 흰 빛 재료는 지도에만 보이고 캐지는 않는다
        ("auto-ore-not-counted", "gather:layer:refined", ["채집 자리 72곳]", "auto=[ready|멈춰 있어요|이그니스 · 22곳을 돌아요|"]),      // 광석도 지도에만 보이고 캐지는 않는다
        ("auto-ore-off", "gather:layer:refined", ["채집 자리 56곳]"]),
        ("auto-confirm-again", "gather:auto", ["auto=[confirm|"]),
        ("auto-cancel", "gather:auto-cancel", ["auto=[ready|", "cancel=False]"]),
        ("auto-area", "gather:area:0", ["auto=[ready|멈춰 있어요|이그니스 ", "곳을 돌아요|시작하기:True"]),
        ("auto-whole", "gather:whole", ["auto=[ready|멈춰 있어요|이그니스 · 22곳을 돌아요|"]),
        ("auto-start", "gather:auto", ["auto=[confirm|"]),
        ("auto-running", "wait:running", ["auto=[running|캐는 중|재료를 캐는 중이에요|멈추기:True|cancel=False]", "autoSub=[재료가 (31, 78) 칸에 보여요"]),
        ("auto-dungeon-band", "page:dungeon", ["button=멈추기", "pill=재료 캐는 중", "title=재료를 캐는 중이에요"]),
        ("auto-done", "wait:done", ["auto=[done|끝났어요|두두베리 4개 캤어요|시작하기:True|cancel=False]", "autoSub=[들른 자리 3곳 · 빈 자리 1곳]"]),
        ("auto-dungeon-after", "page:dungeon", ["button=시작하기", "pill=멈춰 있어요"]),
        ("auto-pick-clears", "gather:layer:rare", ["auto=[ready|멈춰 있어요|이그니스 · 22곳을 돌아요|"]),                                 // 고른 것을 바꾸면 지난 결과는 접힘
        ("auto-none", "gather:layer:epic", ["auto=[none|멈춰 있어요|캘 자리가 없어요|시작하기:False|cancel=False]"]),
        ("auto-back", "gather:layer:epic", ["auto=[ready|", "mode=[one:True|-] chain=False/"]),
        // 이어서 돌기: 나라마다 재료를 켜고 끄고 → 확인 → 도는 중(고르는 칸 잠김) → 결과 → 멈추기
        ("route-mode", "gather:mode:route", ["auto=[ready|멈춰 있어요|세 나라 · 36곳을 이어서 돌아요|시작하기:True|cancel=False]", "autoSub=[7분쯤 걸려요 (나라 옮기는 시간은 빼고) — 새알 12곳", "mode=[route:True|11:legendary,12:legendary,13:legendary] chain=True/11:legendary;12:legendary;13:legendary."]),
        ("route-pick", "gather:route:12:epic", ["|세 나라 · 58곳을 이어서 돌아요|", "chain=True/11:legendary;12:epic,legendary;13:legendary."]),
        ("route-drop", "gather:route:11:legendary", ["|두 나라 · 46곳을 이어서 돌아요|", "mode=[route:True|12:epic,12:legendary,13:legendary]"]),
        ("route-one", "gather:route:13:legendary", ["|바위의 나라 · 34곳을 돌아요|"]),
        ("route-drop-epic", "gather:route:12:epic", ["|바위의 나라 · 12곳을 돌아요|"]),
        ("route-none", "gather:route:12:legendary", ["auto=[none|멈춰 있어요|캘 재료를 골라 주세요|시작하기:False|cancel=False]", "chain=True/."]),
        ("route-pick-one", "gather:route:12:legendary", ["|바위의 나라 · 12곳을 돌아요|시작하기:True"]),
        ("route-pick-two", "gather:route:13:epic", ["|두 나라 · 34곳을 이어서 돌아요|"]),
        ("route-confirm", "gather:auto", ["auto=[confirm|확인|정말 시작할까요?|채집 시작:True|cancel=True]", "autoSub=[게임에서 「맵 탐색」 화면을 띄워 두세요."]),
        ("route-map-keeps", "gather:kingdom:11", ["auto=[confirm|"]),                                                                     // 지도에서 다른 나라를 봐도 묻던 것은 그대로
        ("route-pick-closes", "gather:route:13:rare", ["auto=[ready|멈춰 있어요|두 나라 · 68곳을 이어서 돌아요|"]),                                      // 고른 것을 바꾸면 확인은 닫힘
        ("route-unpick", "gather:route:13:rare", ["|두 나라 · 34곳을 이어서 돌아요|"]),
        ("route-confirm-again", "gather:auto", ["auto=[confirm|"]),
        ("route-running", "wait:running", ["auto=[running|캐는 중|안개의 나라 · 2 / 2|멈추기:True|cancel=False]", "autoSub=[재료가 (31, 78) 칸에 보여요", "mode=[route:False|"]),
        ("route-dungeon-band", "page:dungeon", ["button=멈추기", "pill=재료 캐는 중"]),
        ("route-done", "wait:done", ["auto=[done|끝났어요|오아시스의 별 3개 · 꽃잎어 2개 캤어요|시작하기:True|cancel=False]", "autoSub=[바위 12/12곳 · 안개 22/22곳]", "mode=[route:True|"]),
        ("route-again", "gather:auto", ["auto=[confirm|"]),
        ("route-running-again", "wait:running", ["auto=[running|"]),
        ("route-stop", "gather:auto", ["auto=[stopping|멈추는 중|멈추는 중이에요|멈추기:False|cancel=False]"]),
        ("route-stopped", "wait:done", ["auto=[done|멈춰 있어요|멈췄어요 · 오아시스의 별 3개 · 꽃잎어 2개|시작하기:True|cancel=False]", "autoSub=[바위 12/12곳 · 안개 1/22곳]"]),
        ("route-back", "gather:mode:one", ["auto=[ready|멈춰 있어요|숲의 나라 · ", "mode=[one:True|-] chain=False/12:legendary;13:epic."]),
    ];

    /// <summary>가짜 채집 한 판 (창 없는 점검 · 그림): 두 줄을 적고, wait 가 풀리면 두두베리 네 개를 캔 것으로 끝낸다.</summary>
    public static Gather.GatherRun Dig(Gather.GatherRequest r, Action wait)
    {
        r.Say("두두베리 (31, 77) 자리로 가요");
        r.Say("  재료가 (31, 78) 칸에 보여요 (화면 421,804 · 파란 빛 28칸 · 이어진 15칸)");
        wait();
        var spot = r.Spots[0];
        var result = new Gather.GatherResult(Gather.GatherEnd.Done, "", [new Gather.GatherGot(spot, "두두베리", 2), new Gather.GatherGot(spot, "두두베리", 2)], 3, 1);
        r.Say(Gather.GatherAutoViews.EndLine(result));
        return new Gather.GatherRun(Gather.GatherStart.Ran, result);
    }

    /// <summary>그림에 적은 글(「by-hand」 · 「by-lost」)에서 <see cref="Travel"/> 의 how.</summary>
    public static string How(string shot) => shot.Contains("by-hand", StringComparison.Ordinal) ? "hand" : shot.Contains("by-lost", StringComparison.Ordinal) ? "lost" : "";

    /// <summary>
    /// 가짜로 이어서 돌기 (창 없는 점검 · 그림): 나라마다 한 줄씩 적고 하나씩 캔다. 두 번째 나라에서 wait 를 기다린다 (하나뿐이면 첫 나라에서).
    /// </summary>
    /// <param name="how">빈칸 = 스스로 옮긴다 · hand = 두 번째 나라를 손으로 옮기기를 기다리는 모습에서 멈춰 있는다 · lost = 두 번째 나라로 못 간다.</param>
    public static Gather.GatherTripRun Travel(Gather.GatherRequest r, IReadOnlyList<Gather.GatherStop> stops, Action wait, string how = "")
    {
        var legs = new List<Gather.GatherLeg>();
        Gather.GatherTripRun End(Gather.TripEnd end, string why)
        {
            legs.AddRange(stops.Skip(legs.Count).Select(s => new Gather.GatherLeg(s.Kingdom, s.Spots.Count, [], "")).ToList());
            var run = new Gather.GatherTripRun(end, legs, why);
            r.Say(Gather.GatherAutoViews.EndLine(run));
            return run;
        }
        for (int n = 0; n < stops.Count; n++)
        {
            var (kingdom, spot) = (stops[n].Kingdom, stops[n].Spots[0]);
            string name = GatherNames.Kingdom(kingdom).Full;
            bool here = n == Math.Min(1, stops.Count - 1);
            if (here && how == "lost") return End(Gather.TripEnd.Lost, $"3분 동안 {name}로 안 옮겨져서 멈춰요");
            r.OnStep?.Invoke(new Gather.GatherTripStep(n + 1, stops.Count, kingdom, here && how == "hand" ? r.Clock.Now.AddSeconds(160) : null));
            r.Say(here && how == "hand" ? $"{name}로 옮겨 주세요 — 옮기면 저절로 이어서 해요" : $"{GatherNames.Item(spot.Item)} (31, 77) 자리로 가요");
            if (here && how != "hand") r.Say("  재료가 (31, 78) 칸에 보여요 (화면 421,804 · 보랏빛 28칸 · 이어진 15칸)");
            if (here) wait();
            bool stop = r.StopRequested();
            legs.Add(new Gather.GatherLeg(kingdom, stops[n].Spots.Count, [new Gather.GatherRun(Gather.GatherStart.Ran, new Gather.GatherResult(stop ? Gather.GatherEnd.Stopped : Gather.GatherEnd.Done, "",
                [new Gather.GatherGot(spot, GatherNames.Item(spot.Item), 3 - n)], stop ? 1 : stops[n].Spots.Count, 0))], ""));
            if (stop) return End(Gather.TripEnd.Stopped, "");
        }
        return End(Gather.TripEnd.Done, "");
    }

    /// <summary><see cref="Script"/> 의 「site:…」 이면 가짜 사이트를 그렇게 하고 true.</summary>
    public bool Become(string press)
    {
        if (!press.StartsWith("site:", StringComparison.Ordinal)) return false;
        Down = press == "site:down";
        Hold?.TrySetResult();
        Hold = null;
        return true;
    }

    /// <summary>받아 간 것들.</summary>
    public List<string> Asked { get; } = [];

    public async Task<GatherReply> GetAsync(Uri from, string? tag, int maxBytes, CancellationToken ct)
    {
        Asked.Add(Path.GetFileName(from.AbsolutePath) + (tag is null ? "" : " " + tag));
        if (Hold is { } hold) await hold.Task;
        if (Down) throw new HttpRequestException("시험: 사이트가 안 돼요");
        if (from != GatherMap.Data) return new GatherReply(Icon(from), null);
        return tag == "\"demo\"" ? new GatherReply(null, tag) : new GatherReply(Data(), "\"demo\"");
    }

    /// <summary>이름마다 색이 다른 동그라미.</summary>
    private static byte[] Icon(Uri from)
    {
        const int Side = 48;
        int seed = from.AbsolutePath.Sum(c => c);
        byte[] color = [(byte)(110 + seed * 37 % 130), (byte)(110 + seed * 53 % 130), (byte)(110 + seed * 71 % 130)], back = [0x2A, 0x2A, 0x2F];
        var rgb = new byte[Side * Side * 3];
        for (int i = 0; i < Side * Side; i++)
        {
            double x = i % Side - 23.5, y = i / Side - 23.5;
            (x * x + y * y < 20 * 20 ? color : back).CopyTo(rgb, i * 3);
        }
        return new Picture(Side, Side, rgb).ToPng();
    }

    /// <summary>사이트와 같은 꼴의 자료.</summary>
    public static byte[] Data()
    {
        var maps = Kingdoms.Select((k, n) =>
        {
            int w = 150 - n * 8, h = 96 + n * 9, areas = 9 + n % 3;
            // 구역: 흩어 둔 점 가운데 가장 가까운 것 · 둘레는 바다 밖(빈칸)
            var seeds = Enumerable.Range(0, areas).Select(a => (X: w * (0.2 + 0.6 * Noise(n, a, 1)), Y: h * (0.2 + 0.6 * Noise(n, a, 2)))).ToArray();
            int Area(int x, int y)
            {
                double ex = (x - w / 2.0) / (w / 2.0), ey = (y - h / 2.0) / (h / 2.0);
                if (ex * ex + ey * ey > 0.86 + 0.12 * Math.Sin(x * 0.21 + n) * Math.Cos(y * 0.17)) return -1;
                return Enumerable.Range(0, areas).MinBy(a => (seeds[a].X - x) * (seeds[a].X - x) + (seeds[a].Y - y) * (seeds[a].Y - y));
            }
            char Ground(int x, int y)
            {
                if (Area(x, y) < 0) return ' ';
                double v = Math.Sin(x * 0.11 + n) + Math.Cos(y * 0.13 - n) + 0.6 * Math.Sin((x + y) * 0.23);
                return v > 1.5 ? 't' : v < -1.7 ? 'w' : v < -1.35 ? 's' : v > 1.15 ? 'h' : '.';
            }
            object Layer(string tier, string name, string icon, int lo, int hi, int daily, int count, object[][] gives)
            {
                var spots = new List<int[]>();
                for (int i = 0; spots.Count < count; i++)
                {
                    int x = (int)(w * Noise(n * 31 + daily, i, 3)), y = (int)(h * Noise(n * 17 + daily, i, 4));
                    if (Area(x, y) is >= 0 and var a && Ground(x, y) != 'w') spots.Add([x, y, 0, -1, a]);
                }
                return new { k = tier, tier, name, icon, lo, hi, daily, gives, s = spots, gz = Runs(w, h, (x, y) => spots.Any(s => Math.Abs(s[0] - x) < 7 && Math.Abs(s[1] - y) < 6) && Area(x, y) >= 0 ? 'g' : '.') };
            }
            var layers = new List<object>();
            if (k.Id >= 14) layers.Add(Layer("gem", "Mine", "home/gem-box.webp", 1260, 2340, 5, 30, [["T1 Gem", 1, 100]]));
            layers.Add(Layer("rare", k.Items[0], $"materials/item_{k.Id}1.png", 210, 390, 20, 34, [[k.Items[0], 4, 70], ["Sweet Potato", 2, 30]]));
            layers.Add(Layer("epic", k.Items[1], $"materials/item_{k.Id}2.png", 503, 936, 10, 22, [[k.Items[1], 2, 100]]));
            layers.Add(Layer("legendary", k.Items[2], $"materials/item_{k.Id}3.png", 2520, 4680, 5, 12, [[k.Items[2], 2, 100]]));
            layers.Add(Layer("refined", "Refined Ore", "materials/item_4.png", 1260, 2340, 4, 16, [["Refined Ore", "110&ndash;130", 100]]));
            return new
            {
                id = k.Id, name = k.Name, w, h,
                ox = 2 + n, oy = 20 - n,
                t = Runs(w, h, Ground),
                a = Numerals[..areas].Select(r => $"{k.Name} {r}"),
                at = Runs(w, h, (x, y) => Area(x, y) is >= 0 and var a ? (char)('A' + a) : '.'),
                L = layers,
            };
        });
        return JsonSerializer.SerializeToUtf8Bytes(new { maps });
    }

    private static string Runs(int w, int h, Func<int, int, char> cell)
    {
        var text = new StringBuilder();
        char last = '\0';
        int count = 0;
        void Flush()
        {
            if (count > 0) text.Append(last);
            if (count > 1) text.Append(count);
        }
        for (int i = 0; i < w * h; i++)
        {
            char ch = cell(i % w, i / w);
            if (ch == last) { count++; continue; }
            Flush();
            (last, count) = (ch, 1);
        }
        Flush();
        return text.ToString();
    }

    /// <summary>늘 같은 0~1 (그림이 돌릴 때마다 안 달라지게).</summary>
    private static double Noise(int a, int b, int c)
    {
        uint v = (uint)(a * 374761393 + b * 668265263 + c * 1274126177);
        v = (v ^ (v >> 13)) * 1274126177;
        return (v ^ (v >> 16)) / (double)uint.MaxValue;
    }
}
