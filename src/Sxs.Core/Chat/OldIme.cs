namespace Sxs.Core.Chat;

/// <summary>
/// 윈도우 「이전 버전의 Microsoft IME 사용」 (한국어) 스위치.
/// 새 한국어 입력기와 블루스택이 엇갈리면 「안녕하세요」 가 「안녀녕녕하핫하셍세」 처럼 조합 중간 단계가 남는다 — 이전 버전으로 바꾸고 PC 를 다시 시작하면 고쳐진다.
/// 값 이름은 Windows 의 msctf.dll 안 표(입력기 GUID → 값 이름)에서 읽은 것 (일본어 = NoTsf3Override2 로 널리 알려진 값과 같은 표).
/// </summary>
public static class OldIme
{
    /// <summary>HKCU 아래 자리 (Microsoft 한국어 입력기 GUID).</summary>
    public const string KeyPath = @"Software\Microsoft\Input\TSF\Tsf3Override\{A028AE76-01B1-46C2-99C4-ACD9858AE02F}";

    /// <summary>1 이면 이전 버전. 끌 때는 값을 지운다 (윈도우 기본으로).</summary>
    public const string ValueName = "NoTsf3Override5";

    /// <summary>부팅 시각을 잴 때 생기는 흔들림 (시계 맞추기 등)을 같은 부팅으로 봐 줄 폭.</summary>
    public static readonly TimeSpan SameBootSlack = TimeSpan.FromMinutes(2);

    /// <summary>
    /// 바꾼 뒤 아직 다시 시작하지 않았나. 바꾼 때의 부팅 시각이 지금 부팅 시각과 (흔들림 안에서) 같으면 true.
    /// 12-16 자기야 PC: 다시 시작이 취소된 채 블루스택을 켜자 「으응」 → 「ㅇㅇㅇㅇ응」 · 멈춤, 진짜로 다시 시작한 뒤엔 잘 됨.
    /// </summary>
    public static bool RestartPending(DateTimeOffset? changedBoot, DateTimeOffset currentBoot) =>
        changedBoot is { } then && (then - currentBoot).Duration() < SameBootSlack;

    /// <summary>윈도우 11(빌드 22000 이상)에서만 확인했다. 그 아래에서는 창에 한 줄 알린다.</summary>
    public static bool CheckedOn(int windowsBuild) => windowsBuild >= 22000;
}
