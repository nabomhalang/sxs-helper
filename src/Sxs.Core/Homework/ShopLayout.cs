using Sxs.Core.Screens;
using Sxs.Core.Vision;

namespace Sxs.Core.Homework;

/// <summary>읽을 글자의 색: 밝은 바탕의 진한 글자 · 어두운 알약 안의 흰 글자 · 밝은 바탕의 금색 글자 · 밝은 바탕의 주황 글자.</summary>
public enum ShopInk
{
    Dark,
    Light,
    Gold,
    Orange,
}

/// <summary>창 안에서 읽을 칸 하나: 범위(900 × 1600 화면 기준)와 글자 색.</summary>
public sealed record ShopField(Area Area, ShopInk Ink);

/// <summary>
/// 구매 · 기부 · 임대 창 하나에서 읽는 칸들. 칸 이름은 <see cref="Fields"/> 중 하나 —
/// count = 「n/N」 · reward = 던전 화면의 「수령 횟수: n/2」 · price = 값(숫자만 있는 자리) · free = 「무료」 단추 · luna = 확인 창 글의 「N루나」 · left = 남은 시간.
/// </summary>
public sealed record ShopDialog(string Id, string Name, IReadOnlyDictionary<string, ShopField> Read)
{
    public const string Count = "count";
    public const string Price = "price";
    public const string Free = "free";
    public const string Luna = "luna";
    public const string Left = "left";
    public const string Reward = "reward";

    public static readonly IReadOnlyList<string> Fields = [Count, Price, Free, Luna, Left, Reward];

    public ShopField? Field(string name) => Read.GetValueOrDefault(name);
}

/// <summary>창마다 읽는 자리 (data/shop.toml).</summary>
public sealed class ShopLayouts
{
    public const string FileName = "shop.toml";
    public const int ScreenWidth = 900;
    public const int ScreenHeight = 1600;

    public IReadOnlyList<ShopDialog> Dialogs { get; }

    private ShopLayouts(IReadOnlyList<ShopDialog> dialogs) => Dialogs = dialogs;

    public ShopDialog? Dialog(string id) => Dialogs.FirstOrDefault(d => d.Id == id);

    /// <summary>data 폴더의 shop.toml 을 읽는다. 칸이 이상하면 <see cref="GameDataException"/>.</summary>
    public static ShopLayouts Load(string dataDir)
    {
        var root = TomlNode.Read(Path.Combine(dataDir, FileName), FileName);
        var dialogs = new List<ShopDialog>();
        foreach (var node in root.Tables("dialog", (t, i) => t.TryGetValue("id", out var id) ? $"창 {id}" : $"{i + 1}번째 창"))
        {
            string id = node.Text("id");
            if (dialogs.Any(d => d.Id == id)) throw new GameDataException($"{node.Where}: 창 id 「{id}」 가 두 번 나와요.");
            var read = new Dictionary<string, ShopField>(StringComparer.Ordinal);
            foreach (string key in node.Keys)
            {
                if (key is "id" or "name") continue;
                if (!ShopDialog.Fields.Contains(key)) throw new GameDataException($"{node.Where}: 모르는 칸 「{key}」 ({string.Join(" · ", ShopDialog.Fields)} 중 하나).");
                var field = node.Table(key, key)!;
                var a = field.NeedNumbers("area", 4);
                var area = new Area(a[0], a[1], a[2], a[3]);
                if (area.W <= 0 || area.H <= 0 || area.X < 0 || area.Y < 0 || area.X + area.W > ScreenWidth || area.Y + area.H > ScreenHeight)
                    throw new GameDataException($"{field.Where}: area 가 900 × 1600 화면 밖이에요 ({string.Join(", ", a)}).");
                var ink = field.Text("ink") switch
                {
                    "dark" => ShopInk.Dark,
                    "light" => ShopInk.Light,
                    "gold" => ShopInk.Gold,
                    "orange" => ShopInk.Orange,
                    var other => throw new GameDataException($"{field.Where}: ink 「{other}」 는 dark · light · gold · orange 중 하나여야 해요."),
                };
                read[key] = new ShopField(area, ink);
            }
            if (read.Count == 0) throw new GameDataException($"{node.Where}: 읽을 칸이 하나도 없어요.");
            dialogs.Add(new ShopDialog(id, node.TextOr("name", id), read));
        }
        if (dialogs.Count == 0) throw new GameDataException($"{FileName} 에 창이 하나도 없어요.");
        return new ShopLayouts(dialogs);
    }

    /// <summary>
    /// 글자 읽기에 넘길 회색 그림 (검은 글자 · 흰 바탕). 범위 그대로 — 키우기 · 여백은 글자 읽는 쪽이 한다.
    /// Dark: 색이 없고 진할수록 검게 (70 이하 = 검정 · 170 이상 = 흰색).
    /// Light: 색이 없고 밝을수록 검게 (235 이상 = 검정 · 150 이하 = 흰색) — 어두운 알약 안의 흰 숫자.
    /// Gold: 노란 기운(빨강 · 초록이 파랑보다 60 넘게 큼)이 있는 중간 밝기(110 ~ 205) 점만 검게 — 남은 시간 · 확인 창의 루나 글자.
    ///       더 밝은 노랑(단추 바탕 230 쯤)은 흰색.
    /// Orange: 빨강이 초록보다 60 넘게, 초록이 파랑보다 30 넘게 큰 점(빨강 150 이상)만 검게 — 확인 창의 「N루나」 (226, 127, 63 쯤).
    /// </summary>
    public static byte[] Gray(Picture frame, Area area, ShopInk ink)
    {
        var gray = new byte[area.W * area.H];
        for (int y = 0; y < area.H; y++)
            for (int x = 0; x < area.W; x++)
            {
                int sx = area.X + x, sy = area.Y + y;
                byte value = 255;
                if (sx < frame.Width && sy < frame.Height)
                {
                    int o = (sy * frame.Width + sx) * 3;
                    int r = frame.Rgb[o], g = frame.Rgb[o + 1], b = frame.Rgb[o + 2];
                    int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
                    value = ink switch
                    {
                        ShopInk.Dark => max - min > 40 ? (byte)255 : Ramp(max, 70, 170),
                        ShopInk.Light => max - min > 40 ? (byte)255 : (byte)(255 - Ramp(min, 150, 235)),
                        ShopInk.Gold => Math.Min(r, g) - b > 60 && max is >= 110 and <= 205 ? (byte)0 : (byte)255,
                        _ => r - g > 60 && g - b > 30 && r >= 150 ? (byte)0 : (byte)255,
                    };
                }
                gray[y * area.W + x] = value;
            }
        return gray;
    }

    /// <summary>v ≤ low → 0 · v ≥ high → 255 · 사이는 고르게.</summary>
    private static byte Ramp(int v, int low, int high) => v <= low ? (byte)0 : v >= high ? (byte)255 : (byte)((v - low) * 255 / (high - low));
}
