using System.Text.Json;
using Sxs.Core;

namespace Sxs.Tests;

public sealed class LegacySettingsTests
{
    private static readonly DungeonSettings Now = new();     // 새 판 처음 값: 해신궁 유적 · 어려움 · 2시간 · 바퀴 제한 없음 · 다 켬 · 보상 받기 끔

    private static bool Known(string dungeon, string difficulty) =>
        (dungeon, difficulty) is ("haesingung", "hard" or "normal") or ("gisinsan", "hard" or "normal");

    private static LegacyImport Read(string json) => LegacySettings.Read(json, Now, Known);

    [Fact]
    public void 옛_판이_적은_설정을_새_판_던전_설정으로_옮긴다()
    {
        // gui.ps1 Save-Settings 꼴 그대로 (값은 지어낸 것 · 일일 숙제 칸은 HomeworkSettingsTests 에서)
        var r = Read("""{"emulator":"ld","dungeon":"gisinsan","difficulty":"normal","partner":false,"breaks":false,"thumbs":true,"claim":true,"hours":0,"cycles":300,"custom":"50","page":"dungeon","collect":true,"guild":false,"tier":"free","homework":{"guild_donate":1},"homeworkOpt":{"guild_tool":"top"}}""");

        Assert.Equal(new DungeonSettings
        {
            DungeonId = "gisinsan",
            DifficultyId = "normal",
            Partner = false,
            Breaks = false,
            Thumbs = true,
            ClaimReward = true,
            MaxHours = 0,
            MaxCycles = 300,
            CollectUnknown = true,
        }, r.Dungeon);
        Assert.Equal("옛 판에서 「모르는 화면 모으기」 가 켜져 있어서 켰어요 (화면 지도에서 끌 수 있어요)", Assert.Single(r.Notes));
    }

    [Fact]
    public void 바퀴_제한_직접은_custom_의_수를_쓴다()
    {
        Assert.Equal(50, Read("""{"cycles":-1,"custom":"50"}""").Dungeon.MaxCycles);
        Assert.Equal(7, Read("""{"cycles":"-1","custom":7}""").Dungeon.MaxCycles);

        var bad = Read("""{"cycles":-1,"custom":""}""");
        Assert.Equal(Now.MaxCycles, bad.Dungeon.MaxCycles);
        Assert.Equal("옛 판 바퀴 제한(직접)의 수를 읽지 못해서 그대로 둬요", Assert.Single(bad.Notes));
    }

    [Fact]
    public void 글자로_적힌_숫자와_참거짓도_읽는다()
    {
        var r = Read("""{"hours":"4","cycles":"100","breaks":"False","thumbs":"true"}""");
        Assert.Equal((4, 100, false, true), (r.Dungeon.MaxHours, r.Dungeon.MaxCycles, r.Dungeon.Breaks, r.Dungeon.Thumbs));
    }

    [Fact]
    public void 새_판에_없는_값은_그대로_두고_까닭을_남긴다()
    {
        var r = Read("""{"emulator":"nox","dungeon":"eigdrasil","difficulty":"hell","hours":3,"cycles":99999}""");

        Assert.Equal(Now, r.Dungeon);
        Assert.Equal(
        [
            "옛 판 에뮬레이터를 몰라서 에뮬레이터는 그대로 둬요",
            "옛 판 던전(eigdrasil · hell)이 새 판 자료에 없어서 던전은 그대로 둬요",
            "옛 판 시간 제한(3시간)은 새 판에 없는 값이라 그대로 둬요",
            "옛 판 바퀴 제한(99999)을 몰라서 그대로 둬요",
        ], r.Notes);
    }

    [Theory]
    [InlineData("""{"emulator":"ld"}""", "ld")]
    [InlineData("""{"emulator":"MuMu"}""", "mumu")]
    [InlineData("""{"emulator":"bluestacks"}""", "bluestacks")]
    [InlineData("""{"emulator":"nox"}""", null)]
    [InlineData("""{"emulator":""}""", null)]
    [InlineData("{}", null)]
    public void 쓰던_에뮬레이터도_가져온다(string json, string? want) => Assert.Equal(want, Read(json).Emulator);

    [Fact]
    public void 모르는_화면_모으기는_옛_판_값을_그대로_가져온다()
    {
        Assert.False(Now.CollectUnknown);       // 새 판은 처음에 꺼 둔다
        Assert.True(Read("""{"collect":true}""").Dungeon.CollectUnknown);
        Assert.False(Read("""{"collect":"False"}""").Dungeon.CollectUnknown);
        Assert.Empty(Read("""{"collect":false}""").Notes);
        Assert.Empty(LegacySettings.Read("""{"collect":true}""", Now with { CollectUnknown = true }, Known).Notes);     // 이미 켜져 있으면 알릴 것 없음
        Assert.Equal(30, (Now with { CollectUnknown = true }).ToRunOptions().CollectAfterSec);
        Assert.Equal(0, Now.ToRunOptions().CollectAfterSec);
    }

    [Fact]
    public void 난이도만_적혀_있으면_지금_던전에서_찾는다()
    {
        Assert.Equal(("haesingung", "normal"), (Read("""{"difficulty":"normal"}""").Dungeon.DungeonId, Read("""{"difficulty":"normal"}""").Dungeon.DifficultyId));
    }

    [Fact]
    public void 없는_칸은_지금_값_그대로()
    {
        var r = Read("{}");
        Assert.Equal(Now, r.Dungeon);
        Assert.Empty(r.Notes);
        Assert.Equal(Now, Read("""{"partner":null,"hours":null,"dungeon":""}""").Dungeon);
    }

    [Fact]
    public void 깨진_파일은_예외로_알린다()
    {
        Assert.ThrowsAny<JsonException>(() => Read("{ \"dungeon\": "));
        Assert.ThrowsAny<JsonException>(() => Read("[1,2]"));
        Assert.ThrowsAny<JsonException>(() => Read(""));
    }
}
