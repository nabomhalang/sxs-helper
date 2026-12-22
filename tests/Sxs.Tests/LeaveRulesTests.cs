using Sxs.Core.Run;
using Sxs.Core.Vision;
using Xunit;

namespace Sxs.Tests;

/// <summary>
/// 「일일 던전 보상을 수령하지 않았어요. 던전에서 나가시겠어요?」 창 (<see cref="LeaveRules"/>).
/// 실제 화면(12-22 자기야가 보내 준 것)은 공개 저장소에 안 담는다 — 그 화면에서 잰 자리 · 색으로 그린 창으로 본다.
/// </summary>
public class LeaveRulesTests
{
    /// <summary>그 창을 그린 것: 어두워진 바탕 · 어두운 제목 줄(가운데 흰 「확인」) · 밝은 몸 · 글 두 줄 · 밝은 「취소」 · 노란 「확인」.</summary>
    public static Picture Popup(bool orangeText = false, bool optOutLine = false, bool yellowOk = true, int dx = 0, int dy = 0)
    {
        var p = Paint.Blank(r: 91, g: 93, b: 40)
            .WithRect(108 + dx, 521 + dy, 684, 85, 34, 34, 34)
            .WithRect(400 + dx, 540 + dy, 100, 40, 250, 250, 250)
            .WithRect(108 + dx, 606 + dy, 684, 386, 226, 226, 226)
            .WithRect(190 + dx, 667 + dy, 520, 18, 14, 14, 12)
            .WithRect(190 + dx, 690 + dy, 150, 18, 14, 14, 12)
            .WithRect(132 + dx, 883 + dy, 304, 75, 228, 228, 228);
        if (yellowOk) p = p.WithRect(468 + dx, 884 + dy, 296, 74, 204, 207, 104);
        if (orangeText) p = p.WithRect(190 + dx, 667 + dy, 60, 18, 232, 120, 60);              // 「20루나」
        if (optOutLine) p = p.WithRect(280 + dx, 815 + dy, 330, 22, 150, 150, 150);          // 「이번 접속 중에 그만보기」
        return p;
    }

    [Fact]
    public void 나가기_확인_창이면_노란_확인과_그_안쪽을_준다()
    {
        var found = LeaveRules.Find(Popup());
        Assert.NotNull(found);
        Assert.Equal("468,884,764,958", found.Ok.ToString());
        Assert.True(found.Tap.X0 > found.Ok.X0 && found.Tap.X1 < found.Ok.X1 && found.Tap.Y0 > found.Ok.Y0 && found.Tap.Y1 < found.Ok.Y1);
        // 4점쯤 어긋나도 (받은 화면은 1080 x 1921 을 줄인 것이라 자리가 조금 다를 수 있다)
        foreach (var (dx, dy) in new[] { (4, 0), (-4, 0), (0, 4), (0, -4) })
            Assert.NotNull(LeaveRules.Find(Popup(dx: dx, dy: dy)));
    }

    [Fact]
    public void 같은_꼴의_루나_기부_확인_창은_아니다()
    {
        // 「20루나을(를) 사용하여 추가로 기부 1회를 진행하시겠어요?」 — 주황 글자 · 「이번 접속 중에 그만보기」 줄 (일일 숙제 화면 750장 중 두 장이 처음 규칙에 걸렸다)
        Assert.Null(LeaveRules.Find(Popup(orangeText: true)));
        Assert.Null(LeaveRules.Find(Popup(optOutLine: true)));
    }

    [Fact]
    public void 노란_확인이_없거나_창이_아니면_아니다()
    {
        Assert.Null(LeaveRules.Find(Popup(yellowOk: false)));
        Assert.Null(LeaveRules.Find(Paint.Blank()));
        Assert.Null(LeaveRules.Find(Popup().WithRect(132, 883, 304, 75, 204, 207, 104)));        // 노란 것이 왼쪽에도 (「취소」 자리)
        Assert.Null(LeaveRules.Find(Paint.Blank(450, 800)));
    }
}
