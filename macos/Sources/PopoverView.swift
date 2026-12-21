import SwiftUI

// MARK: - Reusable Sleek Progress Bar

struct IlluminateProgressBar: View {
    let value: Double // 0...100
    let fillColor: Color
    var height: CGFloat = 7

    var body: some View {
        GeometryReader { geo in
            let clamped = max(0, min(100, value))
            let fillW = clamped > 0 ? max(height, geo.size.width * CGFloat(clamped / 100.0)) : 0
            ZStack(alignment: .leading) {
                Capsule()
                    .fill(Theme.bgDeep)
                if fillW > 0 {
                    Capsule()
                        .fill(fillColor)
                        .frame(width: min(geo.size.width, fillW))
                        .animation(.easeOut(duration: 0.25), value: clamped)
                }
            }
        }
        .frame(height: height)
    }
}

// MARK: - Hover-to-Preview & Direct Controls Menu Bar Popover

struct PopoverView: View {
    @ObservedObject var state: AppState
    let onRequestClose: () -> Void
    let onOpenMainWindow: () -> Void

    var body: some View {
        VStack(spacing: 10) {
            headerSection
            quickControlsSection
            quotaSection
            memorySection
            footerSection
        }
        .padding(12)
        .frame(width: 344)
        .background(
            RoundedRectangle(cornerRadius: 14, style: .continuous)
                .fill(Theme.bgDeep.opacity(0.97))
                .overlay(
                    RoundedRectangle(cornerRadius: 14, style: .continuous)
                        .strokeBorder(Theme.cardBorder.opacity(0.95), lineWidth: 1)
                )
        )
        .preferredColorScheme(.dark)
    }

    // MARK: Header

    private var headerSection: some View {
        HStack(spacing: 8) {
            ZStack {
                Circle()
                    .fill(state.keepAwake ? Theme.amber.opacity(0.20) : Theme.cardFill)
                    .frame(width: 28, height: 28)
                Image(systemName: state.keepAwake ? "lightbulb.max.fill" : "lightbulb.slash")
                    .font(.system(size: 13.5, weight: .semibold))
                    .foregroundColor(state.keepAwake ? Theme.amberBright : Theme.textSubtle)
            }

            VStack(alignment: .leading, spacing: 1) {
                HStack(spacing: 6) {
                    Text("Illuminate")
                        .font(.system(size: 13.5, weight: .bold))
                        .foregroundColor(Theme.amberGlow)
                    HStack(spacing: 4) {
                        Circle()
                            .fill(state.keepAwake ? Theme.emerald : Theme.textSubtle)
                            .frame(width: 6, height: 6)
                        Text(state.keepAwake ? "常亮 \(state.uptimeText)" : "防休眠已暂停")
                            .font(.system(size: 10.5, weight: .medium, design: .monospaced))
                            .foregroundColor(state.keepAwake ? Theme.emeraldLight : Theme.textMuted)
                    }
                    .padding(.horizontal, 6)
                    .padding(.vertical, 2)
                    .background(Capsule().fill(Theme.cardFill))
                }
            }

            Spacer()

            Button(action: { state.refreshQuotas() }) {
                Image(systemName: "arrow.clockwise")
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundColor(state.isRefreshingQuotas ? Theme.textSubtle : Theme.violetLight)
                    .frame(width: 24, height: 24)
                    .background(RoundedRectangle(cornerRadius: 6).fill(Theme.cardFill))
            }
            .buttonStyle(.plain)
            .disabled(state.isRefreshingQuotas)
            .help("刷新 Codex & Antigravity 额度")

            Button(action: onOpenMainWindow) {
                Image(systemName: "macwindow")
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundColor(Theme.textSecondary)
                    .frame(width: 24, height: 24)
                    .background(RoundedRectangle(cornerRadius: 6).fill(Theme.cardFill))
            }
            .buttonStyle(.plain)
            .help("打开完整主界面与设置")
        }
    }

    // MARK: Direct Toggle & Action Switches

    private var quickControlsSection: some View {
        HStack(spacing: 8) {
            // Direct Keep Awake Switch Pill
            Button(action: { state.toggleKeepAwake() }) {
                HStack(spacing: 6) {
                    Image(systemName: state.keepAwake ? "cup.and.saucer.fill" : "moon.zzz.fill")
                        .font(.system(size: 11.5, weight: .semibold))
                    Text(state.keepAwake ? "防休眠: 开" : "防休眠: 关")
                        .font(.system(size: 11.5, weight: .semibold))
                }
                .foregroundColor(state.keepAwake ? .white : Theme.textSecondary)
                .frame(maxWidth: .infinity)
                .padding(.vertical, 7)
                .background(
                    RoundedRectangle(cornerRadius: 8, style: .continuous)
                        .fill(state.keepAwake ? Theme.emerald : Theme.cardFill)
                        .overlay(
                            RoundedRectangle(cornerRadius: 8, style: .continuous)
                                .strokeBorder(state.keepAwake ? Theme.emeraldLight.opacity(0.4) : Theme.cardBorder, lineWidth: 1)
                        )
                )
            }
            .buttonStyle(.plain)

            // Instant Blackout Button
            Button(action: {
                onRequestClose()
                state.triggerScreenOffNow()
            }) {
                HStack(spacing: 5) {
                    Image(systemName: "moon.fill")
                        .font(.system(size: 11, weight: .semibold))
                    Text("息屏 \(state.config.hotkeyDisplayName)")
                        .font(.system(size: 11.5, weight: .semibold))
                }
                .foregroundColor(Theme.bgDeep)
                .frame(maxWidth: .infinity)
                .padding(.vertical, 7)
                .background(
                    RoundedRectangle(cornerRadius: 8, style: .continuous)
                        .fill(Theme.amber)
                )
            }
            .buttonStyle(.plain)

            // Instant Gentle Memory Boost Button
            Button(action: { state.triggerMemoryBoost(deepPurge: false) }) {
                HStack(spacing: 4) {
                    Image(systemName: "sparkles")
                        .font(.system(size: 11, weight: .semibold))
                    Text(state.isBoostingMemory ? "清理中" : "清内存")
                        .font(.system(size: 11.5, weight: .semibold))
                }
                .foregroundColor(.white)
                .padding(.horizontal, 10)
                .padding(.vertical, 7)
                .background(
                    RoundedRectangle(cornerRadius: 8, style: .continuous)
                        .fill(state.isBoostingMemory ? Theme.textSubtle : Theme.sky)
                )
            }
            .buttonStyle(.plain)
            .disabled(state.isBoostingMemory)
        }
    }

    // MARK: AI Token / Quota Remaining Card

    private var quotaSection: some View {
        VStack(alignment: .leading, spacing: 9) {
            HStack {
                Text("AI 剩余用量预览")
                    .font(.system(size: 11.5, weight: .bold))
                    .foregroundColor(Theme.violetLight)
                Spacer()
                Text(state.quotaUpdatedText)
                    .font(.system(size: 10))
                    .foregroundColor(Theme.textMuted)
            }

            // Codex Row
            quotaRow(
                snap: state.codexSnap,
                defaultTitle: "Codex · 周剩余",
                weeklySuffix: " · 周剩余",
                shortSuffix: " · 5h 剩余",
                accentText: Theme.emeraldLight,
                accentBar: Theme.emerald,
                detailBuilder: { s in
                    var parts: [String] = []
                    if s.weeklyRemainingPct >= 0 && s.fiveHourRemainingPct >= 0 {
                        parts.append("5h 剩余 \(Formatters.formatPct(s.fiveHourRemainingPct))")
                    }
                    let reset = Formatters.formatResetCountdown(s.weeklyResetDate ?? s.fiveHourResetDate)
                    if !reset.isEmpty { parts.append("周额度 \(reset)") }
                    return parts.isEmpty ? "来源：Codex 官方接口" : parts.joined(separator: " · ")
                },
                onLoginTap: nil
            )

            Divider().background(Theme.cardBorder)

            // Antigravity Row
            quotaRow(
                snap: state.agySnap,
                defaultTitle: "Antigravity · Gemini 周剩余",
                weeklySuffix: " · Gemini 周剩余",
                shortSuffix: " · Gemini 5h 剩余",
                accentText: Theme.violetLight,
                accentBar: Theme.violet,
                detailBuilder: { s in
                    var parts: [String] = []
                    if s.weeklyRemainingPct >= 0 && s.fiveHourRemainingPct >= 0 {
                        parts.append("5h \(Formatters.formatPct(s.fiveHourRemainingPct))")
                    }
                    if s.secondaryWeeklyRemainingPct >= 0 {
                        let lbl = s.secondaryGroupLabel ?? "3P"
                        parts.append("\(lbl) 周 \(Formatters.formatPct(s.secondaryWeeklyRemainingPct))")
                    }
                    let reset = Formatters.formatResetCountdown(s.weeklyResetDate ?? s.fiveHourResetDate)
                    if !reset.isEmpty { parts.append(reset) }
                    return parts.isEmpty ? "来源：Antigravity 官方 CLI" : parts.joined(separator: " · ")
                },
                onLoginTap: state.agySnap.needsLogin ? {
                    onRequestClose()
                    QuotaService.openTerminalForAgyLogin()
                } : nil
            )
        }
        .padding(10)
        .background(
            RoundedRectangle(cornerRadius: 10, style: .continuous)
                .fill(Theme.cardFill)
                .overlay(
                    RoundedRectangle(cornerRadius: 10, style: .continuous)
                        .strokeBorder(Theme.cardBorder, lineWidth: 1)
                )
        )
    }

    private func quotaRow(
        snap: QuotaSnapshot,
        defaultTitle: String,
        weeklySuffix: String,
        shortSuffix: String,
        accentText: Color,
        accentBar: Color,
        detailBuilder: (QuotaSnapshot) -> String,
        onLoginTap: (() -> Void)?
    ) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            HStack {
                let title = snap.success
                    ? (snap.providerTitle + (snap.isWeeklyPrimary ? weeklySuffix : shortSuffix))
                    : defaultTitle
                Text(title)
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundColor(Theme.textPrimary)
                    .lineLimit(1)

                Spacer()

                if snap.success {
                    Text(Formatters.formatPct(snap.primaryDisplayPct))
                        .font(.system(size: 12.5, weight: .bold, design: .rounded))
                        .foregroundColor(Formatters.remainingColor(for: snap.primaryDisplayPct, normal: accentText))
                } else {
                    Text("--")
                        .font(.system(size: 12, weight: .bold))
                        .foregroundColor(Theme.textSubtle)
                }
            }

            IlluminateProgressBar(
                value: snap.success ? max(0, snap.primaryDisplayPct) : 0,
                fillColor: snap.success ? Formatters.remainingBarColor(for: snap.primaryDisplayPct, normal: accentBar) : Theme.textSubtle,
                height: 6.5
            )

            HStack(spacing: 6) {
                if snap.success {
                    Text(detailBuilder(snap))
                        .font(.system(size: 10))
                        .foregroundColor(Theme.textMuted)
                        .lineLimit(1)
                } else {
                    Text(snap.errorMessage ?? "未读取到额度")
                        .font(.system(size: 10))
                        .foregroundColor(Theme.redLight)
                        .lineLimit(1)
                    if let loginAction = onLoginTap {
                        Spacer()
                        Button("终端登录") { loginAction() }
                            .font(.system(size: 9.5, weight: .semibold))
                            .foregroundColor(Theme.amberGlow)
                            .padding(.horizontal, 6)
                            .padding(.vertical, 2)
                            .background(Capsule().fill(Theme.amber.opacity(0.22)))
                            .buttonStyle(.plain)
                    }
                }
            }
        }
    }

    // MARK: Memory Telemetry Card

    private var memorySection: some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack(spacing: 6) {
                Text("内存监控")
                    .font(.system(size: 11.5, weight: .bold))
                    .foregroundColor(Theme.skyLight)

                Text(state.memoryStats.pressureLevel.label)
                    .font(.system(size: 9.5, weight: .semibold))
                    .foregroundColor(state.memoryStats.pressureLevel.color)
                    .padding(.horizontal, 5)
                    .padding(.vertical, 1.5)
                    .background(Capsule().fill(state.memoryStats.pressureLevel.color.opacity(0.16)))

                Spacer()

                Text(String(format: "%.1f / %.0f GB (%d%%)",
                            state.memoryStats.usedGB,
                            state.memoryStats.totalGB,
                            Int(state.memoryStats.usedPercent.rounded())))
                    .font(.system(size: 11, weight: .semibold, design: .monospaced))
                    .foregroundColor(Theme.textSecondary)
            }

            IlluminateProgressBar(
                value: state.memoryStats.usedPercent,
                fillColor: Formatters.usageBarColor(for: state.memoryStats.usedPercent),
                height: 6.5
            )

            HStack {
                Text(state.boostResultText)
                    .font(.system(size: 10))
                    .foregroundColor(state.boostResultPositive ? Theme.emeraldLight : Theme.textMuted)
                    .lineLimit(1)
                Spacer()
                if state.memoryStats.swapUsedGB >= 0.05 {
                    Text(String(format: "Swap %.1fG", state.memoryStats.swapUsedGB))
                        .font(.system(size: 9.5, design: .monospaced))
                        .foregroundColor(Theme.textSubtle)
                }
            }

            if !state.memoryStats.topProcesses.isEmpty {
                HStack(spacing: 6) {
                    Text("Top:")
                        .font(.system(size: 9.5, weight: .semibold))
                        .foregroundColor(Theme.textSubtle)
                    ForEach(state.memoryStats.topProcesses.prefix(3)) { proc in
                        Text("\(proc.name) \(proc.formattedSize)")
                            .font(.system(size: 9.5))
                            .foregroundColor(Theme.textSecondary)
                            .lineLimit(1)
                            .padding(.horizontal, 5)
                            .padding(.vertical, 2)
                            .background(RoundedRectangle(cornerRadius: 4).fill(Theme.bgDeep))
                    }
                    Spacer(minLength: 0)
                }
            }
        }
        .padding(10)
        .background(
            RoundedRectangle(cornerRadius: 10, style: .continuous)
                .fill(Theme.cardFill)
                .overlay(
                    RoundedRectangle(cornerRadius: 10, style: .continuous)
                        .strokeBorder(Theme.cardBorder, lineWidth: 1)
                )
        )
    }

    // MARK: Footer

    private var footerSection: some View {
        HStack {
            Button(action: onOpenMainWindow) {
                Label("主界面与设置", systemImage: "slider.horizontal.3")
                    .font(.system(size: 11, weight: .medium))
                    .foregroundColor(Theme.textSecondary)
            }
            .buttonStyle(.plain)

            Spacer()

            Toggle(isOn: Binding(
                get: { state.config.autoBoost },
                set: { val in state.updateConfig { $0.autoBoost = val } }
            )) {
                Text("85%自动清")
                    .font(.system(size: 10.5))
                    .foregroundColor(Theme.textMuted)
            }
            .toggleStyle(.checkbox)

            Spacer()

            Button(action: { state.onQuitRequested?() }) {
                Text("彻底退出")
                    .font(.system(size: 11, weight: .medium))
                    .foregroundColor(Theme.dangerText)
                    .padding(.horizontal, 8)
                    .padding(.vertical, 3)
                    .background(
                        RoundedRectangle(cornerRadius: 6)
                            .fill(Theme.dangerBg)
                            .overlay(RoundedRectangle(cornerRadius: 6).strokeBorder(Theme.dangerBorder.opacity(0.7), lineWidth: 0.8))
                    )
            }
            .buttonStyle(.plain)
        }
        .padding(.horizontal, 2)
    }
}
