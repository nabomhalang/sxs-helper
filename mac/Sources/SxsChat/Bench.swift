import Foundation
import SxsChatCore

/// `--bench`: 엔터 한 번의 판단이 얼마나 걸리는지 (지어낸 화면 · 찍기 · 누르기 없이). 묶은 앱(최적화)으로 잰다.
enum Bench {
    static func run() -> Int32 {
        var failures = 0
        // 창 모드 지정 (640×360 · 제목 줄 28) → 큰 창 · 세로 전체 화면 · 맥북 전체 화면에서 판단
        let small = PixelRect(x: 0, y: 28, width: 640, height: 360)
        let calibration = scene(640, 388, small, title: 28)
        let (bx, by) = center(small)
        guard let screen = GameArea.findContent(calibration, in: calibration.bounds),
              let spot = SendGate.spot(cursorX: bx, cursorY: by, screen: screen, image: calibration, app: "bench") else {
            print("FAIL 지정")
            return 1
        }
        let cases: [(String, Int, Int, PixelRect, Int)] = [
            ("창 1600x928", 1600, 928, PixelRect(x: 0, y: 28, width: 1600, height: 900), 28),
            ("세로 전체 1080x1920", 1080, 1920, PixelRect(x: 0, y: 656, width: 1080, height: 608), 0),
            ("맥북 전체 1728x1117", 1728, 1117, PixelRect(x: 0, y: 72, width: 1728, height: 972), 0),
        ]
        for (name, w, h, content, title) in cases {
            for open in [true, false] {
                let image = scene(w, h, content, title: title, chatOpen: open)
                var check = SendCheck(.error)
                let start = Date()
                for _ in 0..<5 { check = SendGate.check(spot, image: image, host: image.bounds) }
                let ms = Date().timeIntervalSince(start) * 1000 / 5
                let (cx, cy) = center(content)
                let ok = open
                    ? check.verdict == .press && abs(check.x - cx) < content.width / 25 && abs(check.y - cy) < content.height / 33
                    : check.verdict == .different
                if !ok { failures += 1 }
                print(String(format: "%@ %@ 채팅창%@ → %@ 차이 %.1f 자리 %d,%d (버튼 %d,%d) %.0fms", ok ? "ok" : "FAIL", name, open ? "열림" : "닫힘",
                             check.verdict.rawValue, check.diff, check.x, check.y, cx, cy, ms))
            }
        }
        return failures == 0 ? 0 : 1
    }

    private static func center(_ c: PixelRect) -> (Int, Int) { (c.x + Int(0.93 * Double(c.width)), c.y + Int(0.90 * Double(c.height))) }

    /// 시험과 같은 지어낸 게임 화면.
    private static func scene(_ width: Int, _ height: Int, _ content: PixelRect, title: Int, chatOpen: Bool = true) -> RGBImage {
        var image = RGBImage(width: width, height: height, fill: 0)
        if title > 0 { image.fill(PixelRect(x: content.x, y: content.y - title, width: content.width, height: title), gray: 200) }
        for y in content.y..<content.maxY {
            for x in content.x..<content.maxX {
                let u = (Double(x - content.x) + 0.5) / Double(content.width)
                let v = (Double(y - content.y) + 0.5) / Double(content.height)
                var r = 40 + 80 * u, g = 50 + 60 * v, b = 70.0
                if chatOpen, (0.88...0.98).contains(u), (0.86...0.94).contains(v) {
                    (r, g, b) = (245, 245, 245)
                    if (0.92...0.94).contains(u), (0.885...0.915).contains(v) { (r, g, b) = (10, 132, 255) }
                }
                let i = image.index(x, y)
                image.pixels[i] = UInt8(r)
                image.pixels[i + 1] = UInt8(g)
                image.pixels[i + 2] = UInt8(b)
            }
        }
        return image
    }
}
