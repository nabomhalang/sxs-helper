namespace Sxs.Core;

/// <summary>settings.json 에 적히는 것. 칸을 늘릴 때는 기본값을 줘서 옛 파일도 읽히게 한다.</summary>
public sealed record AppSettings
{
    /// <summary>파일 꼴이 바뀌면 올린다.</summary>
    public int Schema { get; init; } = 1;

    /// <summary>지난번에 켰던 버전. 지금 버전과 다르면 「업데이트했어요」 를 한 번 보여 준다.</summary>
    public string? LastRunVersion { get; init; }

    /// <summary>앱을 켤 때 새 버전이 있는지 스스로 확인할지. 끄면 버튼을 눌렀을 때만 확인한다.</summary>
    public bool CheckUpdatesOnStart { get; init; } = true;

    /// <summary>마지막으로 새 버전을 확인한 때.</summary>
    public DateTimeOffset? LastUpdateCheck { get; init; }
}
