// 켜져 있는 도우미 창을 진짜 마우스 신호로 눌러 보고 화면마다 한 장씩 남긴다 (CI 전용 · 에뮬레이터는 없는 컴퓨터).
//   swift mac/scripts/click-check.swift <그림 폴더>
// 보는 것: 왼쪽 메뉴가 눌리나 · 제목 줄과 겹치는 뒤로 단추가 눌리나 · 굴려지나
import AppKit

let dir = CommandLine.arguments.count > 1 ? CommandLine.arguments[1] : "."
let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
guard let info = list.first(where: { ($0[kCGWindowOwnerName as String] as? String)?.contains("도우미") == true || $0[kCGWindowOwnerName as String] as? String == "SxsHelper" }),
      let bounds = info[kCGWindowBounds as String] as? [String: CGFloat],
      let x = bounds["X"], let y = bounds["Y"], let w = bounds["Width"], let h = bounds["Height"] else {
    print("창을 못 찾았어요: \(list.compactMap { $0[kCGWindowOwnerName as String] as? String })")
    exit(1)
}
print("창 \(Int(x)),\(Int(y)) \(Int(w))x\(Int(h)) · 손쉬운 사용 \(AXIsProcessTrusted())")

func click(_ dx: CGFloat, _ dy: CGFloat) {
    let p = CGPoint(x: x + dx, y: y + dy)
    for type in [CGEventType.mouseMoved, .leftMouseDown, .leftMouseUp] {
        CGEvent(mouseEventSource: nil, mouseType: type, mouseCursorPosition: p, mouseButton: .left)?.post(tap: .cghidEventTap)
        usleep(80_000)
    }
    usleep(700_000)
}

func shot(_ name: String) {
    let p = Process()
    p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
    p.arguments = ["-x", "\(dir)/live-\(name).png"]
    try? p.run()
    p.waitUntilExit()
}

click(110, 192); shot("map")          // 화면 지도
click(110, 228); shot("chat")         // 채팅
click(110, 264); shot("settings")     // 설정
click(110, 120)                       // 던전
CGEvent(mouseEventSource: nil, mouseType: .mouseMoved, mouseCursorPosition: CGPoint(x: x + 400, y: y + 420), mouseButton: .left)?.post(tap: .cghidEventTap)
for _ in 0..<20 {
    CGEvent(scrollWheelEvent2Source: nil, units: .pixel, wheelCount: 1, wheel1: -60, wheel2: 0, wheel3: 0)?.post(tap: .cghidEventTap)
    usleep(20_000)
}
usleep(500_000)
shot("dungeon-end")
click(400, h - 50); shot("black")     // 맨 아래 「블랙리스트」 줄
click(249, 31); shot("black-back")    // 뒤로 (제목 줄 높이와 겹치는 자리)
