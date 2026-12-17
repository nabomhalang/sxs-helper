namespace Sxs.Core.Maps;

/// <summary>웹 화면이 뜨기를 기다리는 동안 이번에 할 일.</summary>
public enum MapWaitStep
{
    Wait,

    /// <summary>글이 왔다 → 보여 준다 (그림 · 광고까지 다 오기를 기다리지 않는다).</summary>
    Arrived,

    /// <summary>소식이 없다 → 한 번 더 불러 본다.</summary>
    Again,

    /// <summary>그만 기다리고 「불러오지 못했어요」.</summary>
    GiveUp,
}

/// <summary>
/// 맥의 웹 부품은 실패를 알려 주지 않고, 「다 떴다」 도 사이트의 모든 파일이 와야 알려 준다
/// → 쪽에 직접 물어보면서(<see cref="Ask"/>) 글이 왔는지 보고, 안 오면 한 번 더 · 그래도 안 오면 그만둔다.
/// </summary>
public sealed class MapWait
{
    public static readonly TimeSpan Every = TimeSpan.FromMilliseconds(300), Retry = TimeSpan.FromSeconds(10), Limit = TimeSpan.FromSeconds(25);

    /// <summary>쪽에 묻는 말: 글을 다 읽었나 · 지금 주소. 새로 부르는 동안 아직 남아 있는 옛 쪽은 「seen」 이라고 답한다.</summary>
    public const string Ask = "(window.__sxsSeen ? 'seen' : document.readyState) + ' ' + location.href";

    /// <summary>보여 준 쪽에 해 두는 표시.</summary>
    public const string Mark = "window.__sxsSeen = 1";

    private bool _again;

    /// <param name="since">부른 지 얼마나 됐나</param>
    /// <param name="answer"><see cref="Ask"/> 의 답 (못 물어봤으면 null)</param>
    public MapWaitStep Next(TimeSpan since, string? answer)
    {
        if (Landed(answer) is not null) return MapWaitStep.Arrived;
        if (since >= Limit) return MapWaitStep.GiveUp;
        if (since < Retry || _again) return MapWaitStep.Wait;
        _again = true;
        return MapWaitStep.Again;
    }

    /// <summary>사이트의 글이 왔으면 그 주소 (빈 쪽 about:blank · 이미 보여 준 쪽은 아니다).</summary>
    public static Uri? Landed(string? answer) =>
        answer?.Trim('"').Split(' ', 2) is ["interactive" or "complete", var href]
        && Uri.TryCreate(href, UriKind.Absolute, out var at) && at.Scheme == Uri.UriSchemeHttps && GatherMap.Decide(at) == MapLink.Stay ? at : null;
}
