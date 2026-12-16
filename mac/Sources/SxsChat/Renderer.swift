import AppKit
import SwiftUI

/// `--render <폴더>`: 가짜 상태마다 창 내용을 PNG 로 (밝음 · 어두움 × 좁은 · 넓은 폭). 권한 · 키보드 · 화면을 건드리지 않는다.
@MainActor
enum Renderer {
    static func run(outputDir: String) -> Int32 {
        _ = NSApplication.shared
        NSApp.setActivationPolicy(.prohibited)
        let dir = URL(fileURLWithPath: outputDir)
        do {
            try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        } catch {
            print("폴더를 못 만들었어요: \(error)")
            return 2
        }
        var failures = 0
        for state in ChatModel.Demo.allCases {
            for scheme in [ColorScheme.light, .dark] {
                for width in [460, 620] {
                    let name = "\(state.rawValue)-\(scheme == .dark ? "dark" : "light")-\(width).png"
                    let view = ChatPage(model: ChatModel.demo(state))
                        .frame(width: CGFloat(width))
                        .environment(\.colorScheme, scheme)
                    let renderer = ImageRenderer(content: view)
                    renderer.scale = 2
                    guard let image = renderer.cgImage,
                          let data = NSBitmapImageRep(cgImage: image).representation(using: .png, properties: [:]) else {
                        print("FAIL \(name)")
                        failures += 1
                        continue
                    }
                    do {
                        try data.write(to: dir.appendingPathComponent(name))
                        print("rendered \(name) \(image.width)x\(image.height)")
                    } catch {
                        print("FAIL \(name) \(error)")
                        failures += 1
                    }
                }
            }
        }
        return failures == 0 ? 0 : 1
    }
}
