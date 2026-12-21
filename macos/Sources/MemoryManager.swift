import Foundation
import Darwin

/// Accurate macOS memory telemetry (matching Activity Monitor) and gentle memory reclamation.
final class MemoryManager {

    static func readMemoryStats(includeTopProcesses: Bool = true) -> MemoryStats {
        var stats = MemoryStats()

        // 1. Total physical RAM via hw.memsize
        var memSize: UInt64 = 0
        var size = MemoryLayout<UInt64>.size
        if sysctlbyname("hw.memsize", &memSize, &size, nil, 0) == 0 {
            stats.totalBytes = memSize
        }

        // 2. Mach VM statistics (vm_statistics64)
        var vmInfo = vm_statistics64()
        var count = mach_msg_type_number_t(MemoryLayout<vm_statistics64_data_t>.stride / MemoryLayout<integer_t>.stride)
        let host = mach_host_self()
        var pageSize: vm_size_t = 0
        host_page_size(host, &pageSize)
        let pg = UInt64(pageSize > 0 ? pageSize : 16384)

        let kr = withUnsafeMutablePointer(to: &vmInfo) { ptr in
            ptr.withMemoryRebound(to: integer_t.self, capacity: Int(count)) { intPtr in
                host_statistics64(host, HOST_VM_INFO64, intPtr, &count)
            }
        }

        if kr == KERN_SUCCESS {
            let internalPages = UInt64(vmInfo.internal_page_count)
            let purgeablePages = UInt64(vmInfo.purgeable_count)
            let appPages = internalPages > purgeablePages ? (internalPages - purgeablePages) : 0
            let wiredPages = UInt64(vmInfo.wire_count)
            let compressedPages = UInt64(vmInfo.compressor_page_count)
            let externalPages = UInt64(vmInfo.external_page_count)
            let freePages = UInt64(vmInfo.free_count) + UInt64(vmInfo.speculative_count)

            stats.appBytes = appPages * pg
            stats.wiredBytes = wiredPages * pg
            stats.compressedBytes = compressedPages * pg
            stats.usedBytes = stats.appBytes + stats.wiredBytes + stats.compressedBytes
            stats.purgeableBytes = purgeablePages * pg
            stats.cachedBytes = (externalPages + purgeablePages) * pg
            stats.freeBytes = freePages * pg
        }

        // 3. Swap usage via vm.swapusage (xsw_usage)
        var swap = xsw_usage()
        var swapSize = MemoryLayout<xsw_usage>.size
        if sysctlbyname("vm.swapusage", &swap, &swapSize, nil, 0) == 0 {
            stats.swapTotalBytes = swap.xsu_total
            stats.swapUsedBytes = swap.xsu_used
        }

        // 4. Kernel memory pressure level
        stats.pressureLevel = readPressureLevel()

        // 5. Optional top memory consumers
        if includeTopProcesses {
            stats.topProcesses = readTopProcesses(limit: 4)
        }

        return stats
    }

    static func readPressureLevel() -> MemoryPressureLevel {
        var level: Int32 = 1
        var size = MemoryLayout<Int32>.size
        if sysctlbyname("kern.memorystatus_vm_pressure_level", &level, &size, nil, 0) == 0 {
            if level >= 4 { return .critical }
            if level >= 2 { return .warning }
        }
        return .normal
    }

    static func readTopProcesses(limit: Int = 4) -> [ProcessMemInfo] {
        let task = Process()
        task.executableURL = URL(fileURLWithPath: "/bin/ps")
        task.arguments = ["-axo", "pid=,rss=,comm="]
        let pipe = Pipe()
        task.standardOutput = pipe
        task.standardError = FileHandle.nullDevice

        do {
            try task.run()
        } catch {
            return []
        }

        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        task.waitUntilExit()
        guard let output = String(data: data, encoding: .utf8) else { return [] }

        // Group helper processes by readable app/process name so vibecoders see real totals
        var grouped: [String: (pid: Int32, bytes: UInt64)] = [:]
        for line in output.split(separator: "\n") {
            let trimmed = line.trimmingCharacters(in: .whitespaces)
            guard !trimmed.isEmpty else { continue }
            let comps = trimmed.split(maxSplits: 2, omittingEmptySubsequences: true, whereSeparator: { $0.isWhitespace })
            guard comps.count == 3,
                  let pid = Int32(comps[0]),
                  let rssKB = UInt64(comps[1]) else { continue }
            let rawPath = String(comps[2])
            let name = friendlyProcessName(from: rawPath)
            let bytes = rssKB * 1024
            if let existing = grouped[name] {
                grouped[name] = (existing.pid, existing.bytes + bytes)
            } else {
                grouped[name] = (pid, bytes)
            }
        }

        return grouped
            .map { ProcessMemInfo(id: $0.value.pid, name: $0.key, rssBytes: $0.value.bytes) }
            .sorted { $0.rssBytes > $1.rssBytes }
            .prefix(limit)
            .map { $0 }
    }

    private static func friendlyProcessName(from path: String) -> String {
        // Extract ".app" bundle name if inside an application bundle
        if let appRange = path.range(of: ".app/") {
            let prefix = path[..<appRange.lowerBound]
            if let slash = prefix.lastIndex(of: "/") {
                return String(prefix[prefix.index(after: slash)...])
            }
            return String(prefix)
        }
        let base = URL(fileURLWithPath: path).lastPathComponent
        return base.isEmpty ? path : base
    }

    struct BoostResult {
        let message: String
        let freedMB: Double
        let usedPrivilegedPurge: Bool
    }

    /// Performs a gentle, password-free macOS memory reclaim pass:
    /// 1. Clears Illuminate's own URL/image caches.
    /// 2. If passwordless `sudo -n /usr/sbin/purge` is available, uses it directly.
    /// 3. Otherwise performs a safe, pressure-monitored bounded reclaim nudge that evicts
    ///    stale purgeable/inactive file cache without triggering warning pressure or killing apps.
    static func performGentleBoost() -> BoostResult {
        let before = readMemoryStats(includeTopProcesses: false)
        URLCache.shared.removeAllCachedResponses()

        // Try passwordless sudo purge first (instant, zero allocation if user configured sudoers)
        if runPasswordlessPurge() {
            Thread.sleep(forTimeInterval: 0.35)
            let after = readMemoryStats(includeTopProcesses: false)
            return formatResult(before: before, after: after, usedPurge: true)
        }

        // Safe bounded reclaim: only nudge if pressure is currently normal and there is reclaimable cache
        let initialPressure = readPressureLevel()
        if initialPressure == .normal {
            let reclaimTarget = min(
                before.purgeableBytes + before.cachedBytes / 2,
                before.totalBytes / 5 // hard cap at 20% of RAM for complete safety
            )
            let chunkBytes = 16 * 1024 * 1024 // 16 MB steps
            let maxChunks = max(0, min(32, Int(reclaimTarget / UInt64(chunkBytes))))
            var buffers: [UnsafeMutableRawPointer] = []
            buffers.reserveCapacity(maxChunks)

            for _ in 0..<maxChunks {
                // Immediately abort if kernel reports any memory pressure increase
                if readPressureLevel() != .normal { break }
                guard let ptr = malloc(chunkBytes) else { break }
                // Touch 1 byte per 16KB page so VM faults in the pages gently
                let stride = 16384
                var offset = 0
                while offset < chunkBytes {
                    ptr.storeBytes(of: UInt8(1), toByteOffset: offset, as: UInt8.self)
                    offset += stride
                }
                buffers.append(ptr)
                if readPressureLevel() != .normal { break }
            }

            // Immediately release all temporary buffers
            for ptr in buffers {
                free(ptr)
            }
            buffers.removeAll()
        }

        Thread.sleep(forTimeInterval: 0.30)
        let after = readMemoryStats(includeTopProcesses: false)
        return formatResult(before: before, after: after, usedPurge: false)
    }

    /// Deep disk-cache purge via macOS native Touch ID / admin prompt (`/usr/sbin/purge`).
    static func performDeepPurge() -> BoostResult {
        let before = readMemoryStats(includeTopProcesses: false)
        URLCache.shared.removeAllCachedResponses()

        let task = Process()
        task.executableURL = URL(fileURLWithPath: "/usr/bin/osascript")
        task.arguments = ["-e", "do shell script \"/usr/sbin/purge\" with administrator privileges"]
        task.standardOutput = FileHandle.nullDevice
        task.standardError = FileHandle.nullDevice

        do {
            try task.run()
            task.waitUntilExit()
        } catch {
            return BoostResult(message: "无法调用系统 purge", freedMB: 0, usedPrivilegedPurge: false)
        }

        if task.terminationStatus != 0 {
            return BoostResult(message: "已取消深度清理", freedMB: 0, usedPrivilegedPurge: false)
        }

        Thread.sleep(forTimeInterval: 0.45)
        let after = readMemoryStats(includeTopProcesses: false)
        return formatResult(before: before, after: after, usedPurge: true)
    }

    private static func runPasswordlessPurge() -> Bool {
        let task = Process()
        task.executableURL = URL(fileURLWithPath: "/usr/bin/sudo")
        task.arguments = ["-n", "/usr/sbin/purge"]
        task.standardOutput = FileHandle.nullDevice
        task.standardError = FileHandle.nullDevice
        do {
            try task.run()
            task.waitUntilExit()
            return task.terminationStatus == 0
        } catch {
            return false
        }
    }

    private static func formatResult(before: MemoryStats, after: MemoryStats, usedPurge: Bool) -> BoostResult {
        let usedDelta = Int64(before.usedBytes) - Int64(after.usedBytes)
        let cachedDelta = Int64(before.cachedBytes) - Int64(after.cachedBytes)
        let freeDelta = Int64(after.freeBytes) - Int64(before.freeBytes)
        let bestDelta = max(usedDelta, max(freeDelta, cachedDelta))
        let freedMB = bestDelta > 0 ? Double(bestDelta) / (1024.0 * 1024.0) : 0

        let prefix = usedPurge ? "深度清理完成" : "温和优化完成"
        let msg: String
        if freedMB >= 1024 {
            msg = String(format: "%@！已释放 %.2f GB 内存", prefix, freedMB / 1024.0)
        } else if freedMB >= 8 {
            msg = String(format: "%@！已释放 %.0f MB 内存", prefix, freedMB)
        } else {
            msg = "\(prefix)！当前内存调度已较充裕"
        }
        return BoostResult(message: msg, freedMB: freedMB, usedPrivilegedPurge: usedPurge)
    }
}
