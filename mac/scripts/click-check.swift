// 켜져 있는 도우미 창을 진짜 마우스 신호로 눌러 보고 화면마다 한 장씩 남긴다 (CI 전용 · 에뮬레이터는 없는 컴퓨터).
//   swift mac/scripts/click-check.swift <그림 폴더>
// 보는 것: 왼쪽 메뉴가 눌리나 · 제목 줄과 겹치는 뒤로 단추가 눌리나 · 굴려지나 · 창 크기가 바뀌고 기억되나 · 작은 창이 맨 위에 뜨고 눌리나
//   SXS_EXPECT_LOCKED=1 (키가 없는 새 컴퓨터): 메뉴는 잠겨 있어 그림만 남고 · 작은 창 단추가 없어야 한다
// 끝낼 때: 0 = 됨 · 5 = 크기 · 작은 창이 기대와 다름 (손쉬운 사용이 없는 러너에서는 그림만 남기고 0)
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

// ---------- 창 크기 · 작은 창
let pid = info[kCGWindowOwnerPID as String] as? Int ?? 0
var failed = 0

func windows() -> [(layer: Int, box: CGRect)] {
    let all = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
    return all.filter { $0[kCGWindowOwnerPID as String] as? Int == pid }.compactMap { item in
        guard let dict = item[kCGWindowBounds as String] as? NSDictionary, let box = CGRect(dictionaryRepresentation: dict as CFDictionary) else { return nil }
        return (item[kCGWindowLayer as String] as? Int ?? 0, box)
    }
}
func big() -> CGRect? { windows().filter { $0.layer == 0 && $0.box.height > 300 }.map(\.box).first }
func small() -> CGRect? { windows().filter { $0.layer > 0 && $0.box.height < 100 && $0.box.width > 300 }.map(\.box).first }
func check(_ what: String, _ ok: Bool) {
    print("\(ok ? "" : "FAIL ")\(what): big=\(big().map { "\($0)" } ?? "없음") small=\(small().map { "\($0)" } ?? "없음")")
    if !ok { failed += 1 }
}
func press(_ p: CGPoint, to: CGPoint? = nil) {
    func send(_ type: CGEventType, _ at: CGPoint) {
        CGEvent(mouseEventSource: nil, mouseType: type, mouseCursorPosition: at, mouseButton: .left)?.post(tap: .cghidEventTap)
        usleep(60_000)
    }
    send(.mouseMoved, p)
    usleep(200_000)
    send(.leftMouseDown, p)
    if let to {
        for i in 1...12 { send(.leftMouseDragged, CGPoint(x: p.x + (to.x - p.x) * CGFloat(i) / 12, y: p.y + (to.y - p.y) * CGFloat(i) / 12)) }
    }
    send(.leftMouseUp, to ?? p)
    usleep(1_200_000)
}

guard AXIsProcessTrusted(), let first = big() else {
    print("손쉬운 사용이 없는 러너라 크기 · 작은 창은 못 봤어요")
    exit(0)
}
// 오른쪽 아래 모서리를 끌어서 가장 작게
press(CGPoint(x: first.maxX - 1, y: first.maxY - 1), to: CGPoint(x: first.minX + 300, y: first.minY + 300))
shot("small")
check("가장 작게", big().map { abs($0.width - 480) < 3 && $0.height >= 460 && $0.height < 500 } ?? false)
if let data = ProcessInfo.processInfo.environment["SXS_DATA_DIR"], let text = try? String(contentsOfFile: data + "/settings.json", encoding: .utf8) {
    let kept = text.range(of: "480") != nil
    print("\(kept ? "" : "FAIL ")기억한 크기: \(text.split(separator: "\n").filter { $0.lowercased().contains("width") || $0.lowercased().contains("height") }.joined())")
    if !kept { failed += 1 }
}
// 제목 줄 오른쪽 위의 작은 창 단추 (키 화면에서는 단추가 없다 → 눌러도 큰 창 그대로)
let locked = ProcessInfo.processInfo.environment["SXS_EXPECT_LOCKED"] == "1"
if let now = big() {
    press(CGPoint(x: now.maxX - 7 - 4 - 10 - 14, y: now.minY + 7 + 8 + 14))
    usleep(1_000_000)
    shot("mini")
    if locked { check("키 화면이라 작은 창 없음", small() == nil && big() != nil) }
    else { check("작은 창", small() != nil && big() == nil) }
}
if let mini = small() {
    // 끌어서 옮기기 → 크게 열기
    press(CGPoint(x: mini.minX + 30, y: mini.midY), to: CGPoint(x: mini.minX - 170, y: mini.midY + 120))
    check("작은 창 옮기기", small().map { abs($0.minX - mini.minX + 200) < 6 && abs($0.minY - mini.minY - 120) < 6 } ?? false)
    if let moved = small() { press(CGPoint(x: moved.maxX - 10 - 28 - 14, y: moved.midY)) }
    usleep(1_500_000)
    check("크게 열기", small() == nil && big() != nil)
    shot("mini-back")
}
exit(failed == 0 ? 0 : 5)
