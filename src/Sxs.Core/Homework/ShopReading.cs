using Sxs.Core.Vision;

namespace Sxs.Core.Homework;

/// <summary>창 안 한 칸을 글자로 읽는 것 (Windows 글자 읽기 · 시험에서는 지어낸 것).</summary>
public interface IShopTextReader
{
    /// <summary>못 쓰는 까닭 (빈칸 = 쓸 수 있음).</summary>
    string Problem { get; }

    /// <summary>그 범위를 몇 가지(배율)로 읽은 글자들. 못 읽은 것은 빈칸.</summary>
    IReadOnlyList<string> Read(Picture frame, ShopField field);
}

/// <summary>
/// 창 하나에서 읽은 값들. 못 읽었거나 그 창에 없는 칸은 null.
/// Price 는 값 알약(「구매 150」)이나 「무료 기부」(0) — 둘 다 읽히면(어긋남) null.
/// </summary>
public sealed record ShopRead(ShopCount? Count, int? Price, int? Luna, TimeSpan? Left, int? Reward = null)
{
    /// <summary>한 줄로 (못 읽은 칸은 「?」 · 그 창에 없는 칸은 안 적음).</summary>
    public string Describe(ShopDialog dialog)
    {
        var parts = new List<string>();
        void Add(string name, string? value, params string[] fields)
        {
            if (fields.Any(f => dialog.Field(f) is not null)) parts.Add($"{name}={value ?? "?"}");
        }
        Add("count", Count?.ToString(), ShopDialog.Count);
        Add("price", Price?.ToString(System.Globalization.CultureInfo.InvariantCulture), ShopDialog.Price, ShopDialog.Free);
        Add("luna", Luna?.ToString(System.Globalization.CultureInfo.InvariantCulture), ShopDialog.Luna);
        Add("left", Left is { } left ? $"{left.Days}d{left.Hours:00}:{left.Minutes:00}:{left.Seconds:00}" : null, ShopDialog.Left);
        Add("reward", Reward?.ToString(System.Globalization.CultureInfo.InvariantCulture), ShopDialog.Reward);
        return string.Join(" ", parts);
    }
}

/// <summary>
/// 창 하나를 읽는다: 칸마다 몇 가지로 읽어서 <see cref="ShopText"/> 로 숫자로 바꾸고, <see cref="ShopText.Agree{T}"/> 로 맞춰 본다
/// (둘 이상 같은 값으로 읽혀야 그 값). 사는 쪽은 null 인 칸이 하나라도 있으면 그 창을 「취소」 한다.
/// </summary>
public static class ShopReading
{
    public static ShopRead Read(Picture frame, ShopDialog dialog, IShopTextReader reader)
    {
        IReadOnlyList<string> Texts(string name) => dialog.Field(name) is { } field ? reader.Read(frame, field) : [];

        var count = ShopText.Agree(Texts(ShopDialog.Count).Select(ShopText.Count));
        int? price = ShopText.Agree(Texts(ShopDialog.Price).Select(ShopText.Amount));
        if (dialog.Field(ShopDialog.Free) is not null)
        {
            // 「무료 기부」 단추에는 알약이 없다 — 알약 값과 「무료」 가 둘 다 읽히면 어긋난 것
            bool free = ShopText.Agree(Texts(ShopDialog.Free).Select(t => ShopText.Free(t) ? (bool?)true : null)) == true;
            price = (price, free) switch
            {
                (null, true) => 0,
                (not null, true) => null,
                _ => price,
            };
        }
        var luna = ShopText.Agree(Texts(ShopDialog.Luna).Select(ShopText.Luna));
        var left = ShopText.Agree(Texts(ShopDialog.Left).Select(ShopText.Left));
        var reward = ShopText.Agree(Texts(ShopDialog.Reward).Select(ShopText.Reward));
        return new ShopRead(count, price, luna, left, reward);
    }
}
