// swift-tools-version:5.9
// 소드 x 스태프 채팅 (Mac) — 엔터로 채팅 보내기.
// SxsChatCore: 화면 · 키보드와 상관없는 판단 (리눅스에서도 시험됨)
// SxsChat: Mac 앱 (SwiftUI · 손쉬운 사용 · ScreenCaptureKit)
import PackageDescription

let package = Package(
    name: "SxsChat",
    platforms: [.macOS(.v14)],
    targets: [
        .target(name: "SxsChatCore"),
        .executableTarget(name: "SxsChat", dependencies: ["SxsChatCore"]),
        .testTarget(name: "SxsChatCoreTests", dependencies: ["SxsChatCore"]),
    ]
)
