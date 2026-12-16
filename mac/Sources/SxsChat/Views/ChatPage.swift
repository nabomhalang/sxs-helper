import SwiftUI
import SxsChatCore

/// 창: 내용을 스크롤로 감싼다 (그림 뽑기는 ChatPage 를 바로 그림).
struct ChatWindow: View {
    @ObservedObject var model: ChatModel
    @Environment(\.colorScheme) private var scheme

    var body: some View {
        ScrollView {
            ChatPage(model: model)
        }
        .frame(minWidth: 460, minHeight: 520)
        .background(Palette.of(scheme).background)
    }
}

struct ChatPage: View {
    @ObservedObject var model: ChatModel
    @Environment(\.colorScheme) private var scheme

    private var palette: Palette { Palette.of(scheme) }

    var body: some View {
        VStack(alignment: .leading, spacing: 20) {
            VStack(alignment: .leading, spacing: 4) {
                Text("채팅")
                    .font(.system(size: 26, weight: .bold))
                    .foregroundStyle(palette.text)
                Text("소드 x 스태프 도우미 · 엔터로 채팅 보내기")
                    .font(.system(size: 13))
                    .foregroundStyle(palette.secondary)
            }

            group("권한") {
                permissionRow(
                    title: "손쉬운 사용", sub: "엔터를 보고 발송 버튼을 눌러요",
                    granted: model.accessibility, action: model.requestAccessibility)
                divider
                permissionRow(
                    title: "화면 기록", sub: "발송 버튼 자리가 맞는지 그림으로 비교해요 · 저장하거나 보내지 않아요",
                    granted: model.screenRecording, action: model.requestScreen)
                if model.asked && !(model.accessibility && model.screenRecording) {
                    divider
                    row(title: "허용했는데 그대로예요?", sub: "앱을 다시 열어야 적용될 때가 있어요", subColor: palette.secondary) {
                        Button("다시 열기", action: model.relaunch).buttonStyle(PillStyle(palette: palette))
                    }
                }
            }

            group("엔터로 채팅 보내기") {
                Toggle(isOn: Binding(get: { model.settings.enterSend }, set: { model.setEnterSend($0) })) {
                    labels(title: "엔터로 보내기", sub: enterSub.text, subColor: enterSub.color)
                }
                .toggleStyle(SwitchStyle(palette: palette))
                .padding(.horizontal, 16)
                .padding(.vertical, 12)
                divider
                row(title: "발송 버튼 자리", sub: spotSub.text, subColor: spotSub.color) {
                    HStack(spacing: 8) {
                        if !model.settings.spots.isEmpty && model.countdown == nil {
                            Button("지우기", action: model.clearSpots).buttonStyle(PillStyle(palette: palette))
                        }
                        if model.countdown != nil {
                            Button("취소", action: model.cancelPick).buttonStyle(PillStyle(palette: palette))
                        } else {
                            Button(model.settings.spots.isEmpty ? "지정하기" : "다시 지정", action: model.startPick)
                                .buttonStyle(PillStyle(palette: palette, prominent: true))
                                .disabled(model.picking)
                        }
                    }
                }
                divider
                row(title: "최근", sub: model.recentLine, subColor: recentColor) {
                    Text("보냄 \(model.sent) · 안 누름 \(model.skipped)")
                        .font(.system(size: 13))
                        .monospacedDigit()
                        .foregroundStyle(palette.secondary)
                        .lineLimit(1)
                        .fixedSize()
                }
            }

            VStack(alignment: .leading, spacing: 8) {
                foot("지정하는 법: 게임에서 채팅창을 열고 입력칸에 아무 글자나 쓴 뒤 「지정하기」를 누르고, 3초 안에 마우스를 게임의 발송 버튼 위에 올려 두세요. 지정한 게임 화면에 파란 테두리와 점이 잠깐 보여요.")
                foot("엔터를 누르면 그 자리가 지정할 때와 같은 모습일 때만 눌러요. 창 크기를 바꾸거나 전체 화면으로 바꿔도 그대로 써요.")
                foot("엔터 키가 눌렸는지만 보고, 누른 키를 적거나 보내지 않아요. 지정한 게임 창이 맨 앞에 있을 때만 움직여요.")
                if !model.saveError.isEmpty {
                    foot(model.saveError, color: palette.red)
                }
                HStack(spacing: 8) {
                    Button("진단 정보 복사", action: model.copyDiagnostics)
                        .buttonStyle(.plain)
                        .font(.system(size: 12, weight: .medium))
                        .foregroundStyle(palette.accent)
                    if model.copied {
                        Text("복사했어요 · 채팅에 붙여 넣어 주세요")
                            .font(.system(size: 12))
                            .foregroundStyle(palette.secondary)
                    }
                    Spacer()
                    Text(AppInfo.version)
                        .font(.system(size: 11))
                        .foregroundStyle(palette.secondary)
                }
                .padding(.top, 4)
            }
            .padding(.horizontal, 4)
        }
        .padding(24)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(palette.background)
    }

    // ───── 글 ─────

    private var enterSub: (text: String, color: Color) {
        if !model.settings.enterSend { return ("꺼져 있어요", palette.secondary) }
        if !model.accessibility { return ("손쉬운 사용을 허용해야 움직여요", palette.orange) }
        if model.settings.spots.isEmpty { return ("켜져 있어요 · 발송 버튼을 먼저 지정해 주세요", palette.orange) }
        return ("켜져 있어요 · 게임 창에서 엔터를 누르면 보내요", palette.greenText)
    }

    private var spotSub: (text: String, color: Color) {
        if let count = model.countdown { return ("\(count)초 뒤에 지정해요 · 마우스를 발송 버튼 위에 올려 두세요", palette.accent) }
        if model.picking { return ("지정하는 중…", palette.accent) }
        if !model.pickError.isEmpty { return (model.pickError, palette.red) }
        if !model.pickDone.isEmpty { return (model.pickDone, palette.greenText) }
        if model.settings.spots.isEmpty { return ("아직 지정하지 않았어요", palette.secondary) }
        let list = model.settings.spots.values.sorted { $0.app < $1.app }.map { spot in
            spot.version == SendGate.spotVersion ? "\(spot.app) · \(GameArea.aspectLabel(spot.aspect)) 화면" : "\(spot.app) · 다시 지정해 주세요"
        }
        return (list.joined(separator: ", "), palette.secondary)
    }

    private var recentColor: Color {
        guard let last = model.last else { return palette.secondary }
        switch last.verdict {
        case .press: return palette.greenText
        case .noPermission, .error: return palette.red
        default: return palette.orange
        }
    }

    // ───── 틀 ─────

    private var divider: some View {
        Rectangle().fill(palette.line).frame(height: 1).padding(.leading, 16)
    }

    private func group<Content: View>(_ title: String, @ViewBuilder content: () -> Content) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(title)
                .font(.system(size: 13, weight: .semibold))
                .foregroundStyle(palette.secondary)
                .padding(.leading, 4)
            VStack(alignment: .leading, spacing: 0) { content() }
                .background(RoundedRectangle(cornerRadius: 12, style: .continuous).fill(palette.card))
        }
    }

    private func labels(title: String, sub: String, subColor: Color) -> some View {
        VStack(alignment: .leading, spacing: 3) {
            Text(title)
                .font(.system(size: 14, weight: .medium))
                .foregroundStyle(palette.text)
                .lineLimit(1)
            Text(sub)
                .font(.system(size: 12))
                .foregroundStyle(subColor)
                .lineLimit(2)
                .truncationMode(.tail)
                .help(sub)
        }
    }

    private func row<Trailing: View>(title: String, sub: String, subColor: Color, @ViewBuilder trailing: () -> Trailing) -> some View {
        HStack(alignment: .center, spacing: 12) {
            labels(title: title, sub: sub, subColor: subColor)
                .frame(maxWidth: .infinity, alignment: .leading)
            trailing()
        }
        .padding(.horizontal, 16)
        .padding(.vertical, 12)
    }

    private func permissionRow(title: String, sub: String, granted: Bool, action: @escaping () -> Void) -> some View {
        row(title: title, sub: sub, subColor: palette.secondary) {
            if granted {
                Label("허용됨", systemImage: "checkmark.circle.fill")
                    .font(.system(size: 13, weight: .medium))
                    .foregroundStyle(palette.greenText)
                    .fixedSize()
            } else {
                Button("허용하기", action: action).buttonStyle(PillStyle(palette: palette, prominent: true))
            }
        }
    }

    private func foot(_ text: String, color: Color? = nil) -> some View {
        Text(text)
            .font(.system(size: 12))
            .foregroundStyle(color ?? palette.secondary)
            .fixedSize(horizontal: false, vertical: true)
            .lineSpacing(2)
    }
}
