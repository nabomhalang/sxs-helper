using System.Globalization;
using System.IO.Compression;
using Sxs.Core.Vision;

namespace Sxs.Core.Gather;

/// <summary>
/// 자동 채집이 헷갈린 장면을 이 PC 에 남긴다 — 빈 자리로 본 화면 · 재료로 본 화면 · 닿았는데 못 읽은 화면 · 멈춘 화면.
/// 왜 못 캤는지는 그 순간의 화면이 있어야 알 수 있다 (12-19: 「&lt;」 가 왜 안 먹었는지 · 정말 빈 자리였는지를 기록만으로는 알 수 없었다).
/// 찍은 화면 그대로라 다른 사람 닉네임 · 채팅이 찍힐 수 있다 → **이 PC 에만** 두고, 가장 새것 <paramref name="max"/> 장만 남긴다.
/// 빈 자리 장면(<see cref="PlainTag"/>)과 그 밖의 장면은 따로 센다 — 빈 자리가 대부분이라 한데 세면 드문 장면이 금방 밀려난다
/// (12-22: 처음 그림으로 찾아 누른 문어 · 오아시스의 별의 「캔 것을 못 읽음」 장면이 뒤 판들의 빈 자리 장면에 밀려 지워졌다).
/// 못 적어도 채집은 그대로 간다.
/// </summary>
public sealed class GatherShots(string dir, Func<DateTime> now, int max = GatherShots.DefaultMax)
{
    public const int DefaultMax = 40;

    /// <summary>따로 세는 흔한 장면 (빈 자리로 본 화면).</summary>
    public const string PlainTag = "empty";

    private int _n;

    public string Dir => dir;

    /// <summary>이번 판에 남긴 장 수.</summary>
    public int Saved { get; private set; }

    public void Keep(string tag, Picture frame)
    {
        try
        {
            Directory.CreateDirectory(dir);
            // 이름이 시각 순이라 이름 순으로 오래된 것부터 지운다 — 같은 무리(빈 자리 · 그 밖) 안에서만.
            // 이름에 해까지 넣는다 (「MMdd」 만이면 1월 1일부터 새 장면이 12월 것보다 앞에 서서 새것부터 지워졌다 · 그 꼴의 옛 이름은 「1222-…」 라 「2026…」 보다 앞 = 먼저 지워진다)
            string name = string.Create(CultureInfo.InvariantCulture, $"{now():yyyyMMdd-HHmmss}-{++_n:000}-{Safe(tag)}.png");
            bool plain = Plain(name);
            var old = Directory.GetFiles(dir, "*.png").Where(f => Plain(f) == plain).OrderBy(Path.GetFileName, StringComparer.Ordinal).ToList();
            for (int i = 0; i <= old.Count - max; i++) File.Delete(old[i]);
            File.WriteAllBytes(Path.Combine(dir, name), frame.ToPng(level: CompressionLevel.Optimal));
            Saved++;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // 남기지 못해도 채집은 그대로 간다
        }
    }

    private static bool Plain(string file) => Path.GetFileNameWithoutExtension(file).EndsWith("-" + PlainTag, StringComparison.Ordinal);

    private static string Safe(string tag) => new([.. tag.Where(c => char.IsAsciiLetterOrDigit(c) || c == '-').Take(24)]);
}
