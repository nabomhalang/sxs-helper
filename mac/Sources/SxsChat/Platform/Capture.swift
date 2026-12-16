import CoreGraphics
import ScreenCaptureKit
import SxsChatCore

enum CaptureError: Error {
    case noPermission
    case noWindow
}

/// 창 하나만 찍는다 (다른 창에 가려져도 됨 · 마우스 포인터 · 그림자 없이 · 1배 = 포인트 크기). 찍은 그림은 메모리에서만 쓰고 버린다.
enum Capture {
    private static let cache = WindowCache()

    static func window(_ info: WindowInfo) async throws -> RGBImage {
        guard CGPreflightScreenCaptureAccess() else { throw CaptureError.noPermission }
        let window = try await cache.window(info.id)
        let filter = SCContentFilter(desktopIndependentWindow: window)
        let config = SCStreamConfiguration()
        let width = max(1, Int(info.bounds.width.rounded()))
        let height = max(1, Int(info.bounds.height.rounded()))
        config.width = width
        config.height = height
        config.showsCursor = false
        config.ignoreShadowsSingleWindow = true
        let image: CGImage
        do {
            image = try await SCScreenshotManager.captureImage(contentFilter: filter, configuration: config)
        } catch {
            await cache.forget(info.id)
            throw error
        }
        return rgb(image, width: width, height: height)
    }

    static func rgb(_ image: CGImage, width: Int, height: Int) -> RGBImage {
        var rgba = [UInt8](repeating: 0, count: width * height * 4)
        let space = CGColorSpace(name: CGColorSpace.sRGB) ?? CGColorSpaceCreateDeviceRGB()
        rgba.withUnsafeMutableBytes { buffer in
            guard let context = CGContext(
                data: buffer.baseAddress, width: width, height: height, bitsPerComponent: 8, bytesPerRow: width * 4,
                space: space, bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) else { return }
            context.interpolationQuality = .high
            context.draw(image, in: CGRect(x: 0, y: 0, width: width, height: height))
        }
        var pixels = [UInt8](repeating: 0, count: width * height * 3)
        for i in 0..<(width * height) {
            pixels[i * 3] = rgba[i * 4]
            pixels[i * 3 + 1] = rgba[i * 4 + 1]
            pixels[i * 3 + 2] = rgba[i * 4 + 2]
        }
        return RGBImage(width: width, height: height, pixels: pixels)
    }
}

/// ScreenCaptureKit 창 목록은 부를 때마다 느리다 → 창 번호마다 기억.
private actor WindowCache {
    private var windows: [CGWindowID: SCWindow] = [:]

    func window(_ id: CGWindowID) async throws -> SCWindow {
        if let window = windows[id] { return window }
        let content: SCShareableContent
        do {
            content = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
        } catch {
            throw CaptureError.noPermission
        }
        windows = Dictionary(content.windows.map { ($0.windowID, $0) }, uniquingKeysWith: { a, _ in a })
        guard let window = windows[id] else { throw CaptureError.noWindow }
        return window
    }

    func forget(_ id: CGWindowID) { windows[id] = nil }
}
