using Sxs.Core.Vision;

namespace Sxs.Core.Gather;

/// <summary>재료의 그림을 찾은 것: 그림 가운데 (X, Y) · 재료인 점 중 색이 맞은 몫 (0 ~ 1).</summary>
public readonly record struct SpriteHit(int X, int Y, double Share)
{
    /// <summary>기본 기준(<see cref="NodeSprite.MinShare"/>)을 넘었나 — 재료마다 기준이 다를 수 있으니 찾을 때는 <see cref="NodeSprite.Need"/> 를 쓴다.</summary>
    public bool IsMatch => Share >= NodeSprite.MinShare;
}

/// <summary>
/// 재료의 그림 한 장 — 월드 화면에 그려지는 그대로 (실제 화면에서 잘라 낸 것).
/// 재료가 아닌 점(바닥 · 둘레의 빛)은 자홍색 (255, 0, 255) 으로 비워 두고, 그 점은 보지 않는다.
///
/// 빛만으로는 재료를 못 가른다: 감자와 벼는 둘 다 흰 빛이 돌고 (12-19 실제 게임에서 벼를 캤다),
/// 정제 광석 자리 둘레에는 ⚡ 를 쓰는 모래 더미가 널려 있다. 그래서 **그 재료의 그림이 맞을 때만** 누른다.
/// 월드 화면은 늘 같은 크기로 그려져서(한 칸 128점) 그림을 그대로 대 보면 된다.
/// </summary>
public sealed class NodeSprite
{
    /// <summary>한 점의 색이 맞는다고 치는 차이 (빨강 · 초록 · 파랑 저마다). 재료마다 다르게 둘 수 있다 (<see cref="Tolerances"/>).</summary>
    public const int Tolerance = 36;

    /// <summary>
    /// 둘레의 바닥과 색이 비슷한 재료는 색을 더 좁게 본다 (그림 파일 이름 → 차이).
    /// 아쿠아 댄서(초록 풀): 12-20 안개의 나라 93자리의 화면을 통째로 훑으니 36 으로는 풀밭 · 덤불이 0.85 까지 걸렸다 (진짜는 땅 위 0.95 ~ 1.00 · 물속 0.85 ~ 0.92).
    /// 22 로 좁히면 진짜가 0.81 넘고(물속 포함) 그 밖은 0.56 을 못 넘는다.
    /// </summary>
    private static readonly Dictionary<string, int> Tolerances = new(StringComparer.OrdinalIgnoreCase) { ["aqua-dancer"] = 22 };

    /// <summary>그 그림에 쓰는 색 차이.</summary>
    public static int ToleranceOf(string name) => Tolerances.GetValueOrDefault(name, Tolerance);

    /// <summary>재료인 점 중 이만큼 넘게 맞아야 그 재료다 (캐릭터 · 알림에 조금 가려져도 되게 다 맞기를 바라지 않는다). 재료마다 다르게 둘 수 있다 (<see cref="Shares"/>).</summary>
    public const double MinShare = 0.72;

    /// <summary>
    /// 기준을 따로 둔 재료 (그림 파일 이름 → 몫).
    /// 문어: 바위 기둥 뒤 · 물결 밑에 반쯤 가려진 채로 떠 있다 (12-22 실제 게임: 바위에 다리가 가려진 문어를 「그림과 가장 비슷한 곳 69% · 기준 72%」 로 지나쳤다).
    /// 머리만 딴 그림으로도 그날 두 장면이 0.93 · 0.64 (보랏빛 반짝임이 머리 위를 지나간 장면) — 문어가 없는 안개의 나라 화면 280장(12-20 둘러보기)에서는 0.49 를 못 넘었다.
    /// </summary>
    private static readonly Dictionary<string, double> Shares = new(StringComparer.OrdinalIgnoreCase) { ["octopus"] = 0.6 };

    /// <summary>그 그림이 맞았다고 치는 몫.</summary>
    public static double MinShareOf(string name) => Shares.GetValueOrDefault(name, MinShare);

    /// <summary>이 그림이 맞았다고 치는 몫 (<see cref="MinShareOf"/>).</summary>
    public double Need => MinShareOf(Name);

    /// <summary>칸 가운데를 잘못 짚은 만큼 옮겨 가며 본다.</summary>
    public const int Reach = 28;

    /// <summary>
    /// 이미 찾은 재료가 아직 그 자리에 있는지 다시 볼 때의 기준 — 누른 칸에는 흰 덮개가 덮이고 (실제 화면 0.77),
    /// 캐릭터가 다가서면 반쯤 가린다.
    /// </summary>
    public const double StillShare = 0.5;

    /// <summary>
    /// 빛으로 찾고 그림으로는 그 빛이 이 재료인지만 맞춰 보는 재료 (지도 자료의 영어 이름). 그림만으로는 찾지 않는다.
    /// 갑각밤(바위의 나라 · 영웅 등급): 12-22 실제 게임에서 갑각밤 자리 옆에 같은 파란 빛이 도는 사막 장미(「로즈로즈」 — 지도 자료에 없는 재료)를 캤다.
    /// 갑각밤 네 곳(12-21 · 12-22 실제 판 · 12-20 둘러보기 둘)에서 딴 그림: 셋으로 만든 그림이 남은 하나에 0.96 ~ 1.00 · 파란 빛이 돈 장미에는 0.34.
    /// 다만 바위의 나라 화면 313장을 통째로 훑으면 갈색 바위 · 절벽에도 0.83 까지 걸려서 그림만으로는 못 찾는다 → 빛이 보인 곳에서만 맞춰 본다.
    /// </summary>
    public static readonly IReadOnlySet<string> LightCheck = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Chestnut" };

    /// <summary>빛이 이 재료인지 맞춰 볼 때 넘어야 하는 몫 (<see cref="LightCheck"/>).</summary>
    public const double CheckShare = 0.75;

    /// <summary>이 그림은 빛을 맞춰 보는 데만 쓰나 (<see cref="LightCheck"/>).</summary>
    public bool ChecksLight => LightCheck.Any(item => string.Equals(FileName(item), Name, StringComparison.OrdinalIgnoreCase));

    /// <summary>빛의 가운데에서 이 그림이 맞는 몫 — 재료는 빛의 가운데보다 조금 아래에 앉는다 (실제 화면 18 ~ 21점).</summary>
    public SpriteHit Confirm(Picture frame, int ringX, int ringY) => Probe(frame, ringX, ringY + 18, 24);

    /// <summary>
    /// 그림을 실제 화면에 대 본 재료 (지도 자료의 영어 이름). **여기 있는 것만 창이 그림으로 찾아 캔다.**
    /// 감자: 손 녹화 · 실제로 돈 판 · 둘러본 판의 월드 화면 239장을 통째로 훑어 진짜 감자 13곳은 다 1.00 (누른 칸의 덮개 아래 0.77),
    /// 그 밖에 가장 높게 걸린 것이 0.53 (큰 버섯의 갓) · 벼는 0.3 도 안 됐다. 12-20 에 실제로 캤다.
    /// 선인장 열매(바위의 나라): 12-20 둘러본 화면 123장에서 진짜 30곳은 다 1.00 · 그 밖은 0.59 를 못 넘었다 — **실제로 캐 보지는 못했다.**
    /// 아쿠아 댄서(안개의 나라): 12-20 둘러본 93자리의 화면에서 진짜 48곳이 0.81 넘고(땅 위 0.88 ~ 1.00 · 물속 0.81 ~ 0.88) 그 밖은 0.53 을 못 넘었다
    /// (색을 좁게 봐서 — <see cref="Tolerances"/>). 물속 깊이 잠긴 한 곳은 0.56 이라 놓친다 — **실제로 캐 보지는 못했다.**
    /// 문어(안개의 나라 · 가장 귀한 등급): 둘레의 보랏빛이 흐려서 빛으로는 못 알아본다 (12-21 실제 게임에서 문어 두 마리를 「재료가 안 보여요」 로 지나쳤다).
    /// 그날 남은 화면 세 장(두 마리)에서 딴 그림의 **머리 쪽만** 쓴다 (12-22: 다리 · 물결 줄은 바위 기둥에 가려져서 69% 로 지나쳤다 — 머리만 보면 0.93).
    /// 그 세 장 1.00 · 12-20 에 받은 다른 자리의 문어 화면(크기를 줄인 것) 0.90 · 12-22 02:36 실제 게임에서 그림으로 찾아 눌렀다 (그때는 다리까지 본 그림 · 92%).
    /// 문어가 없던 안개의 나라 화면 280장(12-20 둘러보기)에서는 0.49 를 못 넘어 기준을 0.6 으로 둔다 (<see cref="Shares"/>).
    /// (숲 · 바위의 주황 덩어리에는 0.84 까지 걸린다 — 문어 자리는 안개의 나라에만 있어서 거기서는 이 그림을 안 쓴다.)
    /// 새알(숲의 나라 · 가장 귀한 등급): 둥지 둘레의 보랏빛은 둥근 고리가 아니라 가로 · 세로로 뻗는 네 갈래 반짝임이라 빛으로는 못 알아본다
    /// (12-22 실제 게임에서 자리 옆의 둥지를 「재료가 안 보여요」 로 세 번 지나쳤다 — 고리로 보면 보라 2 ~ 4칸 · 알을 「파란 빛」 으로 읽은 장면도 있다).
    /// 그날 두 장면의 같은 둥지에서 둥지 · 알 · 테두리만 딴 그림: 한 장만으로 만든 그림이 다른 한 장에 0.94 · 0.96 · 12-20 둘러보기의 다른 둥지(꽃에 반쯤 가림) 0.84 ·
    /// 둥지가 없는 숲의 나라 화면에서는 0.61 을 못 넘었다 (바위의 나라 모래 0.67 — 새알 자리는 숲에만) — **그림으로 캐 보지는 못했다.**
    /// 오아시스 별(바위의 나라 · 가장 귀한 등급): 보랏빛으로 찾은 적은 있다 (12-22 02:44 · 27칸) — 그런데 받은 화면에서는 이어진 칸이 5 라 기준(6)에 모자란다.
    /// 12-20 에 받은 화면(크기를 줄인 것) 한 장의 꽃만 딴 그림 (위에 겹친 이름 글자 줄은 뺐다): 줄이는 방식 · 반 점 어긋남 · 흐림을 바꿔도 0.98 넘고,
    /// 공허의 틈 · 모래 · 다른 나라를 다 합친 실제 화면 1,500장 남짓에서는 0.41 을 못 넘었다 — **실제 창 화면에서 맞춰 본 적은 없다.**
    /// 한 장뿐이라 꽃 둘레의 연보라 빛(번지는 빛 · 가로 반짝임)이 그림의 절반 남짓에 섞여 있다 — 빛이 다르게 도는 장면에서는 덜 맞을 수 있다 (그때는 보랏빛으로).
    /// 가장 귀한 등급은 그림이 안 맞으면 보랏빛으로도 한 번 더 본다 (GatherRunner.See).
    /// 정제 광석과 다른 나라의 재료는 아직 화면에서 본 적이 없어서 그림이 없다.
    /// </summary>
    public static readonly IReadOnlySet<string> Verified = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Potato", "Prickle Pear", "Aqua Dancer", "Octopus", "Bird Egg", "Oasis Star" };

    /// <summary>이 재료를 그림으로 찾을 수 있나.</summary>
    public static bool Knows(string item) => Verified.Contains(item);

    private const byte KeyR = 255, KeyG = 0, KeyB = 255;

    private readonly int[] _dx, _dy;
    private readonly byte[] _r, _g, _b;
    private readonly int[] _coarse;
    private readonly int _tolerance;

    public string Name { get; }
    public int Width { get; }
    public int Height { get; }

    /// <summary>재료인 점의 수.</summary>
    public int Points => _dx.Length;

    public NodeSprite(string name, Picture image)
    {
        Name = name;
        _tolerance = ToleranceOf(name);
        Width = image.Width;
        Height = image.Height;
        var dx = new List<int>();
        var dy = new List<int>();
        var r = new List<byte>();
        var g = new List<byte>();
        var b = new List<byte>();
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
            {
                int o = (y * image.Width + x) * 3;
                if (image.Rgb[o] == KeyR && image.Rgb[o + 1] == KeyG && image.Rgb[o + 2] == KeyB) continue;
                dx.Add(x - image.Width / 2);
                dy.Add(y - image.Height / 2);
                r.Add(image.Rgb[o]);
                g.Add(image.Rgb[o + 1]);
                b.Add(image.Rgb[o + 2]);
            }
        if (dx.Count < 200) throw new ArgumentException($"재료 그림 {name}: 재료인 점이 너무 적어요 ({dx.Count}).");
        (_dx, _dy, _r, _g, _b) = ([.. dx], [.. dy], [.. r], [.. g], [.. b]);
        // 거칠게 볼 때 쓰는 점 (일곱 점마다 하나)
        _coarse = [.. Enumerable.Range(0, _dx.Length).Where(i => i % 7 == 0)];
    }

    /// <summary>(cx, cy) 둘레에서 이 그림이 가장 잘 맞는 자리. 화면 밖에 걸리면 빈 값.</summary>
    public SpriteHit Probe(Picture frame, int cx, int cy, int reach = Reach)
    {
        int halfW = Width / 2 + 1, halfH = Height / 2 + 1;
        if (cx - reach - halfW < 0 || cy - reach - halfH < 0 || cx + reach + halfW >= frame.Width || cy + reach + halfH >= frame.Height) return default;

        // 1) 두 점 간격으로 거칠게 — 가장 나은 몇 곳만 남긴다
        Span<(int Score, int X, int Y)> top = stackalloc (int, int, int)[4];
        for (int oy = -reach; oy <= reach; oy += 2)
            for (int ox = -reach; ox <= reach; ox += 2)
            {
                int score = Count(frame, cx + ox, cy + oy, _coarse);
                for (int i = 0; i < top.Length; i++)
                {
                    if (score <= top[i].Score) continue;
                    for (int j = top.Length - 1; j > i; j--) top[j] = top[j - 1];
                    top[i] = (score, cx + ox, cy + oy);
                    break;
                }
            }

        // 2) 남은 곳의 둘레 한 점까지 모든 점으로
        var best = default(SpriteHit);
        foreach (var (score, x0, y0) in top)
        {
            if (score == 0) continue;
            for (int oy = -1; oy <= 1; oy++)
                for (int ox = -1; ox <= 1; ox++)
                {
                    double share = Count(frame, x0 + ox, y0 + oy, null) / (double)_dx.Length;
                    if (share > best.Share) best = new SpriteHit(x0 + ox, y0 + oy, share);
                }
        }
        return best;
    }

    private int Count(Picture frame, int x0, int y0, int[]? only)
    {
        int hit = 0, n = only?.Length ?? _dx.Length, t = _tolerance;
        byte[] rgb = frame.Rgb;
        for (int k = 0; k < n; k++)
        {
            int i = only is null ? k : only[k];
            int o = ((y0 + _dy[i]) * frame.Width + x0 + _dx[i]) * 3;
            if (Math.Abs(rgb[o] - _r[i]) <= t && Math.Abs(rgb[o + 1] - _g[i]) <= t && Math.Abs(rgb[o + 2] - _b[i]) <= t) hit++;
        }
        return hit;
    }

    /// <summary>재료 이름(자료의 영어 이름)으로 그림 파일 이름을: "Bird Egg" → "bird-egg".</summary>
    public static string FileName(string item) =>
        new string([.. item.Trim().ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-')]).Trim('-');

    /// <summary>자료 폴더(data)의 재료 그림 (gather/nodes/*.png). 못 읽으면 빈 것과 까닭.</summary>
    public static (IReadOnlyDictionary<string, NodeSprite> Sprites, string Problem) Load(string dataDir)
    {
        try
        {
            return (LoadAll(Path.Combine(dataDir, "gather", "nodes")), "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            return (None, e.Message);
        }
    }

    public static readonly IReadOnlyDictionary<string, NodeSprite> None = new Dictionary<string, NodeSprite>();

    /// <summary>이 재료의 그림 (없으면 null).</summary>
    public static NodeSprite? Of(IReadOnlyDictionary<string, NodeSprite> sprites, string item) => sprites.GetValueOrDefault(FileName(item));

    /// <summary>폴더의 재료 그림을 모두 읽는다 (파일 이름 = 재료 이름). 폴더가 없으면 빈 것.</summary>
    public static IReadOnlyDictionary<string, NodeSprite> LoadAll(string dir)
    {
        var all = new Dictionary<string, NodeSprite>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(dir)) return all;
        foreach (string file in Directory.GetFiles(dir, "*.png").OrderBy(f => f, StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(file);
            all[name] = new NodeSprite(name, Picture.Load(file));
        }
        return all;
    }
}
