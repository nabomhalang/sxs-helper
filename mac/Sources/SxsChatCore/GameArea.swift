import Foundation

/// 게임 창 안에서 게임 그림이 그려지는 자리.
/// 창 크기 · 전체 화면이 바뀌어도 게임 그림은 가로세로 비율을 지킨 채 커지고 작아진다 → 발송 버튼 자리를 「게임 그림 안의 비율」 로 두면 어디서든 같은 곳.
/// 그리는 곳이 게임 그림보다 크면 남는 곳은 검은 띠 (가운데 맞춤).
public enum GameArea {
    /// 검은 띠로 보는 밝기 (채널마다 이하).
    public static let barMax: UInt8 = 10

    /// 그리는 곳 안에 그 비율(가로/세로)로 가운데 맞춘 자리.
    public static func fit(_ host: PixelRect, aspect: Double) -> PixelRect {
        guard aspect > 0, host.width > 0, host.height > 0 else { return host }
        let hostAspect = Double(host.width) / Double(host.height)
        if abs(hostAspect - aspect) < 0.002 { return host }
        if hostAspect > aspect {
            // 옆으로 남음 → 좌우 띠
            let width = Int((Double(host.height) * aspect).rounded())
            return PixelRect(x: host.x + (host.width - width) / 2, y: host.y, width: width, height: host.height)
        }
        let height = Int((Double(host.width) / aspect).rounded())
        return PixelRect(x: host.x, y: host.y + (host.height - height) / 2, width: host.width, height: height)
    }

    /// 그림의 그 자리(host)에서 둘레 검은 띠를 뺀 게임 그림 자리.
    /// 띠가 없으면 그 자리 그대로. 남는 게 너무 작으면(검은 화면 · 불러오는 중) nil.
    public static func findContent(_ image: RGBImage, in host: PixelRect) -> PixelRect? {
        guard let area = host.intersection(image.bounds) else { return nil }
        var top = area.y, bottom = area.maxY - 1, left = area.x, right = area.maxX - 1
        while top < bottom && rowBlack(image, top, area.x, area.maxX - 1) { top += 1 }
        while bottom > top && rowBlack(image, bottom, area.x, area.maxX - 1) { bottom -= 1 }
        while left < right && columnBlack(image, left, top, bottom) { left += 1 }
        while right > left && columnBlack(image, right, top, bottom) { right -= 1 }
        let width = right - left + 1, height = bottom - top + 1
        if width < area.width / 4 || height < area.height / 4 { return nil }
        return PixelRect(x: left, y: top, width: width, height: height)
    }

    /// 비율을 사람이 읽는 꼴로 (16:9 · 9:16 · 그 밖은 소수).
    public static func aspectLabel(_ aspect: Double) -> String {
        let known = [(16, 9), (9, 16), (4, 3), (3, 4), (16, 10), (10, 16), (18, 9), (9, 18), (20, 9), (9, 20)]
        for (w, h) in known where abs(aspect - Double(w) / Double(h)) < 0.02 { return "\(w):\(h)" }
        return String(format: "%.2f", locale: Locale(identifier: "en_US_POSIX"), aspect)
    }

    @inline(__always) private static func black(_ image: RGBImage, _ x: Int, _ y: Int) -> Bool {
        let i = image.index(x, y)
        return image.pixels[i] <= barMax && image.pixels[i + 1] <= barMax && image.pixels[i + 2] <= barMax
    }

    private static func rowBlack(_ image: RGBImage, _ y: Int, _ x0: Int, _ x1: Int) -> Bool {
        var x = x0
        while x <= x1 {
            if !black(image, x, y) { return false }
            x += 3
        }
        return black(image, x1, y)
    }

    private static func columnBlack(_ image: RGBImage, _ x: Int, _ y0: Int, _ y1: Int) -> Bool {
        var y = y0
        while y <= y1 {
            if !black(image, x, y) { return false }
            y += 3
        }
        return black(image, x, y1)
    }
}
