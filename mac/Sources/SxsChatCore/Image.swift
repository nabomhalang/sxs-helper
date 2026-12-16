/// 화면 그림 안의 네모 (그림 픽셀 · 왼쪽 위가 0,0).
public struct PixelRect: Equatable, Codable, Sendable, CustomStringConvertible {
    public var x: Int
    public var y: Int
    public var width: Int
    public var height: Int

    public init(x: Int, y: Int, width: Int, height: Int) {
        self.x = x
        self.y = y
        self.width = width
        self.height = height
    }

    public var maxX: Int { x + width }
    public var maxY: Int { y + height }
    public var aspect: Double { height > 0 ? Double(width) / Double(height) : 0 }

    public func contains(_ px: Int, _ py: Int) -> Bool { px >= x && py >= y && px < maxX && py < maxY }

    /// 겹치는 곳 (없으면 nil).
    public func intersection(_ other: PixelRect) -> PixelRect? {
        let left = max(x, other.x), top = max(y, other.y)
        let right = min(maxX, other.maxX), bottom = min(maxY, other.maxY)
        return right > left && bottom > top ? PixelRect(x: left, y: top, width: right - left, height: bottom - top) : nil
    }

    public var description: String { "\(x),\(y) \(width)x\(height)" }
}

/// RGB 그림 (한 줄 width*3 · 왼쪽 위부터).
public struct RGBImage: Sendable {
    public let width: Int
    public let height: Int
    public var pixels: [UInt8]

    public init(width: Int, height: Int, pixels: [UInt8]) {
        precondition(width >= 0 && height >= 0 && pixels.count == width * height * 3, "RGB 그림 길이가 안 맞아요")
        self.width = width
        self.height = height
        self.pixels = pixels
    }

    /// 한 색으로 채운 그림.
    public init(width: Int, height: Int, fill: UInt8 = 0) {
        self.init(width: width, height: height, pixels: [UInt8](repeating: fill, count: width * height * 3))
    }

    public var bounds: PixelRect { PixelRect(x: 0, y: 0, width: width, height: height) }

    @inline(__always) public func index(_ x: Int, _ y: Int) -> Int { (y * width + x) * 3 }

    /// 네모 하나를 한 색으로 (시험 · 지어낸 화면용).
    public mutating func fill(_ rect: PixelRect, r: UInt8, g: UInt8, b: UInt8) {
        guard let clip = rect.intersection(bounds) else { return }
        for yy in clip.y..<clip.maxY {
            for xx in clip.x..<clip.maxX {
                let i = index(xx, yy)
                pixels[i] = r
                pixels[i + 1] = g
                pixels[i + 2] = b
            }
        }
    }

    public mutating func fill(_ rect: PixelRect, gray: UInt8) { fill(rect, r: gray, g: gray, b: gray) }
}

/// 그림 일부의 칸 합을 빨리 구하는 누적 표 (근처를 여러 번 찾을 때).
struct Integral {
    let origin: PixelRect
    private let stride: Int
    private var r: [Int]
    private var g: [Int]
    private var b: [Int]

    init(_ image: RGBImage, _ area: PixelRect) {
        origin = area
        stride = area.width + 1
        let count = (area.width + 1) * (area.height + 1)
        r = [Int](repeating: 0, count: count)
        g = r
        b = r
        for yy in 0..<area.height {
            var rr = 0, gg = 0, bb = 0
            for xx in 0..<area.width {
                let i = image.index(area.x + xx, area.y + yy)
                rr += Int(image.pixels[i])
                gg += Int(image.pixels[i + 1])
                bb += Int(image.pixels[i + 2])
                let o = (yy + 1) * stride + xx + 1
                r[o] = r[o - stride] + rr
                g[o] = g[o - stride] + gg
                b[o] = b[o - stride] + bb
            }
        }
    }

    /// 그림 좌표 [x0, x1) × [y0, y1) 의 합 (origin 안이어야 함).
    @inline(__always) func sum(_ x0: Int, _ y0: Int, _ x1: Int, _ y1: Int) -> (Int, Int, Int) {
        let a = (y0 - origin.y) * stride + (x0 - origin.x)
        let bIndex = (y0 - origin.y) * stride + (x1 - origin.x)
        let c = (y1 - origin.y) * stride + (x0 - origin.x)
        let d = (y1 - origin.y) * stride + (x1 - origin.x)
        return (r[d] - r[bIndex] - r[c] + r[a], g[d] - g[bIndex] - g[c] + g[a], b[d] - b[bIndex] - b[c] + b[a])
    }
}
