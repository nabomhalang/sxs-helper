import Foundation

/// 도우미 앱(C#)과 주고받는 줄: 한 줄에 json 하나. 쓰기는 한 번에 하나씩 (줄이 섞이지 않게).
enum Pipe {
    private static let lock = NSLock()

    static func write(_ object: [String: Any]) {
        guard JSONSerialization.isValidJSONObject(object),
              var data = try? JSONSerialization.data(withJSONObject: object, options: [.sortedKeys]) else { return }
        data.append(0x0A)
        lock.lock()
        FileHandle.standardOutput.write(data)
        lock.unlock()
    }

    /// 표준 입력을 줄마다 뒤 스레드에서 읽는다. 입력이 닫히면(앱이 꺼짐) done.
    static func readLines(_ handle: @escaping @Sendable (String) -> Void, done: @escaping @Sendable () -> Void) {
        Thread.detachNewThread {
            while let line = readLine(strippingNewline: true) {
                if !line.isEmpty { handle(line) }
            }
            done()
        }
    }

    static func decode(_ line: String) -> [String: Any]? {
        guard let data = line.data(using: .utf8) else { return nil }
        return (try? JSONSerialization.jsonObject(with: data)) as? [String: Any]
    }
}
