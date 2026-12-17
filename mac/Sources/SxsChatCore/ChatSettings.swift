import Foundation

/// Mac 채팅 설정: 엔터로 보내기 · 한글 입력칸 켜짐 · 앱(번들 id)마다 발송 버튼 자리.
public struct ChatSettings: Codable, Equatable, Sendable {
    public var enterSend: Bool
    public var koreanBar: Bool
    public var spots: [String: SendSpot]

    public init(enterSend: Bool = false, koreanBar: Bool = false, spots: [String: SendSpot] = [:]) {
        self.enterSend = enterSend
        self.koreanBar = koreanBar
        self.spots = spots
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        enterSend = (try? c.decode(Bool.self, forKey: .enterSend)) ?? false
        koreanBar = (try? c.decode(Bool.self, forKey: .koreanBar)) ?? false
        spots = (try? c.decode([String: SendSpot].self, forKey: .spots)) ?? [:]
    }
}

/// 설정 파일 하나 (깨졌으면 옆에 .bad 로 남기고 기본값).
public struct SettingsStore: Sendable {
    public let url: URL

    public init(url: URL) { self.url = url }

    /// SXS_DATA_DIR 이 있으면 그 폴더, 없으면 ~/Library/Application Support/SxsHelper.
    public static func defaultURL(environment: [String: String] = ProcessInfo.processInfo.environment) -> URL {
        if let dir = environment["SXS_DATA_DIR"], !dir.isEmpty {
            return URL(fileURLWithPath: dir).appendingPathComponent("mac-chat.json")
        }
        let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first
            ?? URL(fileURLWithPath: NSHomeDirectory()).appendingPathComponent("Library/Application Support")
        return base.appendingPathComponent("SxsHelper").appendingPathComponent("mac-chat.json")
    }

    public func load() -> ChatSettings {
        guard let data = try? Data(contentsOf: url) else { return ChatSettings() }
        if let settings = try? JSONDecoder().decode(ChatSettings.self, from: data) { return settings }
        try? FileManager.default.removeItem(at: url.appendingPathExtension("bad"))
        try? FileManager.default.copyItem(at: url, to: url.appendingPathExtension("bad"))
        return ChatSettings()
    }

    public func save(_ settings: ChatSettings) throws {
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        try encoder.encode(settings).write(to: url, options: .atomic)
    }
}
