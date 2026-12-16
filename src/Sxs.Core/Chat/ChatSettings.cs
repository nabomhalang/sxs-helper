namespace Sxs.Core.Chat;

/// <summary>채팅 화면에서 고른 것 (엔터로 보내기 · 발송 버튼 자리 · 입력기를 바꾼 때).</summary>
public sealed record ChatSettings
{
    /// <summary>엔터로 보내기. 처음엔 꺼짐 — 켜면 키보드에서 엔터가 눌렸는지만 본다.</summary>
    public bool EnterSend { get; init; }

    /// <summary>에뮬레이터(<see cref="ChatEmulators"/> id)마다 지정한 발송 버튼 자리.</summary>
    public IReadOnlyDictionary<string, SendSpot> Spots { get; init; } = new Dictionary<string, SendSpot>(StringComparer.Ordinal);

    /// <summary>
    /// 이 앱에서 「이전 버전 입력기」 스위치를 바꾼 때의 PC 부팅 시각. 지금 부팅 시각과 같으면 아직 다시 시작하지 않은 것
    /// (<see cref="OldIme.RestartPending"/>). 다시 시작한 뒤에는 저절로 「적용됨」 으로 바뀐다.
    /// </summary>
    public DateTimeOffset? ImeChangedBoot { get; init; }

    /// <summary>그 부팅에서 처음 바꾸기 전의 값 (켰다 끄면 부팅 때와 같아서 다시 시작할 일이 없다). 모르면 null.</summary>
    public bool? ImeBefore { get; init; }
}

/// <summary>
/// 발송 버튼 자리 하나: 창 안의 비율 자리 · 지정할 때의 창 크기 · 그 자리 13×13 그림 (RGB 를 base64 로).
/// 창 크기가 같고 그림이 비슷할 때만 누른다 (<see cref="SendGate"/>).
/// </summary>
public sealed record SendSpot(double X, double Y, int Width, int Height, string Patch)
{
    public byte[] PatchBytes()
    {
        try { return Convert.FromBase64String(Patch); }
        catch (FormatException) { return []; }
    }
}
