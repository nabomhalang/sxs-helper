// swift-tools-version:5.9
// 맥 일꾼 — 도우미 앱(src/Sxs.Desktop)이 띄우는 창 없는 프로그램: 엔터로 채팅 보내기 · 글자 읽기.
// SxsChatCore: 화면 · 키보드와 상관없는 판단
// sxs-mac-helper: 맥에 닿는 쪽 (손쉬운 사용 · ScreenCaptureKit · Vision)
import PackageDescription

let package = Package(
    name: "SxsMacHelper",
    platforms: [.macOS(.v14)],
    targets: [
        .target(name: "SxsChatCore"),
        .executableTarget(name: "sxs-mac-helper", dependencies: ["SxsChatCore"], path: "Sources/Helper"),
        .testTarget(name: "SxsChatCoreTests", dependencies: ["SxsChatCore"]),
    ]
)
