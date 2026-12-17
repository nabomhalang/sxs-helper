import Foundation

/// 엔터 한 번에 대한 판단 결과.
public enum SendVerdict: String, Codable, Sendable {
    /// 눌렀다 (눌러도 된다).
    case press
    /// 이 앱에 발송 버튼 자리를 지정하지 않았다.
    case noSpot
    /// 옛 꼴로 저장된 자리 — 다시 지정해야 한다.
    case outdated
    /// 게임 그림이 그려지는 곳을 못 찾았다.
    case noScreen
    /// 그 자리 그림이 지정할 때와 다르다 (채팅창이 닫혀 있거나 다른 화면).
    case different
    /// 엔터를 누른 창이 이제 맨 앞에 없다.
    case notFront
    /// 화면 기록 · 손쉬운 사용 권한이 없다.
    case noPermission
    /// 우리 작은 창이 발송 버튼을 가리고 있다 (누르면 작은 창이 눌린다).
    case covered
    /// 찍거나 누르다가 오류.
    case error
}

/// 판단 하나: 결과 · 누를 자리(그림 픽셀) · 그림 차이.
public struct SendCheck: Equatable, Sendable {
    public var verdict: SendVerdict
    public var x: Int
    public var y: Int
    public var diff: Double

    public init(_ verdict: SendVerdict, x: Int = 0, y: Int = 0, diff: Double = 0) {
        self.verdict = verdict
        self.x = x
        self.y = y
        self.diff = diff
    }
}

/// 창의 「최근」 줄에 보일 말 (해요체).
public func sendNote(_ verdict: SendVerdict, app: String) -> String {
    switch verdict {
    case .press: return "보냈어요"
    case .noSpot: return "\(app) 발송 버튼을 아직 지정하지 않았어요"
    case .outdated: return "발송 버튼을 한 번 다시 지정해 주세요"
    case .noScreen: return "게임 화면을 못 찾아서 안 눌렀어요"
    case .different: return "채팅창이 안 열려 있어서 안 눌렀어요"
    case .notFront: return "게임 창이 앞에 없어서 안 눌렀어요"
    case .noPermission: return "권한이 없어서 안 눌렀어요 · 위에서 허용해 주세요"
    case .covered: return "작은 창이 발송 버튼을 가려서 안 눌렀어요 · 옮겨 주세요"
    case .error: return "화면을 찍거나 누르다가 오류가 났어요"
    }
}

/// 발송 버튼 자리 하나: 게임 그림 안의 비율 자리 · 지정할 때의 게임 그림 크기 · 둘레 그림(12×12 RGB 를 base64 로) · 게임 그림 비율 · 꼴 판 · 앱 이름.
public struct SendSpot: Codable, Equatable, Sendable {
    public var x: Double
    public var y: Double
    public var width: Int
    public var height: Int
    public var patch: String
    public var aspect: Double
    public var version: Int
    /// 사람이 읽는 앱 이름 (블루스택 에어 · MuMu …).
    public var app: String

    public init(x: Double, y: Double, width: Int, height: Int, patch: String, aspect: Double, version: Int = SendGate.spotVersion, app: String) {
        self.x = x
        self.y = y
        self.width = width
        self.height = height
        self.patch = patch
        self.aspect = aspect
        self.version = version
        self.app = app
    }

    public func patchBytes() -> [UInt8] { Data(base64Encoded: patch).map { [UInt8]($0) } ?? [] }
}

/// 엔터로 보내기의 판단 (창 · 키보드와 상관없는 부분). 누르는 것은 이 판단이 press 일 때만.
/// 자리는 게임 그림 안의 비율, 그림은 게임 그림 높이에 맞춘 둘레를 12×12 로 줄인 것 → 창 크기 · 전체 화면이 바뀌어도 같은 자리 · 같은 그림.
/// 게임 그림 자리를 조금 잘못 잡아도(제목 줄 · 옆 단추 줄) 예상 자리 둘레를 찾아서 가장 비슷한 곳을 누른다.
public enum SendGate {
    public static let spotVersion = 2
    /// 줄인 그림 한 변.
    public static let grid = 12
    public static let patchBytes = grid * grid * 3
    /// 찍는 둘레 한 변 = 게임 그림 높이 × 이 값.
    public static let regionRatio = 0.03
    /// 그림 차이(0~255 평균) 허용치. 넘으면 안 누른다.
    public static let maxDiff = 28.0
    /// 엔터가 게임에 닿고 한글 마지막 글자가 확정될 시간 (ms).
    public static let delayMs = 250
    /// 이 안에 다시 눌린 엔터는 무시 (ms).
    public static let repeatMs = 400
    /// 게임 그림이 이보다 작으면 못 찾은 것으로 본다.
    public static let minScreen = 120
    /// 예상 자리 둘레를 찾는 거리 = 게임 그림 높이 × 이 값.
    public static let searchRatio = 0.04
    /// 둘레 크기도 이만큼 바꿔 가며 찾는다.
    public static let searchScales = [0.94, 1.0, 1.06]

    /// 두 그림(RGB 바이트)의 평균 차이. 길이가 다르거나 비었으면 999.
    public static func diff(_ a: [UInt8], _ b: [UInt8]) -> Double {
        guard !a.isEmpty, a.count == b.count else { return 999 }
        var sum = 0
        for i in 0..<a.count { sum += abs(Int(a[i]) - Int(b[i])) }
        return Double(sum) / Double(a.count)
    }

    /// 게임 그림 높이에 맞춘 찍을 둘레 한 변 (12 보다 작지 않게).
    public static func regionSide(_ screenHeight: Int) -> Int { max(grid, Int((Double(screenHeight) * regionRatio).rounded())) }

    /// (cx, cy) 가운데 한 변 side 둘레 — 그림 밖으로 나가면 안쪽으로 민다. 그림이 side 보다 작으면 nil.
    public static func region(_ cx: Int, _ cy: Int, side: Int, in area: PixelRect) -> PixelRect? {
        guard side >= grid, area.width >= side, area.height >= side else { return nil }
        let left = min(max(cx - side / 2, area.x), area.maxX - side)
        let top = min(max(cy - side / 2, area.y), area.maxY - side)
        return PixelRect(x: left, y: top, width: side, height: side)
    }

    /// 그 둘레를 12×12 로 줄인다 (칸마다 평균).
    public static func shrink(_ image: RGBImage, _ region: PixelRect) -> [UInt8] {
        guard region.width >= grid, region.width == region.height, image.bounds.intersection(region) == region else { return [] }
        return shrink(Integral(image, region), region)
    }

    static func shrink(_ table: Integral, _ region: PixelRect) -> [UInt8] {
        let side = region.width
        var output = [UInt8](repeating: 0, count: patchBytes)
        for gy in 0..<grid {
            let y0 = gy * side / grid, y1 = max(y0 + 1, (gy + 1) * side / grid)
            for gx in 0..<grid {
                let x0 = gx * side / grid, x1 = max(x0 + 1, (gx + 1) * side / grid)
                let n = (x1 - x0) * (y1 - y0)
                let (r, g, b) = table.sum(region.x + x0, region.y + y0, region.x + x1, region.y + y1)
                let o = (gy * grid + gx) * 3
                output[o] = UInt8(r / n)
                output[o + 1] = UInt8(g / n)
                output[o + 2] = UInt8(b / n)
            }
        }
        return output
    }

    /// 마우스 자리(그림 픽셀)를 게임 그림 안의 비율로 바꿔 저장할 꼴로. 게임 그림 밖이거나 너무 작으면 nil.
    public static func spot(cursorX: Int, cursorY: Int, screen: PixelRect, image: RGBImage, app: String) -> SendSpot? {
        guard screen.width >= minScreen, screen.height >= minScreen, screen.contains(cursorX, cursorY),
              let area = screen.intersection(image.bounds),
              let region = region(cursorX, cursorY, side: regionSide(screen.height), in: area) else { return nil }
        let patch = shrink(image, region)
        guard patch.count == patchBytes else { return nil }
        return SendSpot(
            x: Double(cursorX - screen.x) / Double(screen.width),
            y: Double(cursorY - screen.y) / Double(screen.height),
            width: screen.width, height: screen.height,
            patch: Data(patch).base64EncodedString(),
            aspect: screen.aspect, app: app)
    }

    /// 저장한 자리를 그 게임 그림의 그림 픽셀로.
    public static func point(_ spot: SendSpot, _ screen: PixelRect) -> (x: Int, y: Int) {
        (screen.x + Int((spot.x * Double(screen.width)).rounded()), screen.y + Int((spot.y * Double(screen.height)).rounded()))
    }

    /// 지금 그림에서 게임 그림일 만한 자리들: 검은 띠를 뺀 자리(비율이 비슷하면) · 저장한 비율로 가운데 맞춘 자리 · 그리는 곳 그대로.
    public static func screens(for spot: SendSpot, image: RGBImage, host: PixelRect) -> [PixelRect] {
        var list: [PixelRect] = []
        func add(_ rect: PixelRect) {
            if rect.width >= minScreen, rect.height >= minScreen, !list.contains(rect) { list.append(rect) }
        }
        if let found = GameArea.findContent(image, in: host), abs(found.aspect - spot.aspect) / spot.aspect < 0.08 { add(found) }
        add(GameArea.fit(host, aspect: spot.aspect))
        add(host)
        return list
    }

    /// 누를지 판단한다. image 는 게임 창을 찍은 그림, host 는 그 안의 게임을 그리는 곳 (그림 픽셀).
    public static func check(_ spot: SendSpot?, image: RGBImage, host: PixelRect?) -> SendCheck {
        guard let spot else { return SendCheck(.noSpot) }
        guard spot.version == spotVersion, spot.aspect > 0 else { return SendCheck(.outdated) }
        let wanted = spot.patchBytes()
        guard let host, let area = host.intersection(image.bounds), area.width >= minScreen, area.height >= minScreen else {
            return SendCheck(.noScreen)
        }
        guard wanted.count == patchBytes else { return SendCheck(.different, diff: 999) }
        var best = SendCheck(.different, diff: 999)
        for screen in screens(for: spot, image: image, host: area) {
            let found = search(spot, wanted, image, screen)
            if found.diff < best.diff - 0.5 { best = found }
            if best.diff <= 8 { break }      // 거의 같으면 더 안 찾는다
        }
        if best.diff <= maxDiff { best.verdict = .press }
        return best
    }

    /// 한 게임 그림 자리에서 예상 자리 둘레를 찾는다.
    static func search(_ spot: SendSpot, _ wanted: [UInt8], _ image: RGBImage, _ screen: PixelRect) -> SendCheck {
        let (cx, cy) = point(spot, screen)
        let baseSide = regionSide(screen.height)
        let radius = max(3, Int((Double(screen.height) * searchRatio).rounded()))
        var sides: [Int] = []
        for scale in searchScales {
            let side = max(grid, Int((Double(baseSide) * scale).rounded()))
            if !sides.contains(side) { sides.append(side) }
        }
        let reach = radius + (sides.max() ?? baseSide)
        guard let area = PixelRect(x: cx - reach, y: cy - reach, width: reach * 2 + 1, height: reach * 2 + 1).intersection(image.bounds) else {
            return SendCheck(.different, diff: 999)
        }
        let table = Integral(image, area)
        func score(_ x: Int, _ y: Int, _ side: Int) -> Double {
            guard let region = region(x, y, side: side, in: area) else { return 999 }
            return diff(shrink(table, region), wanted)
        }
        // 예상 자리가 먼저 · 더 나은 곳이 있을 때만 옮긴다
        var best = (diff: score(cx, cy, baseSide), x: cx, y: cy, side: baseSide)
        func consider(_ x: Int, _ y: Int, _ side: Int) {
            let d = score(x, y, side)
            if d < best.diff - 0.5 { best = (d, x, y, side) }
        }
        let step = radius > 24 ? 2 : 1
        for side in sides {
            for dy in stride(from: -radius, through: radius, by: step) {
                for dx in stride(from: -radius, through: radius, by: step) { consider(cx + dx, cy + dy, side) }
            }
        }
        if step > 1 {
            let (bx, by, bs) = (best.x, best.y, best.side)
            for dy in -1...1 { for dx in -1...1 { consider(bx + dx, by + dy, bs) } }
        }
        return SendCheck(.different, x: best.x, y: best.y, diff: best.diff)
    }
}

/// 키 신호 하나가 「보내는 엔터」 인지 거른다: 엔터 · 숫자판 엔터만, ⌘ ⌥ ⌃ 와 같이 누른 것 · 꾹 눌러 반복 · 다른 프로그램이 넣은 것 · 400ms 안에 다시 누른 것은 무시.
public struct EnterFilter: Sendable {
    public static let returnKey: UInt16 = 36
    public static let keypadEnter: UInt16 = 76
    private var last: Double = -1_000_000

    public init() {}

    public mutating func accept(keyCode: UInt16, isRepeat: Bool, withModifier: Bool, injected: Bool, nowMs: Double) -> Bool {
        guard keyCode == Self.returnKey || keyCode == Self.keypadEnter, !isRepeat, !withModifier, !injected else { return false }
        if nowMs - last < Double(SendGate.repeatMs) { return false }
        last = nowMs
        return true
    }
}

/// 이름만 보고 게임 · 에뮬레이터 앱 같은지 (지정 안 한 앱에서 엔터를 눌렀을 때 「아직 지정 안 했어요」 를 알려 줄지).
public enum GameApps {
    public static func looksLikeGame(name: String?, bundle: String?) -> Bool {
        let text = ((name ?? "") + " " + (bundle ?? "")).lowercased()
        return ["bluestacks", "mumu", "nemu", "ldplayer", "sword", "소드"].contains { text.contains($0) }
    }
}
