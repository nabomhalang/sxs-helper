namespace Sxs.Licensing;

/// <summary>
/// 릴리스 앱이 믿는 키 서버 공개키 (SubjectPublicKeyInfo · base64). 비밀키는 키 서버에만 있다.
/// 비밀키를 바꿀 때: 새 이름으로 한 줄 더 → 그 판이 퍼진 뒤 서버를 새 키로 → 옛 줄은 한 판 뒤에 뺀다.
/// </summary>
internal static class ReleaseKeys
{
    public static readonly IReadOnlyDictionary<string, string> All = new Dictionary<string, string>
    {
        // 12-22 키 서버에서 만든 것 (비밀키는 그 서버의 root 파일에만 · PBS 백업에 같이 들어간다)
        ["k1"] = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEjdn5uEhFloB6PheRYzWoiTN6vofo45QgQQNa/BaDIOlkrgn8eY+CjnjKpnyKIIz25b251x7U0S90xQDaDY9sQA==",
    };
}
