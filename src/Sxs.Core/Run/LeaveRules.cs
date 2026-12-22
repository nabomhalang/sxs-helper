using Sxs.Core.Vision;

namespace Sxs.Core.Run;

/// <summary>
/// 「일일 던전 보상을 수령하지 않았어요. 던전에서 나가시겠어요?」 확인 창 — 보상 수령이 남은 결과 화면에서 「나가기」 를 누르면 뜬다
/// (「결과에서 보상 받기」 를 끄고 돌 때 · 12-22 자기야가 보내 준 화면).
/// <para>
/// 글자를 읽지 않고 창의 꼴로 본다 (글자 읽기가 없는 PC 에서도 돌게): 위의 어두운 제목 줄 · 글 아래의 빈 밝은 칸 · 왼쪽의 밝은 「취소」 · 오른쪽의 노란 「확인」.
/// 같은 꼴의 창은 게임에 여럿이다 (게임 종료 확인 · 구매 확인 …) — 그래서 **매크로가 결과 화면에서 「나가기」 를 누른 바로 뒤에만** 본다 (<see cref="DungeonRunner"/>).
/// 자리는 보내 준 화면(1080 x 1921)을 900 x 1600 으로 줄여 잰 것: 제목 줄 y 521 ~ 604 · 글 아래 빈 칸 y 725 ~ 845 · 「확인」 x 468 ~ 763 · y 884 ~ 957.
/// 그 화면과 4점씩 옮긴 것은 다 알아보고, 다른 실제 화면 1,429장(일일 숙제 750 · 채집 · 던전 한 판)에서는 하나도 안 걸린다
/// (조건을 좁히기 전에는 루나 기부 확인 창 두 장이 걸렸다 — 그 창은 아래 조건으로 거른다).
/// </para>
/// </summary>
public static class LeaveRules
{
    /// <summary>창이 뜬 뒤 이만큼(초) 안에서만 찾는다 — 「나가기」 를 누른 때부터.</summary>
    public const int LookSec = 8;

    /// <summary>이 창이면 「확인」 단추, 아니면 null.</summary>
    public static ClaimConfirm? Find(Picture frame)
    {
        if (frame.Width != 900 || frame.Height != 1600) return null;
        // 제목 줄: 「확인」 글자를 비켜 왼쪽 · 오른쪽이 어둡다
        if (Share(frame, 130, 530, 380, 590, Dark) < 0.9 || Share(frame, 560, 530, 780, 590, Dark) < 0.9) return null;
        // 글 아래의 빈 밝은 칸 (글은 두 줄 · y 667 ~ 708) — 아무것도 없다.
        // 같은 꼴의 「20루나을(를) 사용하여 추가로 기부 1회를 진행하시겠어요?」 창은 여기에 「이번 접속 중에 그만보기」 줄이 있다 (밝은 몫 0.96 · 그 줄의 글 0.12)
        if (Share(frame, 130, 725, 780, 845, Light) < 0.98 || Share(frame, 150, 800, 750, 850, Ink) > 0.01) return null;
        // 글에 주황 글자(루나 · 값)가 없다
        if (Share(frame, 140, 640, 780, 720, Orange) > 0.002) return null;
        // 왼쪽 「취소」 는 밝고 노랗지 않다
        if (Share(frame, 150, 895, 420, 945, Light) < 0.7 || Share(frame, 150, 895, 420, 945, Yellow) > 0.05) return null;
        // 오른쪽 「확인」 은 노란 단추 (크기 · 자리)
        if (ClaimRules.YellowBox(frame, new Area(420, 850, 420, 140), 120, 15) is not { } box) return null;
        if (box.W < 180 || box.W > 380 || box.H < 40 || box.H > 110) return null;
        int cx = box.X + box.W / 2, cy = box.Y + box.H / 2;
        if (cx < 560 || cx > 680 || cy < 885 || cy > 955) return null;
        int dx = Human.ToInt(box.W * 0.18), dy = Human.ToInt(box.H * 0.2);
        int right = box.X + box.W, bottom = box.Y + box.H;
        return new ClaimConfirm(new Box(box.X, box.Y, right, bottom), new Box(box.X + dx, box.Y + dy, right - dx, bottom - dy));
    }

    private static bool Dark(byte r, byte g, byte b) => r + g + b < 170;

    private static bool Light(byte r, byte g, byte b) => Math.Min(r, Math.Min(g, b)) > 195 && Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) < 25;

    private static bool Yellow(byte r, byte g, byte b) => r > 170 && g > 170 && r - b > 45;

    private static bool Orange(byte r, byte g, byte b) => r > 200 && g > 80 && g < 170 && b < 110;

    private static bool Ink(byte r, byte g, byte b) => r + g + b < 600;

    /// <summary>[x0, x1) × [y0, y1) 의 점 중 조건에 맞는 몫 (두 점 간격으로).</summary>
    private static double Share(Picture frame, int x0, int y0, int x1, int y1, Func<byte, byte, byte, bool> test)
    {
        int n = 0, all = 0;
        for (int y = y0; y < y1; y += 2)
            for (int x = x0; x < x1; x += 2)
            {
                int o = (y * frame.Width + x) * 3;
                all++;
                if (test(frame.Rgb[o], frame.Rgb[o + 1], frame.Rgb[o + 2])) n++;
            }
        return all == 0 ? 0 : (double)n / all;
    }
}
