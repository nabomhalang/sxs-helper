using Sxs.Core.Homework;
using Sxs.Core.People;
using Sxs.Core.Run;
using Sxs.Core.Vision;

namespace Sxs.Windows;

/// <summary>
/// 수락 화면의 이름 줄을 글자로 읽는다. PowerShell 판의 Read-NameTexts 앞 절반:
/// 한 사람 이름을 그림 다섯 가지(방식 · 배율)로 읽어, 읽힌 것만 차례대로 돌려준다.
/// </summary>
public sealed class WindowsNameTextReader(WindowsOcr ocr) : INameTextReader
{
    public string Problem => ocr.Problem;

    public IReadOnlyList<string> Read(Picture frame, Area band) =>
        ocr.Ready ? [.. ReadEach(frame, band).Where(text => text.Length > 0)] : [];

    /// <summary>다섯 가지로 읽은 글자를 하나도 빼지 않고 (못 읽은 것은 빈칸) — 맞춰 볼 때도 쓴다.</summary>
    public IReadOnlyList<string> ReadEach(Picture frame, Area band)
    {
        var all = new List<string>();
        foreach (var (mode, scale) in OcrPictures.NameTries)
        {
            using var image = OcrPictures.NameImage(frame, band, mode, scale);
            all.Add(ocr.ReadText(image).Trim());
        }
        return all;
    }
}

/// <summary>
/// 보상 수령 확인 창을 글자로 알아본다 (<see cref="ClaimRules"/> 에 Windows 글자 읽기를 붙인 것). PowerShell 판의 Find-ClaimConfirm.
/// </summary>
public sealed class WindowsClaimConfirmFinder(WindowsOcr ocr) : IClaimConfirmFinder
{
    public ClaimConfirm? Find(Picture frame)
    {
        if (!ocr.Ready) return null;
        using var whole = OcrPictures.ToBitmap(frame);
        return ClaimRules.Find(frame, scale =>
        {
            using var image = OcrPictures.ClaimImage(whole, scale);
            return ocr.ReadLines(image);
        });
    }
}

/// <summary>구매 · 기부 · 임대 창의 한 칸을 배율 셋(3 · 2 · 4)으로 읽는다 — 맞춰 보는 것은 <see cref="ShopReading"/>.</summary>
public sealed class WindowsShopTextReader(WindowsOcr ocr) : IShopTextReader
{
    public static readonly IReadOnlyList<int> Scales = [3, 2, 4];

    public string Problem => ocr.Problem;

    public IReadOnlyList<string> Read(Picture frame, ShopField field)
    {
        if (!ocr.Ready) return [];
        var all = new List<string>();
        foreach (int scale in Scales)
        {
            using var image = OcrPictures.ShopImage(frame, field, scale);
            all.Add(ocr.ReadText(image).Trim());
        }
        return all;
    }
}
