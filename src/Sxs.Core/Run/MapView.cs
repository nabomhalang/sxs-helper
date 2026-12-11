using Sxs.Core.Screens;

namespace Sxs.Core.Run;

/// <summary>화면 지도 화면 왼쪽 위 「지금 화면」 카드: 제목 · 설명과 오른쪽 목록에서 칠할 화면 id (없으면 빈칸).</summary>
public sealed record MapCard(string Title, string Sub, string ScreenId = "");

/// <summary>화면 지도 화면 오른쪽 「아는 화면」 의 구역 하나.</summary>
public sealed record MapZone(string Name, IReadOnlyList<AtlasScreen> Screens);

/// <summary>
/// 화면 지도 화면에 보일 말. PowerShell 판 창(gui.ps1)의 Set-MapScreen · Get-MapZoneText · Show-ProbeOnMap · Initialize-Map 자리.
/// 창은 여기서 받은 말을 그대로 적기만 한다.
/// </summary>
public static class MapViews
{
    public static readonly MapCard Idle = new("아직 확인 안 했어요", "게임 화면을 한 장 찍어서 어느 화면인지 알려 드려요 · 아무것도 누르지 않아요");
    public static readonly MapCard Checking = new("화면 확인하는 중이에요", "잠깐만요");
    public static readonly MapCard Stopped = new("멈췄어요", "「지금 화면 확인」 을 누르면 지금 화면을 다시 알려 드려요");

    public const string DungeonScreen = "던전 매크로가 쓰는 화면이에요";

    /// <summary>지도 화면 하나의 설명: 「○○ 구역 화면이에요」 · 창이면 닫으면 돌아간다는 말 (창은 구역이 「창 (팝업)」 하나라 구역 이름을 안 붙인다).</summary>
    public static string ZoneText(AtlasScreen s) =>
        s.IsPopup ? "화면 위에 뜨는 창이에요 · 닫으면 밑에 있던 화면으로 돌아가요" : $"{s.ZoneName} 구역 화면이에요";

    /// <summary>매크로가 도는 동안: 매크로가 마지막으로 본 화면 (따로 찍지 않는다).</summary>
    public static MapCard Running(RunStatus? status, Atlas? atlas)
    {
        string state = status?.State ?? "starting";
        if (state == "unknown")
        {
            if (status!.Screen is { Length: > 0 } id && atlas?.Get(id) is { } screen) return new MapCard(screen.Name, ZoneText(screen), screen.Id);
            return new MapCard("지도에 없는 화면이에요", "전투 · 불러오기 화면일 수 있어요 · 매크로가 도는 동안엔 매크로가 본 화면을 보여 줘요");
        }
        return FromState(state, atlas);
    }

    /// <summary>「지금 화면 확인」 의 답.</summary>
    public static MapCard Checked(ScreenCheckResult r, Atlas? atlas)
    {
        if (r.State.Length > 0) return FromState(r.State, atlas);
        if (r.ScreenId.Length > 0 && atlas?.Get(r.ScreenId) is { } screen) return new MapCard(screen.Name, ZoneText(screen), screen.Id);
        if (r.Unknown) return new MapCard("지도에 없는 화면이에요", "전투 · 불러오기 화면이거나 아직 이름을 안 붙인 화면이에요");
        return new MapCard(r.Title, r.Sub);     // 연결 · 찍기 · 화면 크기 문제는 던전 화면과 같은 말
    }

    /// <summary>던전 화면 표의 화면 (저택 · 노트처럼 지도에도 있는 화면이면 그 조각에 색).</summary>
    private static MapCard FromState(string state, Atlas? atlas)
    {
        string title = DungeonViews.States.TryGetValue(state, out var known) ? known.Title : state;
        return new MapCard(title, DungeonScreen, atlas?.Get(state) is not null ? state : "");
    }

    /// <summary>「아는 화면」 목록: 구역마다 (화면이 많은 구역부터 · 같으면 이름 순), 구역 안은 화면 먼저 · 창은 뒤 · 이름 순.</summary>
    public static IReadOnlyList<MapZone> Zones(Atlas atlas) =>
        atlas.Screens
            .GroupBy(s => s.ZoneName, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new MapZone(g.Key, g.OrderBy(s => s.IsPopup).ThenBy(s => s.Name, StringComparer.Ordinal).ToList()))
            .ToList();
}
