using Sxs.Core.Chat;
using Sxs.Core.Homework;
using Sxs.Core.Run;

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

    /// <summary>던전 화면에서 고른 것들.</summary>
    public DungeonSettings Dungeon { get; init; } = new();

    /// <summary>일일 숙제 화면에서 고른 것 (단계 · 횟수 · 등급 · 길드).</summary>
    public HomeworkSettings Homework { get; init; } = new();

    /// <summary>채팅 화면에서 고른 것 (엔터로 보내기 · 발송 버튼 자리 · 입력기를 바꾼 때).</summary>
    public ChatSettings Chat { get; init; } = new();

    /// <summary>쓸 에뮬레이터 (설정 화면 · 비어 있으면 윈도우 LD · 맥 MuMu).</summary>
    public Emulators.EmulatorSettings Emulator { get; init; } = new();

    /// <summary>채집 지도에서 마지막에 보던 왕국 (게임의 번호 · 없으면 첫 왕국).</summary>
    public int? GatherKingdom { get; init; }

    /// <summary>채집 지도에서 끈 재료 갈래 (쉼표로 · 비어 있으면 다 켬).</summary>
    public string GatherOff { get; init; } = "";

    /// <summary>계산기에 적어 둔 것.</summary>
    public Calc.CalcSettings Calc { get; init; } = new();

    /// <summary>창 크기 · 자리 · 작은 창.</summary>
    public Layout.WindowSettings Window { get; init; } = new();

    /// <summary>LD플레이어가 깔린 폴더 (ld.exe 가 있는 곳). 비어 있으면 기본 자리(<see cref="DefaultLdDir"/>).</summary>
    public string? LdDir { get; init; }

    public const string DefaultLdDir = @"C:\LDPlayer\LDPlayer9";

    /// <summary>실제로 쓸 LD플레이어 폴더.</summary>
    public string LdDirOrDefault => string.IsNullOrWhiteSpace(LdDir) ? DefaultLdDir : LdDir.Trim();
}

/// <summary>던전 매크로 설정 (창의 던전 화면). 기본값은 옛 창과 같다 — 「결과에서 보상 받기」 는 꺼져 있다.</summary>
public sealed record DungeonSettings
{
    public string DungeonId { get; init; } = "haesingung";

    public string DifficultyId { get; init; } = "hard";

    /// <summary>이만큼(시간) 지나면 멈춘다. 0 = 제한 없음.</summary>
    public int MaxHours { get; init; } = 2;

    /// <summary>이만큼 돌면 멈춘다. 0 = 제한 없음.</summary>
    public int MaxCycles { get; init; }

    /// <summary>중간중간 쉬기.</summary>
    public bool Breaks { get; init; } = true;

    /// <summary>결과 화면에서 따봉 주기.</summary>
    public bool Thumbs { get; init; } = true;

    /// <summary>파트너가 낀 매칭도 수락하기 (끄면 거절).</summary>
    public bool Partner { get; init; } = true;

    /// <summary>결과에서 보상 받기: 보상 수령 횟수를 쓰는 일이라 사람이 켰을 때만 누른다.</summary>
    public bool ClaimReward { get; init; }

    /// <summary>
    /// 모르는 화면 모으기 (화면 지도 화면의 스위치): 할 일 표 · 지도 어디에도 없는 화면이 30초 그대로면 한 장 남긴다.
    /// 새 판은 처음에 꺼 둔다 — 찍은 화면에 다른 사람 닉네임이 찍힐 수 있어서 (옛 판은 켜져 있었다 · 가져오면 옛 값).
    /// </summary>
    public bool CollectUnknown { get; init; }

    /// <summary>창에서 고를 수 있는 바퀴 제한 (그 밖의 수는 「직접」).</summary>
    public static readonly IReadOnlyList<int> CyclePresets = [0, 100, 200, 300];

    /// <summary>창에서 고를 수 있는 시간 제한.</summary>
    public static readonly IReadOnlyList<int> HourPresets = [0, 1, 2, 4];

    public const int MaxCustomCycles = 9999;

    public RunOptions ToRunOptions() => new()
    {
        MaxCycles = Math.Clamp(MaxCycles, 0, MaxCustomCycles),
        MaxHours = Math.Max(0, MaxHours),
        NoBreaks = !Breaks,
        NoThumbs = !Thumbs,
        SkipPartner = !Partner,
        ClaimReward = ClaimReward,
        CollectAfterSec = CollectUnknown ? RunOptions.DefaultCollectAfterSec : 0,
    };
}
