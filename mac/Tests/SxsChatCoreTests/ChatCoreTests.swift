import CoreGraphics
import Foundation
import XCTest
@testable import SxsChatCore

/// 지어낸 게임 화면: 게임 그림 안의 비율로 색이 정해져서 크기가 바뀌어도 같은 모습.
/// 오른쪽 아래(가로 0.88~0.98 · 세로 0.86~0.94)에 흰 발송 버튼 · 그 안에 파란 네모 (채팅창이 열렸을 때만).
private func scene(width: Int, height: Int, content: PixelRect, titleBar: Int = 0, chatOpen: Bool = true) -> RGBImage {
    var image = RGBImage(width: width, height: height, fill: 0)
    if titleBar > 0 { image.fill(PixelRect(x: content.x, y: content.y - titleBar, width: content.width, height: titleBar), gray: 200) }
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

/// 버튼 가운데 (그림 픽셀).
private func buttonCenter(_ content: PixelRect) -> (Int, Int) {
    (content.x + Int(0.93 * Double(content.width)), content.y + Int(0.90 * Double(content.height)))
}

private func raw(_ value: UInt8, _ side: Int) -> RGBImage { RGBImage(width: side, height: side, fill: value) }

final class GameAreaTests: XCTestCase {
    func test비율이_같으면_그대로() {
        let host = PixelRect(x: 3, y: 30, width: 1077, height: 606)
        XCTAssertEqual(GameArea.fit(host, aspect: 1077.0 / 606), host)
    }

    func test세로_전체_화면이면_위아래_띠를_뺀다() {
        let fit = GameArea.fit(PixelRect(x: 0, y: 0, width: 1080, height: 1920), aspect: 16.0 / 9)
        XCTAssertEqual(fit, PixelRect(x: 0, y: (1920 - 608) / 2, width: 1080, height: 608))
    }

    func test넓은_전체_화면이면_좌우_띠를_뺀다() {
        let fit = GameArea.fit(PixelRect(x: 0, y: 0, width: 2560, height: 1080), aspect: 16.0 / 9)
        XCTAssertEqual(fit, PixelRect(x: (2560 - 1920) / 2, y: 0, width: 1920, height: 1080))
    }

    func test찍은_그림에서_검은_띠를_찾는다() {
        var image = RGBImage(width: 108, height: 192)
        image.fill(PixelRect(x: 0, y: 65, width: 108, height: 61), gray: 90)
        XCTAssertEqual(GameArea.findContent(image, in: image.bounds), PixelRect(x: 0, y: 65, width: 108, height: 61))
    }

    func test좌우_띠도_찾는다() {
        var image = RGBImage(width: 256, height: 108)
        image.fill(PixelRect(x: 32, y: 0, width: 192, height: 108), gray: 90)
        XCTAssertEqual(GameArea.findContent(image, in: image.bounds), PixelRect(x: 32, y: 0, width: 192, height: 108))
    }

    func test그리는_곳_안에서만_찾는다() {
        // 제목 줄(밝음) 아래 그리는 곳 → 그 안의 띠만 뺀다
        var image = RGBImage(width: 200, height: 160)
        image.fill(PixelRect(x: 0, y: 0, width: 200, height: 28), gray: 200)
        image.fill(PixelRect(x: 0, y: 40, width: 200, height: 100), gray: 90)
        XCTAssertEqual(GameArea.findContent(image, in: PixelRect(x: 0, y: 28, width: 200, height: 132)), PixelRect(x: 0, y: 40, width: 200, height: 100))
        XCTAssertEqual(GameArea.findContent(image, in: image.bounds), PixelRect(x: 0, y: 0, width: 200, height: 140))
    }

    func test띠가_없으면_그대로() {
        let image = RGBImage(width: 160, height: 90, fill: 90)
        XCTAssertEqual(GameArea.findContent(image, in: image.bounds), image.bounds)
    }

    func test가장자리에_조금만_밝아도_띠가_아니다() {
        var image = RGBImage(width: 160, height: 90)
        image.fill(PixelRect(x: 0, y: 10, width: 160, height: 70), gray: 90)
        image.fill(PixelRect(x: 0, y: 0, width: 160, height: 1), r: 40, g: 0, b: 0)
        XCTAssertEqual(GameArea.findContent(image, in: image.bounds), PixelRect(x: 0, y: 0, width: 160, height: 80))
    }

    func test거의_다_검으면_못_찾은_것() {
        var image = RGBImage(width: 160, height: 90)
        image.fill(PixelRect(x: 70, y: 40, width: 10, height: 10), gray: 90)
        XCTAssertNil(GameArea.findContent(image, in: image.bounds))
        XCTAssertNil(GameArea.findContent(image, in: PixelRect(x: 500, y: 500, width: 10, height: 10)))
    }

    func test비율_이름() {
        XCTAssertEqual(GameArea.aspectLabel(1077.0 / 606), "16:9")
        XCTAssertEqual(GameArea.aspectLabel(1080.0 / 1920), "9:16")
        XCTAssertEqual(GameArea.aspectLabel(1.6), "16:10")
        XCTAssertEqual(GameArea.aspectLabel(1.234), "1.23")
    }
}

final class ShrinkTests: XCTestCase {
    func test차이() {
        XCTAssertEqual(SendGate.diff([80, 80], [80, 80]), 0)
        XCTAssertEqual(SendGate.diff([80, 80], [110, 110]), 30)
        XCTAssertEqual(SendGate.diff([80], [80, 80]), 999)
        XCTAssertEqual(SendGate.diff([], []), 999)
    }

    func test찍는_둘레는_게임_그림_높이에_맞춘다() {
        XCTAssertEqual(SendGate.regionSide(606), 18)
        XCTAssertEqual(SendGate.regionSide(200), SendGate.grid)
        XCTAssertEqual(SendGate.regionSide(1080), 32)
    }

    func test한_색은_줄여도_그_색() {
        for side in [12, 18, 32] {
            XCTAssertEqual(SendGate.shrink(raw(77, side), PixelRect(x: 0, y: 0, width: side, height: side)), [UInt8](repeating: 77, count: SendGate.patchBytes))
        }
    }

    func test크기가_달라도_같은_모양이면_같은_그림() {
        func half(_ side: Int) -> [UInt8] {
            var image = RGBImage(width: side, height: side)
            image.fill(PixelRect(x: side / 2, y: 0, width: side - side / 2, height: side), gray: 255)
            return SendGate.shrink(image, image.bounds)
        }
        XCTAssertEqual(SendGate.diff(half(18), half(36)), 0)
    }

    func test그림_밖이거나_작으면_빈_것() {
        XCTAssertEqual(SendGate.shrink(raw(1, 20), PixelRect(x: 10, y: 10, width: 18, height: 18)), [])
        XCTAssertEqual(SendGate.shrink(raw(1, 8), PixelRect(x: 0, y: 0, width: 8, height: 8)), [])
    }

    func test둘레는_그림_안으로_민다() {
        let area = PixelRect(x: 0, y: 0, width: 100, height: 100)
        XCTAssertEqual(SendGate.region(50, 50, side: 18, in: area), PixelRect(x: 41, y: 41, width: 18, height: 18))
        XCTAssertEqual(SendGate.region(98, 2, side: 18, in: area), PixelRect(x: 82, y: 0, width: 18, height: 18))
        XCTAssertNil(SendGate.region(5, 5, side: 18, in: PixelRect(x: 0, y: 0, width: 10, height: 10)))
    }
}

final class SpotTests: XCTestCase {
    let window = PixelRect(x: 0, y: 0, width: 1077, height: 606)

    func test마우스_자리를_게임_그림_안_비율로_저장() {
        let image = scene(width: 1077, height: 606, content: window)
        let spot = SendGate.spot(cursorX: 1000, cursorY: 570, screen: window, image: image, app: "블루스택 에어")!
        XCTAssertEqual(spot.x, 1000.0 / 1077, accuracy: 1e-9)
        XCTAssertEqual(spot.y, 570.0 / 606, accuracy: 1e-9)
        XCTAssertEqual(spot.width, 1077)
        XCTAssertEqual(spot.height, 606)
        XCTAssertEqual(spot.aspect, 1077.0 / 606, accuracy: 1e-9)
        XCTAssertEqual(spot.version, SendGate.spotVersion)
        XCTAssertEqual(spot.app, "블루스택 에어")
        XCTAssertEqual(spot.patchBytes().count, SendGate.patchBytes)
    }

    func test게임_그림_밖이면_저장하지_않는다() {
        let image = scene(width: 1077, height: 606, content: window)
        let inner = PixelRect(x: 10, y: 10, width: 1000, height: 560)
        for (x, y) in [(9, 100), (1010, 100), (100, 9), (100, 570)] {
            XCTAssertNil(SendGate.spot(cursorX: x, cursorY: y, screen: inner, image: image, app: "a"))
        }
        XCTAssertNil(SendGate.spot(cursorX: 10, cursorY: 10, screen: PixelRect(x: 0, y: 0, width: 100, height: 60), image: image, app: "a"))
    }
}

final class CheckTests: XCTestCase {
    /// 창 모드에서 지정 (제목 줄 28 은 게임 그림 위 — 그리는 곳을 못 찾아 창 전체로 지정한 경우까지).
    private func calibrate(titleIncluded: Bool) -> SendSpot {
        let content = PixelRect(x: 0, y: 28, width: 640, height: 360)
        let image = scene(width: 640, height: 388, content: content, titleBar: 28)
        let host = titleIncluded ? image.bounds : content
        let screen = GameArea.findContent(image, in: host)!
        XCTAssertEqual(screen, host)
        let (bx, by) = buttonCenter(content)
        return SendGate.spot(cursorX: bx, cursorY: by, screen: screen, image: image, app: "블루스택 에어")!
    }

    private func assertPress(_ check: SendCheck, near content: PixelRect, file: StaticString = #filePath, line: UInt = #line) {
        XCTAssertEqual(check.verdict, .press, "diff \(check.diff)", file: file, line: line)
        let (bx, by) = buttonCenter(content)
        // 버튼(가로 10% · 세로 8%) 안쪽을 누른다
        XCTAssertLessThan(abs(check.x - bx), Int(Double(content.width) * 0.04), file: file, line: line)
        XCTAssertLessThan(abs(check.y - by), Int(Double(content.height) * 0.03), file: file, line: line)
    }

    func test같은_크기면_같은_자리() {
        let spot = calibrate(titleIncluded: false)
        let content = PixelRect(x: 0, y: 28, width: 640, height: 360)
        let check = SendGate.check(spot, image: scene(width: 640, height: 388, content: content, titleBar: 28), host: content)
        assertPress(check, near: content)
        XCTAssertLessThan(check.diff, 3)
    }

    func test창을_키워도_같은_자리() {
        let spot = calibrate(titleIncluded: false)
        let content = PixelRect(x: 0, y: 28, width: 1600, height: 900)
        assertPress(SendGate.check(spot, image: scene(width: 1600, height: 928, content: content, titleBar: 28), host: content), near: content)
    }

    func test세로_전체_화면_띠_안에서도_같은_자리() {
        let spot = calibrate(titleIncluded: false)
        let content = PixelRect(x: 0, y: 656, width: 1080, height: 608)
        let image = scene(width: 1080, height: 1920, content: content)
        assertPress(SendGate.check(spot, image: image, host: image.bounds), near: content)
    }

    func test제목_줄까지_지정해도_창을_키우면_찾는다() {
        let spot = calibrate(titleIncluded: true)
        let content = PixelRect(x: 0, y: 28, width: 1600, height: 900)
        let image = scene(width: 1600, height: 928, content: content, titleBar: 28)
        assertPress(SendGate.check(spot, image: image, host: image.bounds), near: content)
    }

    func test제목_줄까지_지정해도_전체_화면에서_찾는다() {
        let spot = calibrate(titleIncluded: true)
        // 맥북 16:10 화면 전체 → 위아래 띠 · 제목 줄 없음
        let content = PixelRect(x: 0, y: 50, width: 1440, height: 810)
        let image = scene(width: 1440, height: 910, content: content)
        assertPress(SendGate.check(spot, image: image, host: image.bounds), near: content)
    }

    func test채팅창이_닫혀_있으면_안_누른다() {
        let spot = calibrate(titleIncluded: true)
        let content = PixelRect(x: 0, y: 28, width: 1600, height: 900)
        let image = scene(width: 1600, height: 928, content: content, titleBar: 28, chatOpen: false)
        let check = SendGate.check(spot, image: image, host: image.bounds)
        XCTAssertEqual(check.verdict, .different)
        XCTAssertGreaterThan(check.diff, SendGate.maxDiff)
    }

    func test버튼이_멀리_옮겨졌으면_안_누른다() {
        // 찾는 거리(높이 4%) 밖으로 옮긴 화면
        let spot = calibrate(titleIncluded: false)
        let content = PixelRect(x: 0, y: 28, width: 640, height: 360)
        let image = scene(width: 640, height: 388, content: content, titleBar: 28)
        var moved = RGBImage(width: 640, height: 388, fill: 0)
        for y in 0..<388 { for x in 0..<640 {
            let sx = min(639, x + 60), i = moved.index(x, y), j = image.index(sx, y)
            moved.pixels[i] = image.pixels[j]; moved.pixels[i + 1] = image.pixels[j + 1]; moved.pixels[i + 2] = image.pixels[j + 2]
        } }
        moved.fill(PixelRect(x: 560, y: 340, width: 80, height: 48), gray: 120)
        XCTAssertEqual(SendGate.check(spot, image: moved, host: content).verdict, .different)
    }

    func test자리가_없으면_지정_안_함() {
        XCTAssertEqual(SendGate.check(nil, image: raw(0, 200), host: PixelRect(x: 0, y: 0, width: 200, height: 200)).verdict, .noSpot)
    }

    func test옛_꼴은_다시_지정() {
        var spot = calibrate(titleIncluded: false)
        spot.version = 0
        XCTAssertEqual(SendGate.check(spot, image: raw(0, 200), host: PixelRect(x: 0, y: 0, width: 200, height: 200)).verdict, .outdated)
    }

    func test그리는_곳이_없거나_작으면_못_찾음() {
        let spot = calibrate(titleIncluded: false)
        XCTAssertEqual(SendGate.check(spot, image: raw(0, 200), host: nil).verdict, .noScreen)
        XCTAssertEqual(SendGate.check(spot, image: raw(0, 200), host: PixelRect(x: 0, y: 0, width: 80, height: 80)).verdict, .noScreen)
    }

    func test저장한_그림이_깨졌으면_안_누른다() {
        var spot = calibrate(titleIncluded: false)
        spot.patch = "이건 base64 가 아님"
        let content = PixelRect(x: 0, y: 28, width: 640, height: 360)
        let check = SendGate.check(spot, image: scene(width: 640, height: 388, content: content, titleBar: 28), host: content)
        XCTAssertEqual(check.verdict, .different)
        XCTAssertEqual(check.diff, 999)
    }

    func test결과_말() {
        XCTAssertEqual(sendNote(.press, app: "a"), "보냈어요")
        XCTAssertEqual(sendNote(.noSpot, app: "블루스택 에어"), "블루스택 에어 발송 버튼을 아직 지정하지 않았어요")
        XCTAssertEqual(sendNote(.different, app: "a"), "채팅창이 안 열려 있어서 안 눌렀어요")
        XCTAssertEqual(sendNote(.covered, app: "a"), "작은 창이 발송 버튼을 가려서 안 눌렀어요 · 옮겨 주세요")
    }
}

final class EnterFilterTests: XCTestCase {
    func test엔터만_받는다() {
        var f = EnterFilter()
        XCTAssertTrue(f.accept(keyCode: 36, isRepeat: false, withModifier: false, injected: false, nowMs: 1000))
        XCTAssertTrue(f.accept(keyCode: 76, isRepeat: false, withModifier: false, injected: false, nowMs: 2000))
        XCTAssertFalse(f.accept(keyCode: 49, isRepeat: false, withModifier: false, injected: false, nowMs: 3000))
    }

    func test반복_보조키_넣은_것은_무시() {
        var f = EnterFilter()
        XCTAssertFalse(f.accept(keyCode: 36, isRepeat: true, withModifier: false, injected: false, nowMs: 1000))
        XCTAssertFalse(f.accept(keyCode: 36, isRepeat: false, withModifier: true, injected: false, nowMs: 2000))
        XCTAssertFalse(f.accept(keyCode: 36, isRepeat: false, withModifier: false, injected: true, nowMs: 3000))
        XCTAssertTrue(f.accept(keyCode: 36, isRepeat: false, withModifier: false, injected: false, nowMs: 4000))
    }

    func test400ms_안에_다시_누르면_무시() {
        var f = EnterFilter()
        XCTAssertTrue(f.accept(keyCode: 36, isRepeat: false, withModifier: false, injected: false, nowMs: 1000))
        XCTAssertFalse(f.accept(keyCode: 36, isRepeat: false, withModifier: false, injected: false, nowMs: 1399))
        XCTAssertTrue(f.accept(keyCode: 36, isRepeat: false, withModifier: false, injected: false, nowMs: 1800))
    }

    func test게임_이름() {
        XCTAssertTrue(GameApps.looksLikeGame(name: "BlueStacks Air", bundle: nil))
        XCTAssertTrue(GameApps.looksLikeGame(name: "MuMuPlayer Pro", bundle: "com.netease.mumu.nemux"))
        XCTAssertTrue(GameApps.looksLikeGame(name: "소드 x 스태프", bundle: nil))
        XCTAssertFalse(GameApps.looksLikeGame(name: "메모", bundle: "com.apple.Notes"))
        XCTAssertFalse(GameApps.looksLikeGame(name: nil, bundle: nil))
    }
}

final class KoreanBarTests: XCTestCase {
    private let screen = CGRect(x: 0, y: 25, width: 1728, height: 1060)

    func test보낼_글을_한_줄로() {
        XCTAssertEqual(KoreanBarPlan.clean("  안녕하세요 \n 반가워요 "), "안녕하세요   반가워요")
        XCTAssertEqual(KoreanBarPlan.clean("ㅎㅇ"), "ㅎㅇ")
        XCTAssertNil(KoreanBarPlan.clean(" \n "))
        XCTAssertNil(KoreanBarPlan.clean(""))
    }

    func test창_아래에_자리가_있으면_바로_아래_가운데() {
        let game = CGRect(x: 200, y: 100, width: 1000, height: 600)
        let p = KoreanBarPlan.origin(game: game, screen: screen)
        XCTAssertEqual(p, CGPoint(x: 700 - KoreanBarPlan.size.width / 2, y: 708))
    }

    func test전체_화면이면_창_안_위쪽() {
        let game = CGRect(x: 0, y: 0, width: 1728, height: 1117)
        let p = KoreanBarPlan.origin(game: game, screen: screen)
        XCTAssertTrue(CGRect(origin: p, size: KoreanBarPlan.size).minY < 200)
        XCTAssertTrue(screen.contains(CGRect(origin: p, size: KoreanBarPlan.size)))
    }

    func test구석에_걸친_창이어도_화면_안() {
        for game in [CGRect(x: -700, y: 900, width: 800, height: 450), CGRect(x: 1600, y: -50, width: 800, height: 450), CGRect(x: 100, y: 1000, width: 200, height: 120)] {
            let box = CGRect(origin: KoreanBarPlan.origin(game: game, screen: screen), size: KoreanBarPlan.size)
            XCTAssertTrue(screen.contains(box), "\(game) → \(box)")
        }
    }

    func test최근_줄의_말() {
        XCTAssertEqual(barNote(.press, app: "BlueStacks"), "한글 입력칸에서 보냈어요")
        XCTAssertTrue(barNote(.different, app: "BlueStacks").hasPrefix("붙여 넣었지만"))
    }
}

final class SettingsTests: XCTestCase {
    private func temp() -> URL {
        FileManager.default.temporaryDirectory.appendingPathComponent("sxs-chat-\(UUID().uuidString)").appendingPathComponent("mac-chat.json")
    }

    func test저장하고_다시_읽는다() throws {
        let store = SettingsStore(url: temp())
        let spot = SendSpot(x: 0.9, y: 0.8, width: 640, height: 360, patch: Data([1, 2, 3]).base64EncodedString(), aspect: 16.0 / 9, app: "블루스택 에어")
        let settings = ChatSettings(enterSend: true, koreanBar: true, spots: ["com.bluestacks.air": spot])
        try store.save(settings)
        XCTAssertEqual(store.load(), settings)
    }

    func test없으면_기본값() {
        XCTAssertEqual(SettingsStore(url: temp()).load(), ChatSettings())
    }

    func test깨졌으면_기본값_그리고_옆에_남긴다() throws {
        let url = temp()
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data("{ 깨짐".utf8).write(to: url)
        XCTAssertEqual(SettingsStore(url: url).load(), ChatSettings())
        XCTAssertTrue(FileManager.default.fileExists(atPath: url.appendingPathExtension("bad").path))
    }

    func test빠진_칸은_기본값() throws {
        let url = temp()
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(#"{"enterSend": true}"#.utf8).write(to: url)
        XCTAssertEqual(SettingsStore(url: url).load(), ChatSettings(enterSend: true))
    }

    func test자료_폴더() {
        XCTAssertEqual(SettingsStore.defaultURL(environment: ["SXS_DATA_DIR": "/tmp/x"]).path, "/tmp/x/mac-chat.json")
        XCTAssertTrue(SettingsStore.defaultURL(environment: [:]).path.hasSuffix("SxsHelper/mac-chat.json"))
    }
}
