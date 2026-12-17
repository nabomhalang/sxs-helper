import AppKit
import CoreGraphics
import ImageIO
import Vision

/// `--serve-ocr`: 글자 읽기 (Apple Vision · 한국어). 한 줄에 PNG 한 장(base64) → 한 줄에 답.
///   답: {"lines":[{"text":"…","x":12,"y":34}, …]} (위에서 아래 · 왼쪽에서 오른쪽, 점 자리는 받은 그림 기준) · 못 읽으면 {"error":"…"}
/// 권한이 필요 없다 (화면을 찍지 않고 받은 그림만 읽는다).
enum OcrServer {
    static func run() -> Never {
        while let line = readLine(strippingNewline: true) {
            autoreleasepool {
                guard let png = Data(base64Encoded: line) else {
                    Pipe.write(["error": "그림이 base64 가 아니에요"])
                    return
                }
                Pipe.write(read(png))
            }
        }
        exit(0)
    }

    /// `--ocr <png>`: 한 장 읽어서 답을 한 줄로 (확인용).
    static func once(path: String) -> Int32 {
        guard let png = FileManager.default.contents(atPath: path) else {
            Pipe.write(["error": "파일을 못 읽었어요"])
            return 1
        }
        Pipe.write(read(png))
        return 0
    }

    static func read(_ png: Data) -> [String: Any] {
        guard let source = CGImageSourceCreateWithData(png as CFData, nil),
              let image = CGImageSourceCreateImageAtIndex(source, 0, nil) else { return ["error": "그림을 못 풀었어요"] }
        let request = VNRecognizeTextRequest()
        request.recognitionLevel = .accurate
        request.recognitionLanguages = ["ko-KR", "en-US"]
        // 닉네임 · 숫자를 읽는다 → 말 고치기는 끈다 (있는 낱말로 바꿔 버리지 않게)
        request.usesLanguageCorrection = false
        let handler = VNImageRequestHandler(cgImage: image, options: [:])
        do {
            try handler.perform([request])
        } catch {
            return ["error": "글자를 못 읽었어요 · \(error.localizedDescription)"]
        }
        let w = Double(image.width), h = Double(image.height)
        var lines: [(text: String, x: Int, y: Int)] = []
        for observation in request.results ?? [] {
            guard let best = observation.topCandidates(1).first else { continue }
            let box = observation.boundingBox      // 0 ~ 1 · 왼쪽 아래가 원점
            lines.append((best.string, Int((box.minX * w).rounded()), Int(((1 - box.maxY) * h).rounded())))
        }
        lines.sort { $0.y != $1.y ? $0.y < $1.y : $0.x < $1.x }
        return ["lines": lines.map { ["text": $0.text, "x": $0.x, "y": $0.y] }]
    }

    /// `--ocr-selftest`: 한국어 · 숫자를 그려서 읽어 본다 (CI 에서 Vision 한국어가 되는지).
    static func selftest() -> Int32 {
        let texts = ["소드 스태프", "구매 1,250", "무료 기부"]
        let size = CGSize(width: 520, height: 260)
        let image = NSImage(size: size)
        image.lockFocus()
        NSColor.white.setFill()
        NSRect(origin: .zero, size: size).fill()
        let font = NSFont.systemFont(ofSize: 44, weight: .semibold)
        for (i, text) in texts.enumerated() {
            (text as NSString).draw(at: NSPoint(x: 24, y: size.height - 70 - CGFloat(i) * 76),
                                    withAttributes: [.font: font, .foregroundColor: NSColor.black])
        }
        image.unlockFocus()
        guard let tiff = image.tiffRepresentation, let rep = NSBitmapImageRep(data: tiff),
              let png = rep.representation(using: .png, properties: [:]) else {
            print("그림을 못 만들었어요")
            return 1
        }
        let answer = read(png)
        let got = (answer["lines"] as? [[String: Any]] ?? []).compactMap { $0["text"] as? String }
        print("읽은 것: \(got)")
        let plain = got.joined(separator: "|").replacingOccurrences(of: " ", with: "")
        let ok = texts.allSatisfy { plain.contains($0.replacingOccurrences(of: " ", with: "")) }
        print(ok ? "OK" : "FAIL")
        return ok ? 0 : 1
    }
}
