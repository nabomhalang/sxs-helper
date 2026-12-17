import CoreGraphics
import Foundation

/// 한글 입력칸의 판단 (창 · 키보드와 상관없는 부분).
/// 게임 위에 뜬 작은 입력칸에 쓴 글을 클립보드로 옮겨 ⌘V 로 붙여 넣고, 발송 버튼은 엔터로 보내기와 같은 길(SendGate)로 누른다.
public enum KoreanBarPlan {
    public static let size = CGSize(width: 480, height: 52)
    /// 입력칸이 닫히고 게임 창이 다시 키보드를 받을 시간 (ms).
    public static let focusMs = 300
    /// 붙여 넣은 글이 게임 입력칸에 들어갈 시간 (ms).
    public static let pasteMs = 450
    /// 발송 버튼이 아직 다른 모습이면 조금 뒤 다시 본다 (ms · 모두 몇 번).
    public static let retryMs = 350
    public static let tries = 3

    /// 보낼 글: 줄바꿈은 빈칸으로(게임 입력칸은 한 줄), 앞뒤 빈칸은 뗀다. 남는 게 없으면 nil.
    public static func clean(_ text: String) -> String? {
        let line = text.components(separatedBy: .newlines).joined(separator: " ").trimmingCharacters(in: .whitespaces)
        return line.isEmpty ? nil : line
    }

    /// 입력칸 왼쪽 위 자리 (포인트 · 주 화면 왼쪽 위가 0,0): 게임 창 아래에 자리가 있으면 바로 아래, 없으면(전체 화면 · 큰 창) 창 안 위쪽.
    /// 어느 쪽이든 화면 밖으로는 안 나간다.
    public static func origin(game: CGRect, screen: CGRect, size: CGSize = size) -> CGPoint {
        let gap: CGFloat = 8
        var y = game.maxY + gap
        if y + size.height > screen.maxY - gap { y = game.minY + max(44, game.height * 0.08) }
        let x = game.midX - size.width / 2
        return CGPoint(
            x: max(screen.minX + gap, min(x, screen.maxX - gap - size.width)),
            y: max(screen.minY + gap, min(y, screen.maxY - gap - size.height)))
    }
}

/// 한글 입력칸으로 보낸 뒤 「최근」 줄에 보일 말 (해요체).
public func barNote(_ verdict: SendVerdict, app: String) -> String {
    switch verdict {
    case .press: return "한글 입력칸에서 보냈어요"
    case .noSpot: return "붙여 넣었어요 · 발송 버튼을 지정하면 보내기까지 해요"
    case .outdated: return "붙여 넣었어요 · 발송 버튼을 한 번 다시 지정해 주세요"
    case .noScreen: return "붙여 넣었지만 게임 화면을 못 찾아서 발송은 안 눌렀어요"
    case .different: return "붙여 넣었지만 발송 버튼이 안 보여서 안 눌렀어요"
    case .notFront: return "게임 창이 앞에 없어서 안 넣었어요"
    case .noPermission: return "권한이 없어서 못 보냈어요 · 위에서 허용해 주세요"
    case .covered: return "붙여 넣었지만 작은 창이 발송 버튼을 가려서 안 눌렀어요"
    case .error: return "붙여 넣거나 누르다가 오류가 났어요"
    }
}
