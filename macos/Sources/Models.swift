import Foundation
import SwiftUI
import AppKit

// MARK: - Theme Palette (matches Illuminate dark slate & amber aesthetic)

enum Theme {
    static let bgDeep = Color(red: 15/255, green: 23/255, blue: 42/255)         // #0F172A
    static let cardFill = Color(red: 30/255, green: 41/255, blue: 59/255)       // #1E293B
    static let cardBorder = Color(red: 51/255, green: 65/255, blue: 85/255)     // #334155
    static let textPrimary = Color(red: 248/255, green: 250/255, blue: 252/255) // #F8FAFC
    static let textSecondary = Color(red: 203/255, green: 213/255, blue: 225/255) // #CBD5E1
    static let textMuted = Color(red: 148/255, green: 163/255, blue: 184/255)   // #94A3B8
    static let textSubtle = Color(red: 100/255, green: 116/255, blue: 139/255)  // #64748B

    static let amberGlow = Color(red: 254/255, green: 240/255, blue: 138/255)   // #FEF08A
    static let amber = Color(red: 245/255, green: 158/255, blue: 11/255)        // #F59E0B
    static let amberBright = Color(red: 251/255, green: 191/255, blue: 36/255)  // #FBBF24
    static let emerald = Color(red: 16/255, green: 185/255, blue: 129/255)      // #10B981
    static let emeraldLight = Color(red: 52/255, green: 211/255, blue: 153/255) // #34D399
    static let violet = Color(red: 139/255, green: 92/255, blue: 246/255)       // #8B5CF6
    static let violetLight = Color(red: 167/255, green: 139/255, blue: 250/255) // #A78BFA
    static let sky = Color(red: 14/255, green: 165/255, blue: 233/255)          // #0EA5E9
    static let skyLight = Color(red: 56/255, green: 189/255, blue: 248/255)     // #38BDF8
    static let red = Color(red: 239/255, green: 68/255, blue: 68/255)           // #EF4444
    static let redLight = Color(red: 248/255, green: 113/255, blue: 113/255)    // #F87171
    static let dangerBg = Color(red: 69/255, green: 26/255, blue: 36/255)
    static let dangerBorder = Color(red: 185/255, green: 28/255, blue: 28/255)
    static let dangerText = Color(red: 254/255, green: 202/255, blue: 202/255)

    static let nsBgDeep = NSColor(red: 15/255, green: 23/255, blue: 42/255, alpha: 0.97)
    static let nsCardBorder = NSColor(red: 51/255, green: 65/255, blue: 85/255, alpha: 1.0)
}

// MARK: - AI Quota Snapshot

struct QuotaSnapshot: Equatable {
    var success: Bool = false
    var providerTitle: String
    var errorMessage: String? = nil
    var needsLogin: Bool = false
    var weeklyRemainingPct: Double = -1
    var weeklyResetDate: Date? = nil
    var fiveHourRemainingPct: Double = -1
    var fiveHourResetDate: Date? = nil
    var secondaryWeeklyRemainingPct: Double = -1
    var secondaryGroupLabel: String? = nil
    var resolvedBinaryPath: String? = nil

    var primaryDisplayPct: Double {
        if weeklyRemainingPct >= 0 { return weeklyRemainingPct }
        if fiveHourRemainingPct >= 0 { return fiveHourRemainingPct }
        return -1
    }

    var isWeeklyPrimary: Bool {
        return weeklyRemainingPct >= 0
    }
}

// MARK: - Memory Snapshot

enum MemoryPressureLevel: Int, Equatable {
    case normal = 1
    case warning = 2
    case critical = 4

    var label: String {
        switch self {
        case .normal: return "正常"
        case .warning: return "偏高"
        case .critical: return "紧张"
        }
    }

    var color: Color {
        switch self {
        case .normal: return Theme.emeraldLight
        case .warning: return Theme.amberBright
        case .critical: return Theme.redLight
        }
    }
}

struct ProcessMemInfo: Identifiable, Equatable {
    let id: Int32
    let name: String
    let rssBytes: UInt64

    var formattedSize: String {
        let mb = Double(rssBytes) / (1024.0 * 1024.0)
        if mb >= 1024.0 {
            return String(format: "%.1fG", mb / 1024.0)
        }
        return String(format: "%.0fM", mb)
    }
}

struct MemoryStats: Equatable {
    var totalBytes: UInt64 = 0
    var usedBytes: UInt64 = 0
    var appBytes: UInt64 = 0
    var wiredBytes: UInt64 = 0
    var compressedBytes: UInt64 = 0
    var cachedBytes: UInt64 = 0
    var purgeableBytes: UInt64 = 0
    var freeBytes: UInt64 = 0
    var swapUsedBytes: UInt64 = 0
    var swapTotalBytes: UInt64 = 0
    var pressureLevel: MemoryPressureLevel = .normal
    var topProcesses: [ProcessMemInfo] = []

    var totalGB: Double { Double(totalBytes) / 1_073_741_824.0 }
    var usedGB: Double { Double(usedBytes) / 1_073_741_824.0 }
    var cachedGB: Double { Double(cachedBytes) / 1_073_741_824.0 }
    var swapUsedGB: Double { Double(swapUsedBytes) / 1_073_741_824.0 }

    var usedPercent: Double {
        guard totalBytes > 0 else { return 0 }
        return min(100, max(0, (Double(usedBytes) / Double(totalBytes)) * 100.0))
    }

    var availableBytes: UInt64 {
        if totalBytes > usedBytes { return totalBytes - usedBytes }
        return freeBytes
    }
}

// MARK: - User Configuration

enum MenuBarDisplayMode: String, Codable, CaseIterable, Identifiable {
    case iconAndQuota = "icon_quota"
    case iconOnly = "icon_only"
    case iconQuotaRam = "icon_quota_ram"

    var id: String { rawValue }

    var title: String {
        switch self {
        case .iconAndQuota: return "图标 + 额度"
        case .iconOnly: return "仅图标"
        case .iconQuotaRam: return "图标 + 额度 + 内存"
        }
    }
}

struct AppConfig: Codable, Equatable {
    var hkCtrl: Bool = true
    var hkOption: Bool = false
    var hkShift: Bool = false
    var hkCommand: Bool = false
    var hkKey: String = "I"
    var useHardwarePowerOff: Bool = false
    var autoBoost: Bool = false
    var hoverPreviewEnabled: Bool = true
    var menuBarMode: MenuBarDisplayMode = .iconAndQuota
    var launchAtLogin: Bool = false

    static var configURL: URL {
        let fm = FileManager.default
        let appSupport = fm.urls(for: .applicationSupportDirectory, in: .userDomainMask).first
            ?? fm.homeDirectoryForCurrentUser.appendingPathComponent("Library/Application Support")
        let dir = appSupport.appendingPathComponent("Illuminate", isDirectory: true)
        try? fm.createDirectory(at: dir, withIntermediateDirectories: true)
        return dir.appendingPathComponent("settings.json")
    }

    static func load() -> AppConfig {
        guard let data = try? Data(contentsOf: configURL),
              var decoded = try? JSONDecoder().decode(AppConfig.self, from: data) else {
            return AppConfig()
        }
        if !decoded.hkCtrl && !decoded.hkOption && !decoded.hkShift && !decoded.hkCommand {
            decoded.hkCtrl = true
        }
        return decoded
    }

    func save() {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        if let data = try? encoder.encode(self) {
            try? data.write(to: AppConfig.configURL, options: .atomic)
        }
    }

    var hotkeyDisplayName: String {
        var parts: [String] = []
        if hkCtrl { parts.append("⌃") }
        if hkOption { parts.append("⌥") }
        if hkShift { parts.append("⇧") }
        if hkCommand { parts.append("⌘") }
        parts.append(hkKey)
        return parts.joined()
    }

    var hotkeyReadableName: String {
        var parts: [String] = []
        if hkCtrl { parts.append("Ctrl") }
        if hkOption { parts.append("Option") }
        if hkShift { parts.append("Shift") }
        if hkCommand { parts.append("Cmd") }
        parts.append(hkKey)
        return parts.joined(separator: " + ")
    }
}

// MARK: - Formatting Helpers

enum Formatters {
    static func formatPct(_ pct: Double) -> String {
        guard pct >= 0 else { return "--" }
        let rounded = (pct * 10.0).rounded() / 10.0
        if abs(rounded - rounded.rounded()) < 0.05 {
            return "\(Int(rounded.rounded()))%"
        }
        return String(format: "%.1f%%", rounded)
    }

    static func formatCompactPct(_ pct: Double) -> String {
        guard pct >= 0 else { return "--" }
        return "\(Int(pct.rounded()))%"
    }

    static func formatResetCountdown(_ resetDate: Date?) -> String {
        guard let date = resetDate else { return "" }
        let seconds = date.timeIntervalSinceNow
        if seconds <= 60 { return "即将重置" }
        let totalMins = Int(seconds / 60)
        let days = totalMins / (24 * 60)
        let hours = (totalMins % (24 * 60)) / 60
        let mins = totalMins % 60
        if days >= 1 {
            return "\(days)天\(hours)小时后重置"
        }
        if hours >= 1 {
            return "\(hours)小时\(mins)分后重置"
        }
        return "\(max(1, mins))分钟后重置"
    }

    static func formatUptime(since start: Date) -> String {
        let elapsed = max(0, Int(Date().timeIntervalSince(start)))
        let h = elapsed / 3600
        let m = (elapsed % 3600) / 60
        let s = elapsed % 60
        return String(format: "%02d:%02d:%02d", h, m, s)
    }

    static func remainingColor(for pct: Double, normal: Color) -> Color {
        if pct < 0 { return Theme.textSubtle }
        if pct <= 15 { return Theme.redLight }
        if pct <= 35 { return Theme.amberBright }
        return normal
    }

    static func remainingBarColor(for pct: Double, normal: Color) -> Color {
        if pct <= 15 { return Theme.red }
        if pct <= 35 { return Theme.amber }
        return normal
    }

    static func usageBarColor(for pct: Double) -> Color {
        if pct >= 85 { return Theme.red }
        if pct >= 70 { return Theme.amber }
        return Theme.sky
    }
}
