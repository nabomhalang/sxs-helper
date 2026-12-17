using Sxs.Core.Vision;

namespace Sxs.Core.Screens;

/// <summary>화면 · 던전 자료 파일(data/*.toml)에 문제가 있을 때. Message 는 쓰는 사람에게 그대로 보여 줄 말.</summary>
public sealed class GameDataException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>기준 그림 하나: data/ref (또는 던전 폴더의 ref) 안의 파일과 화면에서의 왼쪽 위 자리.</summary>
public sealed record RefDef(string File, int X, int Y);

/// <summary>화면 정의의 tap 이 무엇인가.</summary>
public enum TapKind
{
    /// <summary>누를 칸이 없음.</summary>
    None,
    /// <summary>정해진 칸.</summary>
    Box,
    /// <summary>고른 던전의 목록 카드 (찾은 자리만큼 같이 옮김).</summary>
    Card,
    /// <summary>다른 던전의 목록 카드 — 이 줄은 다른 던전마다 한 줄씩으로 늘어난다.</summary>
    CardOther,
}

/// <summary>자료 파일에 적힌 화면 한 줄 (screens.toml · dungeon.toml 의 [[screens]]).</summary>
public sealed record ScreenDef(
    string Name, IReadOnlyList<string> Need, string Do, TapKind TapKind, Box? Tap, Box? Claim, Box? Decline,
    int After, bool Rest, bool Dawdle, bool Partner, string Opt, string Say);

/// <param name="Letters">제목 그림의 배경은 안 보고 글자만 맞춰 본다 (<see cref="Vision.TitleLetters"/>).</param>
public sealed record DifficultyDef(string Id, string Name, string Title, Box Tab, bool Letters = false);

public sealed record CardDef(string File, int X, int Y, Box Tap);

/// <summary>던전 하나 (data/dungeons/&lt;Id&gt;/dungeon.toml).</summary>
public sealed record DungeonDef(
    string Id, string Dir, string Name, int Order, IReadOnlyList<string> Modes, CardDef? Card,
    IReadOnlyList<DifficultyDef> Difficulties, IReadOnlyList<ScreenDef> Screens);

/// <summary>모든 던전이 같이 쓰는 것 (data/screens.toml).</summary>
public sealed record CommonDef(
    int ListTop, int ListBottom, int TitleX, int TitleY, Box Prev, Box Next,
    IReadOnlyDictionary<string, RefDef> Refs, IReadOnlyList<ScreenDef> Screens);
