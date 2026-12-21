import SwiftUI

/// Full Illuminate macOS Dashboard Window mirroring the Windows 4-card dark-slate design
/// plus macOS menu bar hover preview, inline badge style, top RAM consumers, and Launch at Login.
struct MainWindowView: View {
    @ObservedObject var state: AppState
    let onHideToMenuBar: () -> Void
    let onQuit: () -> Void

    var body: some View {
        ScrollView(.vertical, showsIndicators: false) {
            VStack(spacing: 12) {
                headerBar
                keepAwakeCard
                quotaCard
                screenHotkeyCard
                memoryCard
                menuBarPreferencesCard
                footerButtons
            }
            .padding(16)
        }
        .frame(width: 446, height: 740)
        .background(Theme.bgDeep)
        .preferredColorScheme(.dark)
    }

    // MARK: Header

    private var headerBar: some View {
        HStack(spacing: 12) {
            ZStack {
                RoundedRectangle(cornerRadius: 10, style: .continuous)
                    .fill(Theme.cardFill)
                    .overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(Theme.amber.opacity(0.45), lineWidth: 1))
                    .frame(width: 38, height: 38)
                Image(systemName: state.keepAwake ? "lightbulb.max.fill" : "lightbulb.slash")
                    .font(.system(size: 18, weight: .semibold))
                    .foregroundColor(state.keepAwake ? Theme.amberBright : Theme.textMuted)
            }

            VStack(alignment: .leading, spacing: 2) {
                Text("Illuminate")
                    .font(.system(size: 17, weight: .bold))
                    .foregroundColor(Theme.amberGlow)
                Text("macOS 原生版 · 防休眠 · 顶栏悬停预览 · AI 额度 · 内存管理")
                    .font(.system(size: 10.5))
                    .foregroundColor(Theme.textMuted)
            }
            Spacer()
        }
    }

    // MARK: Card 1 — Keep Awake

    private var keepAwakeCard: some View {
        cardContainer {
            HStack(alignment: .center, spacing: 12) {
                VStack(alignment: .leading, spacing: 5) {
                    HStack(spacing: 8) {
                        Circle()
                            .fill(state.keepAwake ? Theme.emerald : Theme.textSubtle)
                            .frame(width: 10, height: 10)
                        Text(state.keepAwake ? "电脑防休眠：已开启" : "电脑防休眠：已暂停")
                            .font(.system(size: 14, weight: .bold))
                            .foregroundColor(Theme.textPrimary)
                    }

                    Text(state.keepAwake ? "已保持常亮：\(state.uptimeText)" : "已暂停，Mac 将按系统电源设置自动休眠")
                        .font(.system(size: 11.5, design: .monospaced))
                        .foregroundColor(Theme.textMuted)

                    Text("基于 IOKit 电源断言防止系统与屏幕休眠锁屏，退出后自动恢复")
                        .font(.system(size: 10.5))
                        .foregroundColor(Theme.textSubtle)
                }

                Spacer()

                Button(action: { state.toggleKeepAwake() }) {
                    Text(state.keepAwake ? "暂停防休眠" : "开启防休眠")
                        .font(.system(size: 12, weight: .bold))
                        .foregroundColor(.white)
                        .padding(.horizontal, 14)
                        .padding(.vertical, 9)
                        .background(
                            RoundedRectangle(cornerRadius: 8, style: .continuous)
                                .fill(state.keepAwake ? Theme.emerald : Theme.textSubtle)
                        )
                }
                .buttonStyle(.plain)
            }
        }
    }

    // MARK: Card 2 — AI Weekly Quotas

    private var quotaCard: some View {
        cardContainer {
            VStack(alignment: .leading, spacing: 10) {
                HStack {
                    Text("AI 订阅周剩余额度")
                        .font(.system(size: 13.5, weight: .bold))
                        .foregroundColor(Theme.violetLight)
                    Spacer()
                    Text(state.quotaUpdatedText)
                        .font(.system(size: 10.5))
                        .foregroundColor(Theme.textMuted)
                    Button(action: { state.refreshQuotas() }) {
                        Text(state.isRefreshingQuotas ? "查询中" : "刷新")
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(Color(red: 237/255, green: 233/255, blue: 254/255))
                            .padding(.horizontal, 12)
                            .padding(.vertical, 5)
                            .background(
                                RoundedRectangle(cornerRadius: 6)
                                    .fill(state.isRefreshingQuotas ? Theme.textSubtle : Color(red: 76/255, green: 29/255, blue: 149/255))
                            )
                    }
                    .buttonStyle(.plain)
                    .disabled(state.isRefreshingQuotas)
                }

                // Codex Block
                VStack(alignment: .leading, spacing: 5) {
                    HStack {
                        Text(state.codexSnap.success
                             ? "\(state.codexSnap.providerTitle) · \(state.codexSnap.isWeeklyPrimary ? "周剩余" : "5h 剩余")"
                             : "Codex · 周剩余")
                            .font(.system(size: 12, weight: .semibold))
                            .foregroundColor(Theme.textPrimary)
                        Spacer()
                        Text(state.codexSnap.success ? Formatters.formatPct(state.codexSnap.primaryDisplayPct) : "--")
                            .font(.system(size: 13, weight: .bold, design: .rounded))
                            .foregroundColor(state.codexSnap.success
                                             ? Formatters.remainingColor(for: state.codexSnap.primaryDisplayPct, normal: Theme.emeraldLight)
                                             : Theme.textSubtle)
                    }
                    IlluminateProgressBar(
                        value: state.codexSnap.success ? max(0, state.codexSnap.primaryDisplayPct) : 0,
                        fillColor: Formatters.remainingBarColor(for: state.codexSnap.primaryDisplayPct, normal: Theme.emerald),
                        height: 8
                    )
                    Text(codexDetailLine)
                        .font(.system(size: 10.5))
                        .foregroundColor(state.codexSnap.success ? Theme.textMuted : Theme.redLight)
                }

                Divider().background(Theme.cardBorder)

                // Antigravity Block
                VStack(alignment: .leading, spacing: 5) {
                    HStack {
                        Text(state.agySnap.success
                             ? "Antigravity · Gemini \(state.agySnap.isWeeklyPrimary ? "周剩余" : "5h 剩余")"
                             : "Antigravity · Gemini 周剩余")
                            .font(.system(size: 12, weight: .semibold))
                            .foregroundColor(Theme.textPrimary)
                        Spacer()
                        Text(state.agySnap.success ? Formatters.formatPct(state.agySnap.primaryDisplayPct) : "--")
                            .font(.system(size: 13, weight: .bold, design: .rounded))
                            .foregroundColor(state.agySnap.success
                                             ? Formatters.remainingColor(for: state.agySnap.primaryDisplayPct, normal: Theme.violetLight)
                                             : Theme.textSubtle)
                    }
                    IlluminateProgressBar(
                        value: state.agySnap.success ? max(0, state.agySnap.primaryDisplayPct) : 0,
                        fillColor: Formatters.remainingBarColor(for: state.agySnap.primaryDisplayPct, normal: Theme.violet),
                        height: 8
                    )
                    HStack {
                        Text(agyDetailLine)
                            .font(.system(size: 10.5))
                            .foregroundColor(state.agySnap.success ? Theme.textMuted : Theme.redLight)
                        Spacer()
                        if state.agySnap.needsLogin {
                            Button("在终端登录 agy") {
                                QuotaService.openTerminalForAgyLogin()
                            }
                            .font(.system(size: 10.5, weight: .semibold))
                            .foregroundColor(Theme.amberGlow)
                            .padding(.horizontal, 8)
                            .padding(.vertical, 3)
                            .background(Capsule().fill(Theme.amber.opacity(0.24)))
                            .buttonStyle(.plain)
                        }
                    }
                }
            }
        }
    }

    private var codexDetailLine: String {
        let s = state.codexSnap
        guard s.success else { return s.errorMessage ?? "未读取到 Codex 额度" }
        var parts: [String] = []
        if s.weeklyRemainingPct >= 0 && s.fiveHourRemainingPct >= 0 {
            parts.append("5h 剩余 \(Formatters.formatPct(s.fiveHourRemainingPct))")
        }
        let reset = Formatters.formatResetCountdown(s.weeklyResetDate ?? s.fiveHourResetDate)
        if !reset.isEmpty { parts.append("周额度 \(reset)") }
        return parts.isEmpty ? "数据来源：Codex 官方接口" : parts.joined(separator: " · ")
    }

    private var agyDetailLine: String {
        let s = state.agySnap
        guard s.success else { return s.errorMessage ?? "未读取到 Antigravity 额度" }
        var parts: [String] = []
        if s.weeklyRemainingPct >= 0 && s.fiveHourRemainingPct >= 0 {
            parts.append("5h \(Formatters.formatPct(s.fiveHourRemainingPct))")
        }
        if s.secondaryWeeklyRemainingPct >= 0 {
            parts.append("\(s.secondaryGroupLabel ?? "Claude/GPT") 周 \(Formatters.formatPct(s.secondaryWeeklyRemainingPct))")
        }
        let reset = Formatters.formatResetCountdown(s.weeklyResetDate ?? s.fiveHourResetDate)
        if !reset.isEmpty { parts.append(reset) }
        return parts.isEmpty ? "数据来源：Antigravity 官方 CLI" : parts.joined(separator: " · ")
    }

    // MARK: Card 3 — Screen Blackout & Hotkey

    private var screenHotkeyCard: some View {
        cardContainer {
            VStack(alignment: .leading, spacing: 10) {
                HStack {
                    Text("快捷键息屏 / 亮屏 (Illuminate)")
                        .font(.system(size: 13.5, weight: .bold))
                        .foregroundColor(Theme.amberGlow)
                    Spacer()
                    Button(action: { state.triggerScreenOffNow() }) {
                        Text("立即息屏")
                            .font(.system(size: 11.5, weight: .bold))
                            .foregroundColor(Theme.bgDeep)
                            .padding(.horizontal, 12)
                            .padding(.vertical, 5)
                            .background(RoundedRectangle(cornerRadius: 7).fill(Theme.amber))
                    }
                    .buttonStyle(.plain)
                }

                HStack(spacing: 10) {
                    Toggle("Ctrl", isOn: Binding(
                        get: { state.config.hkCtrl },
                        set: { v in state.updateConfig { $0.hkCtrl = v } }
                    )).toggleStyle(.checkbox)

                    Toggle("Opt", isOn: Binding(
                        get: { state.config.hkOption },
                        set: { v in state.updateConfig { $0.hkOption = v } }
                    )).toggleStyle(.checkbox)

                    Toggle("Shift", isOn: Binding(
                        get: { state.config.hkShift },
                        set: { v in state.updateConfig { $0.hkShift = v } }
                    )).toggleStyle(.checkbox)

                    Toggle("Cmd", isOn: Binding(
                        get: { state.config.hkCommand },
                        set: { v in state.updateConfig { $0.hkCommand = v } }
                    )).toggleStyle(.checkbox)

                    Text("+")
                        .font(.system(size: 12, weight: .bold))
                        .foregroundColor(Theme.textMuted)

                    Picker("", selection: Binding(
                        get: { state.config.hkKey },
                        set: { v in state.updateConfig { $0.hkKey = v } }
                    )) {
                        ForEach(ScreenManager.availableKeys, id: \.self) { k in
                            Text(k).tag(k)
                        }
                    }
                    .labelsHidden()
                    .frame(width: 72)
                }
                .font(.system(size: 11.5, weight: .semibold))
                .foregroundColor(Theme.textPrimary)

                Picker("息屏方式", selection: Binding(
                    get: { state.config.useHardwarePowerOff },
                    set: { v in state.updateConfig { $0.useHardwarePowerOff = v } }
                )) {
                    Text("黑屏熄灯 (推荐·防锁屏秒亮)").tag(false)
                    Text("硬件息屏 (可能触发锁屏)").tag(true)
                }
                .pickerStyle(.radioGroup)
                .horizontalRadioGroupLayout()
                .labelsHidden()
                .font(.system(size: 11.5))

                Text(state.hotkeyRegistered
                     ? "已生效：按 \(state.config.hotkeyReadableName) 息屏，再按（或 Esc）亮屏"
                     : "快捷键 \(state.config.hotkeyReadableName) 已被其他应用占用，请换一个组合")
                    .font(.system(size: 11))
                    .foregroundColor(state.hotkeyRegistered ? Theme.emeraldLight : Theme.redLight)

                Text("黑屏熄灯会自动压低内屏背光并全黑遮罩，电脑继续运行且不触发锁屏密码")
                    .font(.system(size: 10))
                    .foregroundColor(Theme.textSubtle)
            }
        }
    }

    // MARK: Card 4 — Memory Management

    private var memoryCard: some View {
        cardContainer {
            VStack(alignment: .leading, spacing: 9) {
                HStack {
                    Text("内存实时管理 (Memory Boost)")
                        .font(.system(size: 13.5, weight: .bold))
                        .foregroundColor(Theme.skyLight)

                    Text(state.memoryStats.pressureLevel.label)
                        .font(.system(size: 10, weight: .semibold))
                        .foregroundColor(state.memoryStats.pressureLevel.color)
                        .padding(.horizontal, 6)
                        .padding(.vertical, 2)
                        .background(Capsule().fill(state.memoryStats.pressureLevel.color.opacity(0.16)))

                    Spacer()

                    Text(String(format: "%.1f / %.0f GB (%d%%)",
                                state.memoryStats.usedGB,
                                state.memoryStats.totalGB,
                                Int(state.memoryStats.usedPercent.rounded())))
                        .font(.system(size: 11.5, weight: .bold, design: .monospaced))
                        .foregroundColor(Theme.textSecondary)
                }

                IlluminateProgressBar(
                    value: state.memoryStats.usedPercent,
                    fillColor: Formatters.usageBarColor(for: state.memoryStats.usedPercent),
                    height: 8
                )

                HStack(spacing: 12) {
                    Text(String(format: "缓存 %.1fG", state.memoryStats.cachedGB))
                    Text(String(format: "压缩 %.1fG", Double(state.memoryStats.compressedBytes) / 1_073_741_824.0))
                    Text(String(format: "Swap %.1fG", state.memoryStats.swapUsedGB))
                    Spacer()
                }
                .font(.system(size: 10.5, design: .monospaced))
                .foregroundColor(Theme.textMuted)

                HStack(spacing: 8) {
                    Button(action: { state.triggerMemoryBoost(deepPurge: false) }) {
                        Text(state.isBoostingMemory ? "正在优化..." : "一键温和清理")
                            .font(.system(size: 11.5, weight: .bold))
                            .foregroundColor(.white)
                            .padding(.horizontal, 12)
                            .padding(.vertical, 7)
                            .background(RoundedRectangle(cornerRadius: 7).fill(state.isBoostingMemory ? Theme.textSubtle : Theme.sky))
                    }
                    .buttonStyle(.plain)
                    .disabled(state.isBoostingMemory)

                    Button(action: { state.triggerMemoryBoost(deepPurge: true) }) {
                        Text("深度 Purge")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(Theme.skyLight)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 7)
                            .background(
                                RoundedRectangle(cornerRadius: 7)
                                    .fill(Theme.bgDeep)
                                    .overlay(RoundedRectangle(cornerRadius: 7).strokeBorder(Theme.sky.opacity(0.45), lineWidth: 1))
                            )
                    }
                    .buttonStyle(.plain)
                    .disabled(state.isBoostingMemory)
                    .help("调用 macOS 系统 purge 释放磁盘文件缓存（需触控 ID 或密码授权）")

                    Text(state.boostResultText)
                        .font(.system(size: 10.5))
                        .foregroundColor(state.boostResultPositive ? Theme.emeraldLight : Theme.textMuted)
                        .lineLimit(1)
                }

                if !state.memoryStats.topProcesses.isEmpty {
                    HStack(spacing: 6) {
                        Text("高占用:")
                            .font(.system(size: 10, weight: .semibold))
                            .foregroundColor(Theme.textSubtle)
                        ForEach(state.memoryStats.topProcesses.prefix(3)) { proc in
                            Text("\(proc.name) \(proc.formattedSize)")
                                .font(.system(size: 10))
                                .foregroundColor(Theme.textSecondary)
                                .padding(.horizontal, 6)
                                .padding(.vertical, 2.5)
                                .background(RoundedRectangle(cornerRadius: 5).fill(Theme.bgDeep))
                                .lineLimit(1)
                        }
                        Spacer(minLength: 0)
                    }
                }

                Toggle(isOn: Binding(
                    get: { state.config.autoBoost },
                    set: { v in state.updateConfig { $0.autoBoost = v } }
                )) {
                    Text("内存超过 85% 时自动温和优化（每 10 分钟最多一次）")
                        .font(.system(size: 11))
                        .foregroundColor(Theme.textMuted)
                }
                .toggleStyle(.checkbox)
            }
        }
    }

    // MARK: Card 5 — macOS Menu Bar & Startup Settings

    private var menuBarPreferencesCard: some View {
        cardContainer {
            VStack(alignment: .leading, spacing: 8) {
                Text("macOS 顶栏交互与启动设置")
                    .font(.system(size: 12.5, weight: .bold))
                    .foregroundColor(Theme.textSecondary)

                HStack {
                    Toggle(isOn: Binding(
                        get: { state.config.hoverPreviewEnabled },
                        set: { v in state.updateConfig { $0.hoverPreviewEnabled = v } }
                    )) {
                        Text("鼠标悬停顶栏直接展开预览与开关面板")
                            .font(.system(size: 11.5))
                            .foregroundColor(Theme.textPrimary)
                    }
                    .toggleStyle(.checkbox)
                    Spacer()
                }

                HStack {
                    Text("顶栏常驻显示：")
                        .font(.system(size: 11.5))
                        .foregroundColor(Theme.textMuted)
                    Picker("", selection: Binding(
                        get: { state.config.menuBarMode },
                        set: { v in state.updateConfig { $0.menuBarMode = v } }
                    )) {
                        ForEach(MenuBarDisplayMode.allCases) { mode in
                            Text(mode.title).tag(mode)
                        }
                    }
                    .labelsHidden()
                    .frame(width: 165)

                    Spacer()

                    Toggle(isOn: Binding(
                        get: { state.config.launchAtLogin },
                        set: { v in state.updateConfig { $0.launchAtLogin = v } }
                    )) {
                        Text("开机自启")
                            .font(.system(size: 11.5))
                            .foregroundColor(Theme.textPrimary)
                    }
                    .toggleStyle(.checkbox)
                }
            }
        }
    }

    // MARK: Footer Buttons

    private var footerButtons: some View {
        HStack(spacing: 12) {
            Button(action: onHideToMenuBar) {
                Text("挂入顶部菜单栏")
                    .font(.system(size: 12.5, weight: .bold))
                    .foregroundColor(Theme.textSecondary)
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 9)
                    .background(
                        RoundedRectangle(cornerRadius: 8, style: .continuous)
                            .fill(Theme.cardFill)
                            .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(Theme.cardBorder, lineWidth: 1))
                    )
            }
            .buttonStyle(.plain)

            Button(action: onQuit) {
                Text("彻底退出 (恢复休眠)")
                    .font(.system(size: 12.5, weight: .bold))
                    .foregroundColor(Theme.dangerText)
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 9)
                    .background(
                        RoundedRectangle(cornerRadius: 8, style: .continuous)
                            .fill(Theme.dangerBg)
                            .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(Theme.dangerBorder, lineWidth: 1))
                    )
            }
            .buttonStyle(.plain)
        }
    }

    private func cardContainer<Content: View>(@ViewBuilder _ content: () -> Content) -> some View {
        content()
            .padding(13)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(
                RoundedRectangle(cornerRadius: 12, style: .continuous)
                    .fill(Theme.cardFill)
                    .overlay(
                        RoundedRectangle(cornerRadius: 12, style: .continuous)
                            .strokeBorder(Theme.cardBorder, lineWidth: 1)
                    )
            )
    }
}
