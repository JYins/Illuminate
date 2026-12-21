import Foundation

/// Queries official local Codex (`codex app-server`) and Antigravity (`agy usage --json`) CLIs
/// with smart macOS multi-candidate binary discovery and automatic fallback.
enum QuotaService {
    private static var cachedWorkingCodexPath: String?
    private static var cachedWorkingAgyPath: String?
    private static let cacheLock = NSLock()

    // MARK: - Rich Environment for GUI .app Subprocesses

    private static func buildSubprocessEnvironment() -> [String: String] {
        var env = ProcessInfo.processInfo.environment
        let home = FileManager.default.homeDirectoryForCurrentUser.path
        let extraPaths = [
            "\(home)/.local/bin",
            "\(home)/.gemini/antigravity/bin",
            "\(home)/.antigravity/antigravity/bin",
            "\(home)/.cargo/bin",
            "\(home)/.npm-global/bin",
            "/opt/homebrew/bin",
            "/opt/homebrew/sbin",
            "/usr/local/bin",
            "/usr/bin",
            "/bin",
            "/usr/sbin",
            "/sbin"
        ]
        let existing = (env["PATH"] ?? "").split(separator: ":").map(String.init)
        var merged: [String] = []
        for p in extraPaths + existing {
            if !p.isEmpty && !merged.contains(p) {
                merged.append(p)
            }
        }
        env["PATH"] = merged.joined(separator: ":")
        env["HOME"] = home
        return env
    }

    // MARK: - Codex Quota via Official `codex app-server` JSON-RPC

    static func fetchCodexQuota() -> QuotaSnapshot {
        let candidates = discoverCodexCandidates()
        if candidates.isEmpty {
            return QuotaSnapshot(providerTitle: "Codex", errorMessage: "未检测到 Codex App / CLI")
        }

        var lastError = "读取 Codex 额度失败（请确认已登录）"
        for candidate in candidates {
            let attempt = queryCodexBinary(at: candidate)
            if attempt.success {
                cacheLock.lock()
                cachedWorkingCodexPath = candidate
                cacheLock.unlock()
                return attempt
            }
            if let err = attempt.errorMessage, !err.isEmpty {
                lastError = err
            }
            // If this binary explicitly returned a JSON-RPC auth error (binary works, just not logged in),
            // don't keep trying other broken binaries — return the meaningful auth message.
            if attempt.needsLogin {
                return attempt
            }
        }

        return QuotaSnapshot(providerTitle: "Codex", errorMessage: lastError)
    }

    private static func queryCodexBinary(at path: String) -> QuotaSnapshot {
        var snap = QuotaSnapshot(providerTitle: "Codex", resolvedBinaryPath: path)
        let proc = Process()
        proc.executableURL = URL(fileURLWithPath: path)
        proc.arguments = ["app-server"]
        proc.environment = buildSubprocessEnvironment()

        let stdinPipe = Pipe()
        let stdoutPipe = Pipe()
        let stderrPipe = Pipe()
        proc.standardInput = stdinPipe
        proc.standardOutput = stdoutPipe
        proc.standardError = stderrPipe

        do {
            try proc.run()
        } catch {
            snap.errorMessage = "无法启动 Codex CLI"
            return snap
        }

        // Drain stderr asynchronously so child never blocks
        let stderrLock = NSLock()
        var stderrText = ""
        DispatchQueue.global(qos: .utility).async {
            let data = stderrPipe.fileHandleForReading.readDataToEndOfFile()
            if let text = String(data: data, encoding: .utf8) {
                stderrLock.lock()
                stderrText = text
                stderrLock.unlock()
            }
        }

        let doneSem = DispatchSemaphore(value: 0)
        var rateLimitJsonLine: String?
        let lineLock = NSLock()

        DispatchQueue.global(qos: .userInitiated).async {
            defer { doneSem.signal() }
            let handle = stdoutPipe.fileHandleForReading
            var buffer = Data()
            var initialized = false

            while true {
                let chunk = handle.availableData
                if chunk.isEmpty { break }
                buffer.append(chunk)

                while let nlIndex = buffer.firstIndex(of: 0x0A) {
                    let lineData = buffer[..<nlIndex]
                    buffer.removeSubrange(...nlIndex)
                    guard let lineStr = String(data: lineData, encoding: .utf8) else { continue }
                    let trimmed = lineStr.trimmingCharacters(in: .whitespacesAndNewlines)
                    guard trimmed.hasPrefix("{") else { continue }
                    guard let obj = try? JSONSerialization.jsonObject(with: Data(trimmed.utf8)) as? [String: Any] else {
                        continue
                    }

                    let msgId = intValue(obj["id"], fallback: -1)
                    if msgId == 1 && !initialized {
                        initialized = true
                        let followUp = "{\"method\":\"initialized\",\"params\":{}}\n{\"id\":2,\"method\":\"account/rateLimits/read\",\"params\":{}}\n"
                        if let d = followUp.data(using: .utf8) {
                            try? stdinPipe.fileHandleForWriting.write(contentsOf: d)
                        }
                    } else if msgId == 2 {
                        lineLock.lock()
                        rateLimitJsonLine = trimmed
                        lineLock.unlock()
                        return
                    }
                }
            }
        }

        // Send JSON-RPC initialize request
        let initReq = "{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"illuminate\",\"version\":\"1.2.0\"}}}\n"
        if let initData = initReq.data(using: .utf8) {
            try? stdinPipe.fileHandleForWriting.write(contentsOf: initData)
        }

        let waitRes = doneSem.wait(timeout: .now() + 10.0)
        try? stdinPipe.fileHandleForWriting.close()
        terminateQuietly(proc)

        if waitRes == .timedOut {
            snap.errorMessage = "查询 Codex 额度超时"
            return snap
        }

        lineLock.lock()
        let jsonLine = rateLimitJsonLine
        lineLock.unlock()

        guard let validJson = jsonLine, !validJson.isEmpty else {
            stderrLock.lock()
            let errLower = stderrText.lowercased()
            stderrLock.unlock()
            if errLower.contains("enoent") {
                snap.errorMessage = "Codex CLI 依赖缺失"
            } else {
                snap.errorMessage = "读取 Codex 额度失败（请确认已登录）"
            }
            return snap
        }

        parseCodexResponse(validJson, into: &snap)
        return snap
    }

    private static func parseCodexResponse(_ json: String, into snap: inout QuotaSnapshot) {
        guard let root = try? JSONSerialization.jsonObject(with: Data(json.utf8)) as? [String: Any] else {
            snap.errorMessage = "Codex 返回格式异常"
            return
        }

        if let errObj = root["error"] as? [String: Any] {
            let msg = (errObj["message"] as? String) ?? ""
            snap.needsLogin = true
            snap.errorMessage = msg.isEmpty ? "Codex 未登录订阅账号" : msg
            return
        }

        guard let result = root["result"] as? [String: Any] else {
            snap.errorMessage = "未获取到 Codex 额度数据"
            return
        }

        var limits = result["rateLimits"] as? [String: Any]
        if limits == nil, let byId = result["rateLimitsByLimitId"] as? [String: Any] {
            limits = byId["codex"] as? [String: Any] ?? byId.values.first as? [String: Any]
        }

        guard let validLimits = limits else {
            snap.errorMessage = "当前账号无订阅额度信息"
            return
        }

        if let plan = validLimits["planType"] as? String, !plan.isEmpty {
            let pretty = plan.prefix(1).uppercased() + plan.dropFirst()
            snap.providerTitle = "Codex (\(pretty))"
        }

        let primary = validLimits["primary"] as? [String: Any]
        let secondary = validLimits["secondary"] as? [String: Any]

        var weeklyBucket: [String: Any]?
        var shortBucket: [String: Any]?

        assignCodexBucket(primary, weekly: &weeklyBucket, shortWin: &shortBucket)
        assignCodexBucket(secondary, weekly: &weeklyBucket, shortWin: &shortBucket)

        if weeklyBucket == nil { weeklyBucket = secondary ?? primary }
        if shortBucket == nil {
            if let p = primary, let w = weeklyBucket,
               intValue(p["windowDurationMins"], fallback: -1) != intValue(w["windowDurationMins"], fallback: -2) {
                shortBucket = p
            }
        }

        if let wb = weeklyBucket {
            let used = doubleValue(wb["usedPercent"], fallback: -1)
            if used >= 0 {
                snap.weeklyRemainingPct = clampPct(100.0 - used)
            }
            let resetsAt = doubleValue(wb["resetsAt"], fallback: 0)
            if resetsAt > 0 {
                snap.weeklyResetDate = Date(timeIntervalSince1970: resetsAt)
            }
        }

        if let sb = shortBucket {
            let used = doubleValue(sb["usedPercent"], fallback: -1)
            if used >= 0 {
                snap.fiveHourRemainingPct = clampPct(100.0 - used)
            }
            let resetsAt = doubleValue(sb["resetsAt"], fallback: 0)
            if resetsAt > 0 {
                snap.fiveHourResetDate = Date(timeIntervalSince1970: resetsAt)
            }
        }

        if snap.weeklyRemainingPct >= 0 || snap.fiveHourRemainingPct >= 0 {
            snap.success = true
        } else {
            snap.errorMessage = "Codex 未返回有效额度数值"
        }
    }

    private static func assignCodexBucket(
        _ bucket: [String: Any]?,
        weekly: inout [String: Any]?,
        shortWin: inout [String: Any]?
    ) {
        guard let b = bucket else { return }
        let mins = intValue(b["windowDurationMins"], fallback: 0)
        if mins >= 1440 {
            if weekly == nil { weekly = b }
        } else if mins > 0 {
            if shortWin == nil { shortWin = b }
        }
    }

    // MARK: - Antigravity Quota via Official `agy usage --json`

    static func fetchAntigravityQuota() -> QuotaSnapshot {
        let candidates = discoverAgyCandidates()
        if candidates.isEmpty {
            return QuotaSnapshot(providerTitle: "Antigravity", errorMessage: "未检测到 Antigravity CLI (agy)")
        }

        var lastSnap = QuotaSnapshot(providerTitle: "Antigravity", errorMessage: "未获取到 Antigravity 额度")
        for candidate in candidates {
            let attempt = queryAgyBinary(at: candidate)
            if attempt.success {
                cacheLock.lock()
                cachedWorkingAgyPath = candidate
                cacheLock.unlock()
                return attempt
            }
            lastSnap = attempt
            if attempt.needsLogin {
                return attempt
            }
        }
        return lastSnap
    }

    private static func queryAgyBinary(at path: String) -> QuotaSnapshot {
        var snap = QuotaSnapshot(providerTitle: "Antigravity", resolvedBinaryPath: path)
        let proc = Process()
        proc.executableURL = URL(fileURLWithPath: path)
        proc.arguments = ["usage", "--json"]
        proc.environment = buildSubprocessEnvironment()

        let stdoutPipe = Pipe()
        let stderrPipe = Pipe()
        proc.standardOutput = stdoutPipe
        proc.standardError = stderrPipe

        do {
            try proc.run()
        } catch {
            snap.errorMessage = "无法启动 agy CLI"
            return snap
        }

        let group = DispatchGroup()
        var stdoutData = Data()
        var stderrData = Data()

        group.enter()
        DispatchQueue.global(qos: .userInitiated).async {
            stdoutData = stdoutPipe.fileHandleForReading.readDataToEndOfFile()
            group.leave()
        }
        group.enter()
        DispatchQueue.global(qos: .userInitiated).async {
            stderrData = stderrPipe.fileHandleForReading.readDataToEndOfFile()
            group.leave()
        }

        let doneSem = DispatchSemaphore(value: 0)
        DispatchQueue.global(qos: .userInitiated).async {
            proc.waitUntilExit()
            doneSem.signal()
        }

        if doneSem.wait(timeout: .now() + 14.0) == .timedOut {
            terminateQuietly(proc)
            snap.errorMessage = "查询 Antigravity 额度超时"
            return snap
        }

        _ = group.wait(timeout: .now() + 1.5)

        let rawOut = (String(data: stdoutData, encoding: .utf8) ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        let rawErr = (String(data: stderrData, encoding: .utf8) ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        let combinedLower = (rawOut + "\n" + rawErr).lowercased()

        if combinedLower.contains("please sign in") || combinedLower.contains("not signed in") || combinedLower.contains("login") {
            snap.needsLogin = true
            snap.errorMessage = "agy 未登录（点击登录）"
            return snap
        }

        guard let startIdx = rawOut.firstIndex(of: "{"),
              let endIdx = rawOut.lastIndex(of: "}"),
              endIdx > startIdx else {
            snap.errorMessage = "未获取到 Antigravity 额度（请确认已登录 agy）"
            return snap
        }

        let jsonStr = String(rawOut[startIdx...endIdx])
        parseAntigravityResponse(jsonStr, into: &snap)
        return snap
    }

    private static func parseAntigravityResponse(_ json: String, into snap: inout QuotaSnapshot) {
        guard let root = try? JSONSerialization.jsonObject(with: Data(json.utf8)) as? [String: Any] else {
            snap.errorMessage = "Antigravity 返回格式异常"
            return
        }

        let command = root["command"] as? [String: Any]
        let data = command?["data"] as? [String: Any]
        let groups = data?["groups"] as? [[String: Any]]

        guard let validGroups = groups, !validGroups.isEmpty else {
            let resp = (root["response"] as? String) ?? ""
            let firstLine = resp.split(separator: "\n").first.map(String.init) ?? ""
            if firstLine.lowercased().contains("sign in") {
                snap.needsLogin = true
                snap.errorMessage = "agy 未登录（点击登录）"
            } else {
                snap.errorMessage = firstLine.isEmpty ? "未返回额度分组信息" : firstLine
            }
            return
        }

        var geminiGroup: [String: Any]?
        var thirdPartyGroup: [String: Any]?

        for g in validGroups {
            let name = (g["name"] as? String) ?? ""
            if name.range(of: "gemini", options: .caseInsensitive) != nil && geminiGroup == nil {
                geminiGroup = g
            } else if thirdPartyGroup == nil {
                thirdPartyGroup = g
            }
        }
        if geminiGroup == nil {
            geminiGroup = validGroups.first
        }

        if let gg = geminiGroup, let buckets = gg["buckets"] as? [[String: Any]] {
            for b in buckets {
                let window = ((b["window"] as? String) ?? "").lowercased()
                let id = ((b["id"] as? String) ?? "").lowercased()
                let frac = doubleValue(b["remaining_fraction"], fallback: -1)
                let resetDate = parseIsoDate(b["reset_time"] as? String)

                if window == "weekly" || id.contains("weekly") {
                    if frac >= 0 { snap.weeklyRemainingPct = clampPct(frac * 100.0) }
                    snap.weeklyResetDate = resetDate
                } else if window == "5h" || id.contains("5h") {
                    if frac >= 0 { snap.fiveHourRemainingPct = clampPct(frac * 100.0) }
                    snap.fiveHourResetDate = resetDate
                }
            }
        }

        if let tg = thirdPartyGroup {
            snap.secondaryGroupLabel = "Claude/GPT"
            if let buckets = tg["buckets"] as? [[String: Any]] {
                for b in buckets {
                    let window = ((b["window"] as? String) ?? "").lowercased()
                    let id = ((b["id"] as? String) ?? "").lowercased()
                    let frac = doubleValue(b["remaining_fraction"], fallback: -1)
                    if window == "weekly" || id.contains("weekly") {
                        if frac >= 0 { snap.secondaryWeeklyRemainingPct = clampPct(frac * 100.0) }
                    }
                }
            }
        }

        if snap.weeklyRemainingPct >= 0 || snap.fiveHourRemainingPct >= 0 {
            snap.success = true
        } else {
            snap.errorMessage = "当前方案未返回周剩余额度"
        }
    }

    // MARK: - macOS Binary Discovery

    static func discoverCodexCandidates() -> [String] {
        let fm = FileManager.default
        let home = fm.homeDirectoryForCurrentUser.path
        var raw: [String] = []

        cacheLock.lock()
        if let cached = cachedWorkingCodexPath { raw.append(cached) }
        cacheLock.unlock()

        // 1. Official Desktop App bundled native binaries (most reliable, no node dependency)
        raw.append(contentsOf: [
            "/Applications/Codex.app/Contents/Resources/codex",
            "/Applications/Codex.app/Contents/Resources/codex-cli/bin/codex",
            "\(home)/Applications/Codex.app/Contents/Resources/codex",
            "/Applications/ChatGPT.app/Contents/Resources/codex-cli/bin/codex",
            "\(home)/Applications/ChatGPT.app/Contents/Resources/codex-cli/bin/codex"
        ])

        // 2. Common CLI install locations (Homebrew, local, cargo, npm)
        raw.append(contentsOf: [
            "\(home)/.local/bin/codex",
            "\(home)/.cargo/bin/codex",
            "/opt/homebrew/bin/codex",
            "/usr/local/bin/codex",
            "\(home)/.npm-global/bin/codex"
        ])

        // 3. PATH entries
        if let pathEnv = ProcessInfo.processInfo.environment["PATH"] {
            for dir in pathEnv.split(separator: ":") {
                raw.append("\(dir)/codex")
            }
        }

        // 4. VS Code & Cursor OpenAI Codex extension bundled binaries
        let extRoots = [
            "\(home)/.vscode/extensions",
            "\(home)/.cursor/extensions",
            "\(home)/.vscode-insiders/extensions"
        ]
        for root in extRoots {
            if let items = try? fm.contentsOfDirectory(atPath: root) {
                let matches = items.filter { $0.hasPrefix("openai.chatgpt-") }.sorted().reversed()
                for dir in matches {
                    raw.append("\(root)/\(dir)/bin/darwin-arm64/codex")
                    raw.append("\(root)/\(dir)/bin/darwin-x86_64/codex")
                    raw.append("\(root)/\(dir)/bin/macos-aarch64/codex")
                    raw.append("\(root)/\(dir)/bin/macos-x86_64/codex")
                }
            }
        }

        return deduplicateExecutables(raw)
    }

    static func discoverAgyCandidates() -> [String] {
        let fm = FileManager.default
        let home = fm.homeDirectoryForCurrentUser.path
        var raw: [String] = []

        cacheLock.lock()
        if let cached = cachedWorkingAgyPath { raw.append(cached) }
        cacheLock.unlock()

        raw.append(contentsOf: [
            "\(home)/.local/bin/agy",
            "\(home)/.gemini/antigravity/bin/agy",
            "\(home)/.antigravity/antigravity/bin/agy",
            "/opt/homebrew/bin/agy",
            "/usr/local/bin/agy"
        ])

        if let pathEnv = ProcessInfo.processInfo.environment["PATH"] {
            for dir in pathEnv.split(separator: ":") {
                raw.append("\(dir)/agy")
            }
        }

        return deduplicateExecutables(raw)
    }

    private static func deduplicateExecutables(_ paths: [String]) -> [String] {
        let fm = FileManager.default
        var seen = Set<String>()
        var result: [String] = []
        for p in paths {
            guard !p.isEmpty, fm.isExecutableFile(atPath: p) else { continue }
            let resolved = URL(fileURLWithPath: p).resolvingSymlinksInPath().path
            if !seen.contains(resolved) {
                seen.insert(resolved)
                result.append(p)
            }
        }
        return result
    }

    static func openTerminalForAgyLogin() {
        let agyPath = discoverAgyCandidates().first ?? "agy"
        let escaped = agyPath.replacingOccurrences(of: "\"", with: "\\\"")
        let script = """
        tell application "Terminal"
            activate
            do script "\\"\(escaped)\\" login"
        end tell
        """
        let proc = Process()
        proc.executableURL = URL(fileURLWithPath: "/usr/bin/osascript")
        proc.arguments = ["-e", script]
        try? proc.run()
    }

    // MARK: - Utilities

    private static func terminateQuietly(_ proc: Process) {
        if proc.isRunning {
            proc.terminate()
            DispatchQueue.global(qos: .background).asyncAfter(deadline: .now() + 0.4) {
                if proc.isRunning {
                    kill(proc.processIdentifier, SIGKILL)
                }
            }
        }
    }

    private static func intValue(_ val: Any?, fallback: Int) -> Int {
        if let i = val as? Int { return i }
        if let n = val as? NSNumber { return n.intValue }
        if let s = val as? String, let i = Int(s) { return i }
        return fallback
    }

    private static func doubleValue(_ val: Any?, fallback: Double) -> Double {
        if let d = val as? Double { return d }
        if let n = val as? NSNumber { return n.doubleValue }
        if let s = val as? String, let d = Double(s) { return d }
        return fallback
    }

    private static func clampPct(_ pct: Double) -> Double {
        return max(0, min(100, pct))
    }

    private static func parseIsoDate(_ str: String?) -> Date? {
        guard let s = str, !s.isEmpty else { return nil }
        let f1 = ISO8601DateFormatter()
        f1.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        if let d = f1.date(from: s), d.timeIntervalSince1970 > 86400 { return d }

        let f2 = ISO8601DateFormatter()
        f2.formatOptions = [.withInternetDateTime]
        if let d = f2.date(from: s), d.timeIntervalSince1970 > 86400 { return d }

        return nil
    }
}
