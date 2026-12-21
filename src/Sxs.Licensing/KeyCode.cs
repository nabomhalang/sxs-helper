using System.Security.Cryptography;
using System.Text;

namespace Sxs.Licensing;

/// <summary>
/// 사용 키의 모양: <c>SXS-XXXXX-XXXXX-XXXXX-XXXXX</c>.
/// 글자는 Crockford base32 (0-9 · I L O U 를 뺀 A-Z) 20자 — 앞 19자는 난수(95비트), 마지막 1자는 앞 19자로 셈한 확인 글자.
/// 확인 글자는 비밀이 아니다 (누구나 셈할 수 있다): 서버에 묻기 전에 잘못 옮겨 적은 것을 바로 알려 주려고 둔다.
/// </summary>
public static class KeyCode
{
    public const string Prefix = "SXS";

    /// <summary>Crockford base32 글자 (헷갈리는 I · L · O · U 없음).</summary>
    public const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    /// <summary>키 몸통 글자 수 (난수 19 + 확인 1).</summary>
    public const int Length = 20;

    private const int RandomLength = Length - 1;

    /// <summary>새 키 (몸통 20자). 사람에게 줄 때는 <see cref="Format"/> 으로.</summary>
    public static string New()
    {
        Span<char> body = stackalloc char[Length];
        for (int i = 0; i < RandomLength; i++) body[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        body[RandomLength] = Check(body[..RandomLength]);
        return new string(body);
    }

    /// <summary>몸통 20자 → <c>SXS-XXXXX-XXXXX-XXXXX-XXXXX</c>.</summary>
    public static string Format(string body)
    {
        if (body.Length != Length) throw new ArgumentException($"키 몸통은 {Length}자예요", nameof(body));
        return $"{Prefix}-{body[..5]}-{body[5..10]}-{body[10..15]}-{body[15..]}";
    }

    /// <summary>
    /// 사람이 적은 키 → 몸통 20자. 모양이 틀리거나 확인 글자가 안 맞으면 null.
    /// 소문자 · 빈칸 · 하이픈 · 앞의 「SXS」 는 있든 없든 받고, Crockford 처럼 O → 0 · I L → 1 로 읽는다.
    /// </summary>
    public static string? Normalize(string? typed)
    {
        if (string.IsNullOrWhiteSpace(typed)) return null;
        var sb = new StringBuilder(Length + Prefix.Length);
        foreach (char raw in typed)
        {
            if (raw is '-' or '_' || char.IsWhiteSpace(raw)) continue;
            char c = char.ToUpperInvariant(raw);
            sb.Append(c switch { 'O' => '0', 'I' or 'L' => '1', _ => c });
        }
        // 몸통 앞이 우연히 「SXS」 일 수도 있으므로 길이로 가른다 (23자일 때만 머리를 뗀다)
        if (sb.Length == Length + Prefix.Length && sb.ToString(0, Prefix.Length) == Prefix) sb.Remove(0, Prefix.Length);
        if (sb.Length != Length) return null;
        for (int i = 0; i < Length; i++)
            if (Alphabet.IndexOf(sb[i]) < 0) return null;
        string body = sb.ToString();
        return Check(body.AsSpan(0, RandomLength)) == body[RandomLength] ? body : null;
    }

    /// <summary>서버 DB 에 두는 값 (키 원문 대신). 몸통 20자로 셈한다.</summary>
    public static string Hash(string body) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("sxs-key-v1:" + body)));

    /// <summary>화면 · 기록에 보이는 끝 5자 (키 원문은 어디에도 남기지 않는다).</summary>
    public static string Tail(string body) => body[^5..];

    private static char Check(ReadOnlySpan<char> random)
    {
        Span<byte> bytes = stackalloc byte[random.Length];
        for (int i = 0; i < random.Length; i++) bytes[i] = (byte)random[i];
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(bytes, hash);
        return Alphabet[hash[0] >> 3];
    }
}
