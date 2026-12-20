using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace IlluminateApp
{
    static class NativeMethods
    {
        // Execution state (Prevent Sleep & Modern Standby S0)
        public const uint ES_CONTINUOUS = 0x80000000;
        public const uint ES_SYSTEM_REQUIRED = 0x00000001;
        public const uint ES_DISPLAY_REQUIRED = 0x00000002;

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern uint SetThreadExecutionState(uint esFlags);

        // Hotkeys
        public const int WM_HOTKEY = 0x0312;
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;
        public const uint MOD_NOREPEAT = 0x4000;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        // Monitor Power (Hardware Off mode)
        public const int WM_SYSCOMMAND = 0x0112;
        public const int SC_MONITORPOWER = 0xF170;
        public static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool PostMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, UIntPtr dwExtraInfo);
        public const uint MOUSEEVENTF_MOVE = 0x0001;

        // Topmost positioning for blackout curtain
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const uint SWP_NOACTIVATE = 0x0010;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        // Power setting notification (accurate display on/off tracking)
        public const int WM_POWERBROADCAST = 0x0218;
        public const int PBT_POWERSETTINGCHANGE = 0x8013;
        public const int DEVICE_NOTIFY_WINDOW_HANDLE = 0x00000000;
        public static Guid GUID_CONSOLE_DISPLAY_STATE = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        public struct POWERBROADCAST_SETTING
        {
            public Guid PowerSetting;
            public uint DataLength;
            public byte Data;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr RegisterPowerSettingNotification(IntPtr hRecipient, ref Guid PowerSettingGuid, int Flags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterPowerSettingNotification(IntPtr Handle);

        // Memory Info & Working Set Boost
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        public const uint PROCESS_QUERY_INFORMATION = 0x0400;
        public const uint PROCESS_SET_QUOTA = 0x0100;

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GetCurrentProcess();

        [DllImport("psapi.dll", SetLastError = true)]
        public static extern bool EmptyWorkingSet(IntPtr hProcess);

        // Window Drag & Single Instance & DPI
        public const int WM_NCLBUTTONDOWN = 0xA1;
        public const int HT_CAPTION = 0x2;

        [DllImport("user32.dll")]
        public static extern int SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        public static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyIcon(IntPtr hIcon);
    }

    // ================= AI QUOTA MODELS & FETCHERS =================
    class QuotaSnapshot
    {
        public bool Success;
        public string ProviderTitle;
        public string ErrorMessage;
        public double WeeklyRemainingPct = -1;
        public DateTime? WeeklyResetUtc;
        public double FiveHourRemainingPct = -1;
        public DateTime? FiveHourResetUtc;
        public double SecondaryWeeklyRemainingPct = -1; // e.g., Antigravity Claude/GPT weekly
        public string SecondaryGroupLabel;
    }

    static class QuotaService
    {
        private static readonly DateTime UnixEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public static QuotaSnapshot FetchCodexQuota()
        {
            QuotaSnapshot snap = new QuotaSnapshot { ProviderTitle = "Codex" };
            string codexPath = FindCodexExecutable();
            if (string.IsNullOrEmpty(codexPath))
            {
                snap.ErrorMessage = "未检测到 Codex App / CLI";
                return snap;
            }

            Process proc = null;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                if (codexPath.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ||
                    codexPath.EndsWith(".bat", StringComparison.OrdinalIgnoreCase))
                {
                    psi.FileName = "cmd.exe";
                    psi.Arguments = "/c \"\"" + codexPath + "\" app-server\"";
                }
                else
                {
                    psi.FileName = codexPath;
                    psi.Arguments = "app-server";
                }

                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardInput = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;

                proc = Process.Start(psi);
                if (proc == null)
                {
                    snap.ErrorMessage = "无法启动 Codex CLI";
                    return snap;
                }

                // Drain stderr asynchronously so child never deadlocks
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { proc.StandardError.ReadToEnd(); } catch { }
                });

                string rateLimitJsonLine = null;
                Exception readError = null;
                ManualResetEvent doneEvt = new ManualResetEvent(false);

                Thread readerThread = new Thread(() =>
                {
                    try
                    {
                        JavaScriptSerializer jss = new JavaScriptSerializer();
                        bool initialized = false;
                        string line;
                        while ((line = proc.StandardOutput.ReadLine()) != null)
                        {
                            string trimmed = line.Trim();
                            if (!trimmed.StartsWith("{")) continue;
                            Dictionary<string, object> obj = null;
                            try { obj = jss.DeserializeObject(trimmed) as Dictionary<string, object>; }
                            catch { continue; }
                            if (obj == null) continue;

                            int msgId = GetInt(obj, "id", -1);
                            if (msgId == 1 && !initialized)
                            {
                                initialized = true;
                                try
                                {
                                    proc.StandardInput.WriteLine("{\"method\":\"initialized\",\"params\":{}}");
                                    proc.StandardInput.WriteLine("{\"id\":2,\"method\":\"account/rateLimits/read\",\"params\":{}}");
                                    proc.StandardInput.Flush();
                                }
                                catch (Exception ex)
                                {
                                    readError = ex;
                                    break;
                                }
                            }
                            else if (msgId == 2)
                            {
                                rateLimitJsonLine = trimmed;
                                break;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        readError = ex;
                    }
                    finally
                    {
                        try { doneEvt.Set(); } catch { }
                    }
                });
                readerThread.IsBackground = true;
                readerThread.Start();

                // Kick off official Codex app-server JSON-RPC handshake
                proc.StandardInput.WriteLine("{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"illuminate\",\"version\":\"1.1.0\"}}}");
                proc.StandardInput.Flush();

                bool finished = doneEvt.WaitOne(12000);
                try { proc.StandardInput.Close(); } catch { }
                SafeKill(proc);
                doneEvt.Dispose();

                if (!finished)
                {
                    snap.ErrorMessage = "查询 Codex 额度超时";
                    return snap;
                }
                if (readError != null || string.IsNullOrEmpty(rateLimitJsonLine))
                {
                    snap.ErrorMessage = "读取 Codex 额度失败（请确认已登录）";
                    return snap;
                }

                ParseCodexResponse(rateLimitJsonLine, snap);
            }
            catch (Exception ex)
            {
                snap.ErrorMessage = "Codex 读取异常: " + ex.Message;
            }
            finally
            {
                SafeKill(proc);
            }
            return snap;
        }

        private static void ParseCodexResponse(string json, QuotaSnapshot snap)
        {
            JavaScriptSerializer jss = new JavaScriptSerializer();
            Dictionary<string, object> root = jss.DeserializeObject(json) as Dictionary<string, object>;
            if (root == null)
            {
                snap.ErrorMessage = "Codex 返回格式异常";
                return;
            }

            if (root.ContainsKey("error") && root["error"] != null)
            {
                Dictionary<string, object> errObj = root["error"] as Dictionary<string, object>;
                string msg = errObj != null ? GetString(errObj, "message") : "未登录或使用 API Key 模式";
                snap.ErrorMessage = string.IsNullOrEmpty(msg) ? "Codex 未登录订阅账号" : msg;
                return;
            }

            Dictionary<string, object> result = GetDict(root, "result");
            if (result == null)
            {
                snap.ErrorMessage = "未获取到 Codex 额度数据";
                return;
            }

            Dictionary<string, object> limits = GetDict(result, "rateLimits");
            if (limits == null)
            {
                Dictionary<string, object> byId = GetDict(result, "rateLimitsByLimitId");
                if (byId != null)
                {
                    limits = GetDict(byId, "codex");
                    if (limits == null)
                    {
                        foreach (KeyValuePair<string, object> kv in byId)
                        {
                            limits = kv.Value as Dictionary<string, object>;
                            if (limits != null) break;
                        }
                    }
                }
            }

            if (limits == null)
            {
                snap.ErrorMessage = "当前账号无订阅额度信息";
                return;
            }

            string plan = GetString(limits, "planType");
            if (!string.IsNullOrEmpty(plan))
            {
                string prettyPlan = char.ToUpperInvariant(plan[0]) + (plan.Length > 1 ? plan.Substring(1) : "");
                snap.ProviderTitle = "Codex (" + prettyPlan + ")";
            }

            Dictionary<string, object> primary = GetDict(limits, "primary");
            Dictionary<string, object> secondary = GetDict(limits, "secondary");

            Dictionary<string, object> weeklyBucket = null;
            Dictionary<string, object> shortBucket = null;

            AssignCodexBucket(primary, ref weeklyBucket, ref shortBucket);
            AssignCodexBucket(secondary, ref weeklyBucket, ref shortBucket);

            if (weeklyBucket == null) weeklyBucket = secondary ?? primary;
            if (shortBucket == null && primary != weeklyBucket) shortBucket = primary;

            if (weeklyBucket != null)
            {
                double used = GetDouble(weeklyBucket, "usedPercent", -1);
                if (used >= 0)
                    snap.WeeklyRemainingPct = ClampPct(100.0 - used);
                long resetsAt = GetLong(weeklyBucket, "resetsAt", 0);
                if (resetsAt > 0)
                    snap.WeeklyResetUtc = UnixEpoch.AddSeconds(resetsAt);
            }

            if (shortBucket != null)
            {
                double used = GetDouble(shortBucket, "usedPercent", -1);
                if (used >= 0)
                    snap.FiveHourRemainingPct = ClampPct(100.0 - used);
                long resetsAt = GetLong(shortBucket, "resetsAt", 0);
                if (resetsAt > 0)
                    snap.FiveHourResetUtc = UnixEpoch.AddSeconds(resetsAt);
            }

            if (snap.WeeklyRemainingPct >= 0 || snap.FiveHourRemainingPct >= 0)
                snap.Success = true;
            else
                snap.ErrorMessage = "Codex 未返回有效额度数值";
        }

        private static void AssignCodexBucket(Dictionary<string, object> bucket, ref Dictionary<string, object> weekly, ref Dictionary<string, object> shortWin)
        {
            if (bucket == null) return;
            int mins = GetInt(bucket, "windowDurationMins", 0);
            if (mins >= 1440)
            {
                if (weekly == null) weekly = bucket;
            }
            else if (mins > 0)
            {
                if (shortWin == null) shortWin = bucket;
            }
        }

        public static QuotaSnapshot FetchAntigravityQuota()
        {
            QuotaSnapshot snap = new QuotaSnapshot { ProviderTitle = "Antigravity" };
            string agyPath = FindAgyExecutable();
            if (string.IsNullOrEmpty(agyPath))
            {
                snap.ErrorMessage = "未检测到 Antigravity CLI (agy)";
                return snap;
            }

            Process proc = null;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                if (agyPath.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ||
                    agyPath.EndsWith(".bat", StringComparison.OrdinalIgnoreCase))
                {
                    psi.FileName = "cmd.exe";
                    psi.Arguments = "/c \"\"" + agyPath + "\" usage --json\"";
                }
                else
                {
                    psi.FileName = agyPath;
                    psi.Arguments = "usage --json";
                }

                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;

                proc = Process.Start(psi);
                if (proc == null)
                {
                    snap.ErrorMessage = "无法启动 agy CLI";
                    return snap;
                }

                StringBuilder stdoutSb = new StringBuilder();
                StringBuilder stderrSb = new StringBuilder();

                Thread outThread = new Thread(() =>
                {
                    try { stdoutSb.Append(proc.StandardOutput.ReadToEnd()); } catch { }
                });
                Thread errThread = new Thread(() =>
                {
                    try { stderrSb.Append(proc.StandardError.ReadToEnd()); } catch { }
                });
                outThread.IsBackground = true;
                errThread.IsBackground = true;
                outThread.Start();
                errThread.Start();

                bool exited = proc.WaitForExit(15000);
                if (!exited)
                {
                    SafeKill(proc);
                    snap.ErrorMessage = "查询 Antigravity 额度超时";
                    return snap;
                }

                outThread.Join(1000);
                errThread.Join(500);

                string rawOut = stdoutSb.ToString().Trim();
                int jsonStart = rawOut.IndexOf('{');
                int jsonEnd = rawOut.LastIndexOf('}');
                if (jsonStart < 0 || jsonEnd <= jsonStart)
                {
                    snap.ErrorMessage = "未获取到 Antigravity 额度（请确认已登录 agy）";
                    return snap;
                }

                string json = rawOut.Substring(jsonStart, jsonEnd - jsonStart + 1);
                ParseAntigravityResponse(json, snap);
            }
            catch (Exception ex)
            {
                snap.ErrorMessage = "Antigravity 读取异常: " + ex.Message;
            }
            finally
            {
                SafeKill(proc);
            }
            return snap;
        }

        private static void ParseAntigravityResponse(string json, QuotaSnapshot snap)
        {
            JavaScriptSerializer jss = new JavaScriptSerializer();
            Dictionary<string, object> root = jss.DeserializeObject(json) as Dictionary<string, object>;
            if (root == null)
            {
                snap.ErrorMessage = "Antigravity 返回格式异常";
                return;
            }

            Dictionary<string, object> command = GetDict(root, "command");
            Dictionary<string, object> data = GetDict(command, "data");
            object[] groups = GetArray(data, "groups");

            if (groups == null || groups.Length == 0)
            {
                string resp = GetString(root, "response");
                snap.ErrorMessage = string.IsNullOrEmpty(resp) ? "未返回额度分组信息" : resp.Split('\n')[0];
                return;
            }

            Dictionary<string, object> geminiGroup = null;
            Dictionary<string, object> thirdPartyGroup = null;

            foreach (object gObj in groups)
            {
                Dictionary<string, object> g = gObj as Dictionary<string, object>;
                if (g == null) continue;
                string gName = GetString(g, "name") ?? "";
                if (gName.IndexOf("Gemini", StringComparison.OrdinalIgnoreCase) >= 0 && geminiGroup == null)
                    geminiGroup = g;
                else if (thirdPartyGroup == null)
                    thirdPartyGroup = g;
            }

            if (geminiGroup == null)
                geminiGroup = groups[0] as Dictionary<string, object>;

            if (geminiGroup != null)
            {
                object[] buckets = GetArray(geminiGroup, "buckets");
                if (buckets != null)
                {
                    foreach (object bObj in buckets)
                    {
                        Dictionary<string, object> b = bObj as Dictionary<string, object>;
                        if (b == null) continue;
                        string window = (GetString(b, "window") ?? "").ToLowerInvariant();
                        string id = (GetString(b, "id") ?? "").ToLowerInvariant();
                        double frac = GetDouble(b, "remaining_fraction", -1);
                        DateTime? resetUtc = ParseIsoUtc(GetString(b, "reset_time"));

                        if (window == "weekly" || id.Contains("weekly"))
                        {
                            if (frac >= 0) snap.WeeklyRemainingPct = ClampPct(frac * 100.0);
                            snap.WeeklyResetUtc = resetUtc;
                        }
                        else if (window == "5h" || id.Contains("5h"))
                        {
                            if (frac >= 0) snap.FiveHourRemainingPct = ClampPct(frac * 100.0);
                            snap.FiveHourResetUtc = resetUtc;
                        }
                    }
                }
            }

            if (thirdPartyGroup != null)
            {
                snap.SecondaryGroupLabel = "Claude/GPT";
                object[] buckets = GetArray(thirdPartyGroup, "buckets");
                if (buckets != null)
                {
                    foreach (object bObj in buckets)
                    {
                        Dictionary<string, object> b = bObj as Dictionary<string, object>;
                        if (b == null) continue;
                        string window = (GetString(b, "window") ?? "").ToLowerInvariant();
                        string id = (GetString(b, "id") ?? "").ToLowerInvariant();
                        double frac = GetDouble(b, "remaining_fraction", -1);
                        if (window == "weekly" || id.Contains("weekly"))
                        {
                            if (frac >= 0) snap.SecondaryWeeklyRemainingPct = ClampPct(frac * 100.0);
                        }
                    }
                }
            }

            if (snap.WeeklyRemainingPct >= 0 || snap.FiveHourRemainingPct >= 0)
                snap.Success = true;
            else
                snap.ErrorMessage = "当前方案未返回周剩余额度";
        }

        // ---- Binary Discovery Helpers ----
        public static string FindAgyExecutable()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

            string[] directCandidates = new string[]
            {
                Path.Combine(localAppData, "agy", "bin", "agy.exe"),
                Path.Combine(appData, "Antigravity", "bin", "agy.exe"),
                Path.Combine(appData, "npm", "agy.cmd")
            };
            foreach (string c in directCandidates)
            {
                if (File.Exists(c)) return c;
            }

            return FindInPath(new string[] { "agy.exe", "agy.cmd" });
        }

        public static string FindCodexExecutable()
        {
            // 1. Direct PATH lookup (standalone CLI / npm / cargo)
            string fromPath = FindInPath(new string[] { "codex.exe", "codex.cmd" });
            if (!string.IsNullOrEmpty(fromPath)) return fromPath;

            // 2. Common CLI locations
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string[] commonCandidates = new string[]
            {
                Path.Combine(appData, "npm", "codex.cmd"),
                Path.Combine(userProfile, ".cargo", "bin", "codex.exe")
            };
            foreach (string c in commonCandidates)
            {
                if (File.Exists(c)) return c;
            }

            // 3. Microsoft Store OpenAI.Codex Desktop App bundled codex.exe (instant HKCU registry lookup)
            try
            {
                using (RegistryKey pkgsKey = Registry.CurrentUser.OpenSubKey(
                    @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"))
                {
                    if (pkgsKey != null)
                    {
                        string newestExe = null;
                        DateTime newestTime = DateTime.MinValue;
                        foreach (string subName in pkgsKey.GetSubKeyNames())
                        {
                            if (!subName.StartsWith("OpenAI.Codex", StringComparison.OrdinalIgnoreCase)) continue;
                            using (RegistryKey sub = pkgsKey.OpenSubKey(subName))
                            {
                                string rootFolder = sub != null ? sub.GetValue("PackageRootFolder") as string : null;
                                if (string.IsNullOrEmpty(rootFolder)) continue;
                                string candidate = Path.Combine(rootFolder, "app", "resources", "codex.exe");
                                if (File.Exists(candidate))
                                {
                                    DateTime wt = File.GetLastWriteTimeUtc(candidate);
                                    if (wt >= newestTime)
                                    {
                                        newestTime = wt;
                                        newestExe = candidate;
                                    }
                                }
                            }
                        }
                        if (!string.IsNullOrEmpty(newestExe)) return newestExe;
                    }
                }
            }
            catch { }

            // 4. VS Code OpenAI Codex extension bundled binary
            try
            {
                string extDir = Path.Combine(userProfile, ".vscode", "extensions");
                if (Directory.Exists(extDir))
                {
                    string[] dirs = Directory.GetDirectories(extDir, "openai.chatgpt-*");
                    Array.Sort(dirs);
                    for (int i = dirs.Length - 1; i >= 0; i--)
                    {
                        string c = Path.Combine(dirs[i], "bin", "windows-x86_64", "codex.exe");
                        if (File.Exists(c)) return c;
                    }
                }
            }
            catch { }

            return null;
        }

        private static string FindInPath(string[] names)
        {
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(';'))
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                try
                {
                    string cleanDir = dir.Trim().Trim('"');
                    foreach (string name in names)
                    {
                        string full = Path.Combine(cleanDir, name);
                        if (File.Exists(full)) return full;
                    }
                }
                catch { }
            }
            return null;
        }

        private static void SafeKill(Process proc)
        {
            if (proc == null) return;
            try
            {
                if (!proc.HasExited) proc.Kill();
            }
            catch { }
            try { proc.Dispose(); } catch { }
        }

        // ---- JSON & Formatting Helpers ----
        private static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key)) return null;
            return d[key] as Dictionary<string, object>;
        }

        private static object[] GetArray(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key)) return null;
            object val = d[key];
            if (val is object[]) return (object[])val;
            ArrayList list = val as ArrayList;
            return list != null ? list.ToArray() : null;
        }

        private static string GetString(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return null;
            return d[key].ToString();
        }

        private static int GetInt(Dictionary<string, object> d, string key, int fallback)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return fallback;
            try { return Convert.ToInt32(d[key], CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static long GetLong(Dictionary<string, object> d, string key, long fallback)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return fallback;
            try { return Convert.ToInt64(d[key], CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static double GetDouble(Dictionary<string, object> d, string key, double fallback)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return fallback;
            try { return Convert.ToDouble(d[key], CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static double ClampPct(double pct)
        {
            if (pct < 0) return 0;
            if (pct > 100) return 100;
            return pct;
        }

        private static DateTime? ParseIsoUtc(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            DateTime dt;
            if (DateTime.TryParse(s, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out dt))
            {
                if (dt.Year > 1971) return dt;
            }
            return null;
        }

        public static string FormatPct(double pct)
        {
            if (pct < 0) return "--";
            double rounded = Math.Round(pct, 1);
            if (Math.Abs(rounded - Math.Round(rounded)) < 0.05)
                return ((int)Math.Round(rounded)).ToString(CultureInfo.InvariantCulture) + "%";
            return rounded.ToString("0.0", CultureInfo.InvariantCulture) + "%";
        }

        public static string FormatResetCountdown(DateTime? resetUtc)
        {
            if (!resetUtc.HasValue) return "";
            TimeSpan span = resetUtc.Value - DateTime.UtcNow;
            if (span.TotalMinutes <= 1) return "即将重置";
            if (span.TotalDays >= 1)
                return string.Format("{0}天{1}小时后重置", (int)span.TotalDays, span.Hours);
            if (span.TotalHours >= 1)
                return string.Format("{0}小时{1}分后重置", (int)span.TotalHours, span.Minutes);
            return string.Format("{0}分钟后重置", Math.Max(1, (int)span.TotalMinutes));
        }
    }

    // Laptop internal panel brightness helper via WMI (gracefully no-ops on desktop monitors or if restricted)
    static class BrightnessHelper
    {
        public static int GetBrightness()
        {
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("root\\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        return Convert.ToInt32(obj["CurrentBrightness"]);
                    }
                }
            }
            catch { }
            return -1;
        }

        public static void SetBrightness(int level)
        {
            if (level < 0) level = 0;
            if (level > 100) level = 100;
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        obj.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)level });
                    }
                }
            }
            catch { }
        }
    }

    // Fullscreen Pure-Black Anti-Lock Curtain Window
    class BlackoutForm : Form
    {
        private Cursor _blankCursor;
        private IntPtr _blankCursorIconHandle = IntPtr.Zero;
        private Action _onRequestWake;

        public BlackoutForm(Rectangle bounds, Action onRequestWake)
        {
            _onRequestWake = onRequestWake;
            FormBorderStyle = FormBorderStyle.None;
            BackColor = Color.Black;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            TopMost = true;
            ShowInTaskbar = false;
            KeyPreview = true;

            try
            {
                using (Bitmap bmp = new Bitmap(1, 1))
                {
                    bmp.SetPixel(0, 0, Color.Transparent);
                    _blankCursorIconHandle = bmp.GetHicon();
                    _blankCursor = new Cursor(_blankCursorIconHandle);
                    this.Cursor = _blankCursor;
                }
            }
            catch { }

            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape && _onRequestWake != null)
                {
                    _onRequestWake();
                }
            };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW (hide from Alt+Tab)
                cp.ExStyle |= 0x00000008; // WS_EX_TOPMOST
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            NativeMethods.SetWindowPos(this.Handle, NativeMethods.HWND_TOPMOST, Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height, NativeMethods.SWP_SHOWWINDOW);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_blankCursor != null) { _blankCursor.Dispose(); _blankCursor = null; }
            }
            if (_blankCursorIconHandle != IntPtr.Zero)
            {
                NativeMethods.DestroyIcon(_blankCursorIconHandle);
                _blankCursorIconHandle = IntPtr.Zero;
            }
            base.Dispose(disposing);
        }
    }

    // Custom Rounded Card Panel
    class RoundedPanel : Panel
    {
        public int CornerRadius { get; set; }
        public Color FillColor { get; set; }
        public Color BorderColor { get; set; }

        public RoundedPanel()
        {
            CornerRadius = 12;
            FillColor = Color.FromArgb(30, 41, 59);
            BorderColor = Color.FromArgb(51, 65, 85);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = CreateRoundRect(rect, CornerRadius))
            using (SolidBrush brush = new SolidBrush(FillColor))
            using (Pen pen = new Pen(BorderColor, 1f))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(pen, path);
            }
        }

        public static GraphicsPath CreateRoundRect(Rectangle r, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    // Custom Rounded Flat Button
    class ModernButton : Control
    {
        public Color BaseColor { get; set; }
        public Color HoverColor { get; set; }
        public Color BorderColor { get; set; }
        public int CornerRadius { get; set; }
        private bool _hover;
        private bool _pressed;

        public ModernButton()
        {
            BaseColor = Color.FromArgb(245, 158, 11);
            HoverColor = Color.FromArgb(251, 191, 36);
            BorderColor = Color.Transparent;
            ForeColor = Color.White;
            CornerRadius = 8;
            Cursor = Cursors.Hand;
            Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color bg = !Enabled ? Color.FromArgb(71, 85, 105) : (_pressed ? BaseColor : (_hover ? HoverColor : BaseColor));
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = RoundedPanel.CreateRoundRect(rect, CornerRadius))
            using (SolidBrush brush = new SolidBrush(bg))
            {
                e.Graphics.FillPath(brush, path);
                if (BorderColor != Color.Transparent)
                {
                    using (Pen pen = new Pen(BorderColor, 1f))
                        e.Graphics.DrawPath(pen, path);
                }
            }

            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(0, 0, Width, Height),
                Enabled ? ForeColor : Color.FromArgb(148, 163, 184),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    // Custom Rounded Progress Bar (supports usage mode and remaining-quota mode)
    class ModernProgressBar : Control
    {
        private double _value;
        public bool RemainingMode { get; set; } // true = higher is healthier (green -> amber -> red)
        public Color CustomAccentColor { get; set; }

        public double Value
        {
            get { return _value; }
            set { _value = Math.Max(0, Math.Min(100, value)); Invalidate(); }
        }

        public ModernProgressBar()
        {
            CustomAccentColor = Color.Empty;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int radius = Math.Max(2, Height / 2 - 1);
            Rectangle bgRect = new Rectangle(0, 0, Width - 1, Height - 1);

            using (GraphicsPath bgPath = RoundedPanel.CreateRoundRect(bgRect, radius))
            using (SolidBrush bgBrush = new SolidBrush(Color.FromArgb(15, 23, 42)))
            {
                e.Graphics.FillPath(bgBrush, bgPath);
            }

            int fillW = (int)Math.Round(Width * (_value / 100.0));
            if (fillW > 0)
            {
                if (fillW < radius * 2 + 2) fillW = Math.Min(Width, radius * 2 + 2);
                Color barColor;
                if (RemainingMode)
                {
                    barColor = _value <= 15 ? Color.FromArgb(239, 68, 68)
                             : (_value <= 35 ? Color.FromArgb(245, 158, 11)
                             : (CustomAccentColor != Color.Empty ? CustomAccentColor : Color.FromArgb(16, 185, 129)));
                }
                else
                {
                    barColor = _value >= 85 ? Color.FromArgb(239, 68, 68)
                             : (_value >= 70 ? Color.FromArgb(245, 158, 11)
                             : Color.FromArgb(14, 165, 233));
                }

                Rectangle fillRect = new Rectangle(0, 0, fillW - 1, Height - 1);
                using (GraphicsPath fillPath = RoundedPanel.CreateRoundRect(fillRect, radius))
                using (SolidBrush fillBrush = new SolidBrush(barColor))
                {
                    e.Graphics.FillPath(fillBrush, fillPath);
                }
            }
        }
    }

    public class MainForm : Form
    {
        private const int HOTKEY_ID = 9001;
        public static uint WM_SHOWME;

        private bool _keepAwake = true;
        private bool _isBlackoutActive = false;
        private bool _isHardwareScreenOff = false;
        private bool _isExiting = false;
        private bool _shownTrayTip = false;
        private bool _boosting = false;
        private bool _refreshingQuotas = false;
        private DateTime _awakeStart = DateTime.Now;
        private DateTime _lastHotkeyTime = DateTime.MinValue;
        private DateTime _lastDisplayWakeTime = DateTime.MinValue;
        private DateTime _lastAutoBoostTime = DateTime.MinValue;
        private IntPtr _powerNotifyHandle = IntPtr.Zero;

        // Blackout state
        private List<BlackoutForm> _blackoutForms = new List<BlackoutForm>();
        private int _savedBrightness = -1;

        // Latest Quota Snapshots
        private QuotaSnapshot _codexSnap;
        private QuotaSnapshot _agySnap;

        // User Config
        private bool _hkCtrl = true;
        private bool _hkAlt = false;
        private bool _hkShift = false;
        private Keys _hkKey = Keys.I;
        private bool _useHardwarePowerOff = false;
        private bool _autoBoost = false;
        private bool _suppressConfigEvents = false;

        private string _configPath;

        // UI Controls
        private NotifyIcon _trayIcon;
        private ToolStripMenuItem _trayAwakeItem;
        private ToolStripMenuItem _trayScreenOffItem;
        private ToolStripMenuItem _trayQuotaStatusItem;

        private Panel _statusDot;
        private Label _lblAwakeStatus;
        private Label _lblUptime;
        private ModernButton _btnToggleAwake;

        private CheckBox _chkCtrl;
        private CheckBox _chkAlt;
        private CheckBox _chkShift;
        private ComboBox _cmbKey;
        private RadioButton _radBlackout;
        private RadioButton _radHardwareOff;
        private Label _lblHotkeyStatus;
        private ModernButton _btnScreenOffNow;

        // AI Quota UI Controls
        private Label _lblQuotaUpdated;
        private ModernButton _btnRefreshQuota;
        private Label _lblCodexTitle;
        private Label _lblCodexPct;
        private ModernProgressBar _barCodex;
        private Label _lblCodexDetail;
        private Label _lblAgyTitle;
        private Label _lblAgyPct;
        private ModernProgressBar _barAgy;
        private Label _lblAgyDetail;

        // Memory UI Controls
        private Label _lblMemStats;
        private ModernProgressBar _memBar;
        private ModernButton _btnBoostMem;
        private Label _lblBoostResult;
        private CheckBox _chkAutoBoost;

        private System.Windows.Forms.Timer _uiTimer;
        private System.Windows.Forms.Timer _keepAwakeTimer;
        private System.Windows.Forms.Timer _quotaTimer;

        public MainForm()
        {
            string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Illuminate");
            Directory.CreateDirectory(appData);
            _configPath = Path.Combine(appData, "settings.ini");
            LoadSettings();

            InitializeWindow();
            InitializeTray();
            BuildUI();

            Guid guid = NativeMethods.GUID_CONSOLE_DISPLAY_STATE;
            _powerNotifyHandle = NativeMethods.RegisterPowerSettingNotification(this.Handle, ref guid, NativeMethods.DEVICE_NOTIFY_WINDOW_HANDLE);

            SystemEvents.SessionEnding += (s, e) => RestoreBrightnessIfNeeded();

            ApplyKeepAwakeState();
            ApplyHotkey();
            UpdateMemoryUI();
            TriggerQuotaRefresh();

            _uiTimer = new System.Windows.Forms.Timer();
            _uiTimer.Interval = 1500;
            _uiTimer.Tick += (s, e) =>
            {
                UpdateUptimeUI();
                UpdateMemoryUI();
            };
            _uiTimer.Start();

            _keepAwakeTimer = new System.Windows.Forms.Timer();
            _keepAwakeTimer.Interval = 30000;
            _keepAwakeTimer.Tick += (s, e) =>
            {
                if (_keepAwake && !_isHardwareScreenOff) ApplyKeepAwakeState();
            };
            _keepAwakeTimer.Start();

            // Refresh Codex & Antigravity quotas automatically every 5 minutes
            _quotaTimer = new System.Windows.Forms.Timer();
            _quotaTimer.Interval = 300000;
            _quotaTimer.Tick += (s, e) => TriggerQuotaRefresh();
            _quotaTimer.Start();
        }

        private void InitializeWindow()
        {
            Text = "Illuminate";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(420, 682);
            BackColor = Color.FromArgb(15, 23, 42);
            ForeColor = Color.FromArgb(248, 250, 252);
            Font = new Font("Microsoft YaHei UI", 9f);
            DoubleBuffered = true;

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch { }

            Paint += (s, e) =>
            {
                using (Pen p = new Pen(Color.FromArgb(51, 65, 85), 1))
                {
                    e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
                }
            };
        }

        private void InitializeTray()
        {
            ContextMenuStrip menu = new ContextMenuStrip();

            ToolStripMenuItem openItem = new ToolStripMenuItem("打开主界面");
            openItem.Font = new Font(menu.Font, FontStyle.Bold);
            openItem.Click += (s, e) => RestoreFromTray();

            _trayQuotaStatusItem = new ToolStripMenuItem("AI 额度：读取中...");
            _trayQuotaStatusItem.Enabled = false;

            ToolStripMenuItem refreshQuotaItem = new ToolStripMenuItem("刷新 AI 周额度");
            refreshQuotaItem.Click += (s, e) => TriggerQuotaRefresh();

            _trayScreenOffItem = new ToolStripMenuItem("立即息屏");
            _trayScreenOffItem.Click += (s, e) => TurnScreenOffFromButton();

            ToolStripMenuItem boostItem = new ToolStripMenuItem("一键内存优化");
            boostItem.Click += (s, e) => TriggerMemoryBoost(true);

            _trayAwakeItem = new ToolStripMenuItem("防休眠：已开启");
            _trayAwakeItem.Checked = true;
            _trayAwakeItem.Click += (s, e) => ToggleKeepAwake();

            ToolStripMenuItem exitItem = new ToolStripMenuItem("彻底退出 (恢复自动休眠)");
            exitItem.Click += (s, e) => ExitApplication();

            menu.Items.Add(openItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_trayQuotaStatusItem);
            menu.Items.Add(refreshQuotaItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_trayScreenOffItem);
            menu.Items.Add(boostItem);
            menu.Items.Add(_trayAwakeItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = this.Icon ?? SystemIcons.Application;
            _trayIcon.Text = "Illuminate - 防休眠运行中";
            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += (s, e) => RestoreFromTray();
        }

        private void BuildUI()
        {
            int cardW = Width - 32;

            // Top draggable header bar
            Panel header = new Panel();
            header.Bounds = new Rectangle(1, 1, Width - 2, 52);
            header.BackColor = Color.FromArgb(15, 23, 42);
            header.MouseDown += DragWindow_MouseDown;
            Controls.Add(header);

            PictureBox logoBox = new PictureBox();
            logoBox.Bounds = new Rectangle(16, 10, 32, 32);
            logoBox.SizeMode = PictureBoxSizeMode.StretchImage;
            if (this.Icon != null) logoBox.Image = this.Icon.ToBitmap();
            logoBox.MouseDown += DragWindow_MouseDown;
            header.Controls.Add(logoBox);

            Label lblTitle = new Label();
            lblTitle.Text = "Illuminate";
            lblTitle.Font = new Font("Segoe UI", 13f, FontStyle.Bold);
            lblTitle.ForeColor = Color.FromArgb(254, 240, 138);
            lblTitle.Bounds = new Rectangle(56, 6, 180, 24);
            lblTitle.MouseDown += DragWindow_MouseDown;
            header.Controls.Add(lblTitle);

            Label lblSub = new Label();
            lblSub.Text = "防休眠 · 快捷键息屏 · AI 周额度 · 内存优化";
            lblSub.Font = new Font("Microsoft YaHei UI", 7.8f);
            lblSub.ForeColor = Color.FromArgb(148, 163, 184);
            lblSub.Bounds = new Rectangle(57, 30, 260, 16);
            lblSub.MouseDown += DragWindow_MouseDown;
            header.Controls.Add(lblSub);

            ModernButton btnMin = new ModernButton();
            btnMin.Text = "—";
            btnMin.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnMin.Bounds = new Rectangle(Width - 78, 12, 30, 28);
            btnMin.BaseColor = Color.FromArgb(30, 41, 59);
            btnMin.HoverColor = Color.FromArgb(51, 65, 85);
            btnMin.ForeColor = Color.FromArgb(203, 213, 225);
            btnMin.CornerRadius = 6;
            btnMin.Click += (s, e) => MinimizeToTray();
            header.Controls.Add(btnMin);

            ModernButton btnClose = new ModernButton();
            btnClose.Text = "×";
            btnClose.Font = new Font("Segoe UI", 12f, FontStyle.Regular);
            btnClose.Bounds = new Rectangle(Width - 42, 12, 30, 28);
            btnClose.BaseColor = Color.FromArgb(30, 41, 59);
            btnClose.HoverColor = Color.FromArgb(220, 38, 38);
            btnClose.ForeColor = Color.FromArgb(203, 213, 225);
            btnClose.CornerRadius = 6;
            btnClose.Click += (s, e) => MinimizeToTray();
            header.Controls.Add(btnClose);

            // ================= CARD 1: KEEP AWAKE =================
            RoundedPanel cardAwake = new RoundedPanel();
            cardAwake.Bounds = new Rectangle(16, 58, cardW, 88);
            Controls.Add(cardAwake);

            _statusDot = new Panel();
            _statusDot.Bounds = new Rectangle(16, 18, 12, 12);
            _statusDot.BackColor = Color.Transparent;
            _statusDot.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Color c = _keepAwake ? Color.FromArgb(16, 185, 129) : Color.FromArgb(100, 116, 139);
                using (SolidBrush b = new SolidBrush(c))
                    e.Graphics.FillEllipse(b, 0, 0, 11, 11);
            };
            cardAwake.Controls.Add(_statusDot);

            _lblAwakeStatus = new Label();
            _lblAwakeStatus.Text = "电脑防休眠：已开启";
            _lblAwakeStatus.Font = new Font("Microsoft YaHei UI", 10.2f, FontStyle.Bold);
            _lblAwakeStatus.ForeColor = Color.FromArgb(248, 250, 252);
            _lblAwakeStatus.Bounds = new Rectangle(36, 13, 210, 22);
            cardAwake.Controls.Add(_lblAwakeStatus);

            _lblUptime = new Label();
            _lblUptime.Text = "已保持常亮：00:00:00";
            _lblUptime.Font = new Font("Microsoft YaHei UI", 8.3f);
            _lblUptime.ForeColor = Color.FromArgb(148, 163, 184);
            _lblUptime.Bounds = new Rectangle(16, 41, 230, 18);
            cardAwake.Controls.Add(_lblUptime);

            Label lblAwakeHint = new Label();
            lblAwakeHint.Text = "兼容 S0 现代待机防休眠锁屏，彻底退出后自动恢复";
            lblAwakeHint.Font = new Font("Microsoft YaHei UI", 7.6f);
            lblAwakeHint.ForeColor = Color.FromArgb(100, 116, 139);
            lblAwakeHint.Bounds = new Rectangle(16, 62, 275, 16);
            cardAwake.Controls.Add(lblAwakeHint);

            _btnToggleAwake = new ModernButton();
            _btnToggleAwake.Text = "暂停防休眠";
            _btnToggleAwake.Bounds = new Rectangle(cardAwake.Width - 110, 20, 94, 34);
            _btnToggleAwake.BaseColor = Color.FromArgb(16, 185, 129);
            _btnToggleAwake.HoverColor = Color.FromArgb(5, 150, 105);
            _btnToggleAwake.Click += (s, e) => ToggleKeepAwake();
            cardAwake.Controls.Add(_btnToggleAwake);

            // ================= CARD 2: AI WEEKLY QUOTAS =================
            RoundedPanel cardQuota = new RoundedPanel();
            cardQuota.Bounds = new Rectangle(16, 156, cardW, 174);
            Controls.Add(cardQuota);

            Label lblQuotaTitle = new Label();
            lblQuotaTitle.Text = "AI 订阅周剩余额度";
            lblQuotaTitle.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            lblQuotaTitle.ForeColor = Color.FromArgb(167, 139, 250);
            lblQuotaTitle.Bounds = new Rectangle(16, 12, 160, 22);
            cardQuota.Controls.Add(lblQuotaTitle);

            _lblQuotaUpdated = new Label();
            _lblQuotaUpdated.Text = "正在查询...";
            _lblQuotaUpdated.Font = new Font("Microsoft YaHei UI", 7.8f);
            _lblQuotaUpdated.ForeColor = Color.FromArgb(148, 163, 184);
            _lblQuotaUpdated.TextAlign = ContentAlignment.MiddleRight;
            _lblQuotaUpdated.Bounds = new Rectangle(cardQuota.Width - 180, 13, 98, 20);
            cardQuota.Controls.Add(_lblQuotaUpdated);

            _btnRefreshQuota = new ModernButton();
            _btnRefreshQuota.Text = "刷新";
            _btnRefreshQuota.Font = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Bold);
            _btnRefreshQuota.Bounds = new Rectangle(cardQuota.Width - 74, 10, 58, 25);
            _btnRefreshQuota.BaseColor = Color.FromArgb(76, 29, 149);
            _btnRefreshQuota.HoverColor = Color.FromArgb(109, 40, 217);
            _btnRefreshQuota.ForeColor = Color.FromArgb(237, 233, 254);
            _btnRefreshQuota.CornerRadius = 6;
            _btnRefreshQuota.Click += (s, e) => TriggerQuotaRefresh();
            cardQuota.Controls.Add(_btnRefreshQuota);

            // -- Codex Row --
            _lblCodexTitle = new Label();
            _lblCodexTitle.Text = "Codex · 周剩余";
            _lblCodexTitle.Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold);
            _lblCodexTitle.ForeColor = Color.FromArgb(226, 232, 240);
            _lblCodexTitle.Bounds = new Rectangle(16, 44, 240, 18);
            cardQuota.Controls.Add(_lblCodexTitle);

            _lblCodexPct = new Label();
            _lblCodexPct.Text = "--";
            _lblCodexPct.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _lblCodexPct.ForeColor = Color.FromArgb(52, 211, 153);
            _lblCodexPct.TextAlign = ContentAlignment.MiddleRight;
            _lblCodexPct.Bounds = new Rectangle(cardQuota.Width - 110, 42, 94, 20);
            cardQuota.Controls.Add(_lblCodexPct);

            _barCodex = new ModernProgressBar();
            _barCodex.RemainingMode = true;
            _barCodex.CustomAccentColor = Color.FromArgb(16, 185, 129);
            _barCodex.Bounds = new Rectangle(16, 66, cardQuota.Width - 32, 8);
            cardQuota.Controls.Add(_barCodex);

            _lblCodexDetail = new Label();
            _lblCodexDetail.Text = "正在读取官方 Codex CLI 实时额度...";
            _lblCodexDetail.Font = new Font("Microsoft YaHei UI", 7.8f);
            _lblCodexDetail.ForeColor = Color.FromArgb(148, 163, 184);
            _lblCodexDetail.Bounds = new Rectangle(16, 78, cardQuota.Width - 32, 18);
            cardQuota.Controls.Add(_lblCodexDetail);

            // Subtle divider line
            Panel quotaDivider = new Panel();
            quotaDivider.Bounds = new Rectangle(16, 102, cardQuota.Width - 32, 1);
            quotaDivider.BackColor = Color.FromArgb(51, 65, 85);
            cardQuota.Controls.Add(quotaDivider);

            // -- Antigravity Row --
            _lblAgyTitle = new Label();
            _lblAgyTitle.Text = "Antigravity · Gemini 周剩余";
            _lblAgyTitle.Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold);
            _lblAgyTitle.ForeColor = Color.FromArgb(226, 232, 240);
            _lblAgyTitle.Bounds = new Rectangle(16, 110, 245, 18);
            cardQuota.Controls.Add(_lblAgyTitle);

            _lblAgyPct = new Label();
            _lblAgyPct.Text = "--";
            _lblAgyPct.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _lblAgyPct.ForeColor = Color.FromArgb(167, 139, 250);
            _lblAgyPct.TextAlign = ContentAlignment.MiddleRight;
            _lblAgyPct.Bounds = new Rectangle(cardQuota.Width - 110, 108, 94, 20);
            cardQuota.Controls.Add(_lblAgyPct);

            _barAgy = new ModernProgressBar();
            _barAgy.RemainingMode = true;
            _barAgy.CustomAccentColor = Color.FromArgb(139, 92, 246);
            _barAgy.Bounds = new Rectangle(16, 132, cardQuota.Width - 32, 8);
            cardQuota.Controls.Add(_barAgy);

            _lblAgyDetail = new Label();
            _lblAgyDetail.Text = "正在读取官方 Antigravity CLI 实时额度...";
            _lblAgyDetail.Font = new Font("Microsoft YaHei UI", 7.8f);
            _lblAgyDetail.ForeColor = Color.FromArgb(148, 163, 184);
            _lblAgyDetail.Bounds = new Rectangle(16, 144, cardQuota.Width - 32, 18);
            cardQuota.Controls.Add(_lblAgyDetail);

            // ================= CARD 3: SCREEN HOTKEY =================
            RoundedPanel cardHotkey = new RoundedPanel();
            cardHotkey.Bounds = new Rectangle(16, 340, cardW, 158);
            Controls.Add(cardHotkey);

            Label lblHkTitle = new Label();
            lblHkTitle.Text = "快捷键息屏 / 亮屏 (Illuminate)";
            lblHkTitle.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            lblHkTitle.ForeColor = Color.FromArgb(253, 224, 71);
            lblHkTitle.Bounds = new Rectangle(16, 12, 250, 22);
            cardHotkey.Controls.Add(lblHkTitle);

            _btnScreenOffNow = new ModernButton();
            _btnScreenOffNow.Text = "立即息屏";
            _btnScreenOffNow.Font = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Bold);
            _btnScreenOffNow.Bounds = new Rectangle(cardHotkey.Width - 94, 10, 78, 26);
            _btnScreenOffNow.BaseColor = Color.FromArgb(245, 158, 11);
            _btnScreenOffNow.HoverColor = Color.FromArgb(217, 119, 6);
            _btnScreenOffNow.ForeColor = Color.FromArgb(15, 23, 42);
            _btnScreenOffNow.Click += (s, e) => TurnScreenOffFromButton();
            cardHotkey.Controls.Add(_btnScreenOffNow);

            _suppressConfigEvents = true;

            _chkCtrl = CreateDarkCheckBox("Ctrl", 16, 44, 56, _hkCtrl);
            _chkAlt = CreateDarkCheckBox("Alt", 76, 44, 52, _hkAlt);
            _chkShift = CreateDarkCheckBox("Shift", 132, 44, 60, _hkShift);
            cardHotkey.Controls.Add(_chkCtrl);
            cardHotkey.Controls.Add(_chkAlt);
            cardHotkey.Controls.Add(_chkShift);

            Label lblPlus = new Label();
            lblPlus.Text = "+";
            lblPlus.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            lblPlus.ForeColor = Color.FromArgb(148, 163, 184);
            lblPlus.Bounds = new Rectangle(196, 44, 18, 22);
            cardHotkey.Controls.Add(lblPlus);

            _cmbKey = new ComboBox();
            _cmbKey.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbKey.BackColor = Color.FromArgb(15, 23, 42);
            _cmbKey.ForeColor = Color.FromArgb(248, 250, 252);
            _cmbKey.FlatStyle = FlatStyle.Flat;
            _cmbKey.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _cmbKey.Bounds = new Rectangle(218, 41, 152, 26);

            List<Keys> availableKeys = new List<Keys>();
            for (Keys k = Keys.A; k <= Keys.Z; k++) availableKeys.Add(k);
            for (Keys k = Keys.F1; k <= Keys.F12; k++) availableKeys.Add(k);
            for (Keys k = Keys.D0; k <= Keys.D9; k++) availableKeys.Add(k);
            foreach (Keys k in availableKeys) _cmbKey.Items.Add(k);
            if (_cmbKey.Items.Contains(_hkKey)) _cmbKey.SelectedItem = _hkKey;
            else _cmbKey.SelectedItem = Keys.I;
            cardHotkey.Controls.Add(_cmbKey);

            _radBlackout = new RadioButton();
            _radBlackout.Text = "黑屏熄灯 (推荐·防锁屏秒亮)";
            _radBlackout.Checked = !_useHardwarePowerOff;
            _radBlackout.ForeColor = Color.FromArgb(226, 232, 240);
            _radBlackout.BackColor = Color.Transparent;
            _radBlackout.Font = new Font("Microsoft YaHei UI", 8.2f);
            _radBlackout.Bounds = new Rectangle(16, 76, 195, 22);
            _radBlackout.Cursor = Cursors.Hand;
            cardHotkey.Controls.Add(_radBlackout);

            _radHardwareOff = new RadioButton();
            _radHardwareOff.Text = "硬件断电 (可能锁屏)";
            _radHardwareOff.Checked = _useHardwarePowerOff;
            _radHardwareOff.ForeColor = Color.FromArgb(148, 163, 184);
            _radHardwareOff.BackColor = Color.Transparent;
            _radHardwareOff.Font = new Font("Microsoft YaHei UI", 8.2f);
            _radHardwareOff.Bounds = new Rectangle(216, 76, 155, 22);
            _radHardwareOff.Cursor = Cursors.Hand;
            cardHotkey.Controls.Add(_radHardwareOff);

            _suppressConfigEvents = false;

            EventHandler onHkChanged = (s, e) =>
            {
                if (_suppressConfigEvents) return;
                if (!_chkCtrl.Checked && !_chkAlt.Checked && !_chkShift.Checked)
                {
                    _suppressConfigEvents = true;
                    _chkCtrl.Checked = true;
                    _suppressConfigEvents = false;
                }
                _hkCtrl = _chkCtrl.Checked;
                _hkAlt = _chkAlt.Checked;
                _hkShift = _chkShift.Checked;
                if (_cmbKey.SelectedItem is Keys) _hkKey = (Keys)_cmbKey.SelectedItem;
                SaveSettings();
                ApplyHotkey();
            };
            _chkCtrl.CheckedChanged += onHkChanged;
            _chkAlt.CheckedChanged += onHkChanged;
            _chkShift.CheckedChanged += onHkChanged;
            _cmbKey.SelectedIndexChanged += onHkChanged;

            EventHandler onModeChanged = (s, e) =>
            {
                if (_suppressConfigEvents) return;
                _useHardwarePowerOff = _radHardwareOff.Checked;
                SaveSettings();
            };
            _radBlackout.CheckedChanged += onModeChanged;
            _radHardwareOff.CheckedChanged += onModeChanged;

            _lblHotkeyStatus = new Label();
            _lblHotkeyStatus.Text = "已生效：按 Ctrl + I 息屏，再按亮屏";
            _lblHotkeyStatus.Font = new Font("Microsoft YaHei UI", 8.3f);
            _lblHotkeyStatus.ForeColor = Color.FromArgb(52, 211, 153);
            _lblHotkeyStatus.Bounds = new Rectangle(16, 105, cardHotkey.Width - 32, 18);
            cardHotkey.Controls.Add(_lblHotkeyStatus);

            Label lblHkTip = new Label();
            lblHkTip.Text = "黑屏熄灯模式会自动压低背光并全黑遮罩，不触发S0休眠锁屏";
            lblHkTip.Font = new Font("Microsoft YaHei UI", 7.5f);
            lblHkTip.ForeColor = Color.FromArgb(100, 116, 139);
            lblHkTip.Bounds = new Rectangle(16, 128, cardHotkey.Width - 32, 18);
            cardHotkey.Controls.Add(lblHkTip);

            // ================= CARD 4: MEMORY BOOST =================
            RoundedPanel cardMem = new RoundedPanel();
            cardMem.Bounds = new Rectangle(16, 508, cardW, 118);
            Controls.Add(cardMem);

            Label lblMemTitle = new Label();
            lblMemTitle.Text = "内存温和优化 (Memory Boost)";
            lblMemTitle.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            lblMemTitle.ForeColor = Color.FromArgb(56, 189, 248);
            lblMemTitle.Bounds = new Rectangle(16, 12, 215, 22);
            cardMem.Controls.Add(lblMemTitle);

            _lblMemStats = new Label();
            _lblMemStats.Text = "读取中...";
            _lblMemStats.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            _lblMemStats.ForeColor = Color.FromArgb(203, 213, 225);
            _lblMemStats.TextAlign = ContentAlignment.MiddleRight;
            _lblMemStats.Bounds = new Rectangle(cardMem.Width - 175, 12, 159, 22);
            cardMem.Controls.Add(_lblMemStats);

            _memBar = new ModernProgressBar();
            _memBar.Bounds = new Rectangle(16, 40, cardMem.Width - 32, 8);
            cardMem.Controls.Add(_memBar);

            _btnBoostMem = new ModernButton();
            _btnBoostMem.Text = "一键清理内存";
            _btnBoostMem.Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Bold);
            _btnBoostMem.Bounds = new Rectangle(16, 57, 116, 30);
            _btnBoostMem.BaseColor = Color.FromArgb(14, 165, 233);
            _btnBoostMem.HoverColor = Color.FromArgb(2, 132, 199);
            _btnBoostMem.Click += (s, e) => TriggerMemoryBoost(false);
            cardMem.Controls.Add(_btnBoostMem);

            _lblBoostResult = new Label();
            _lblBoostResult.Text = "适合长时间开机后释放闲置内存";
            _lblBoostResult.Font = new Font("Microsoft YaHei UI", 8.1f);
            _lblBoostResult.ForeColor = Color.FromArgb(148, 163, 184);
            _lblBoostResult.TextAlign = ContentAlignment.MiddleLeft;
            _lblBoostResult.Bounds = new Rectangle(142, 57, cardMem.Width - 156, 30);
            cardMem.Controls.Add(_lblBoostResult);

            _chkAutoBoost = CreateDarkCheckBox("内存超过 85% 时自动温和优化 (每10分钟最多一次)", 16, 93, cardMem.Width - 32, _autoBoost);
            _chkAutoBoost.Font = new Font("Microsoft YaHei UI", 7.8f);
            _chkAutoBoost.ForeColor = Color.FromArgb(148, 163, 184);
            _chkAutoBoost.CheckedChanged += (s, e) =>
            {
                _autoBoost = _chkAutoBoost.Checked;
                SaveSettings();
            };
            cardMem.Controls.Add(_chkAutoBoost);

            // ================= FOOTER BUTTONS =================
            int footerBtnW = (cardW - 12) / 2;
            ModernButton btnHideTray = new ModernButton();
            btnHideTray.Text = "挂入后台托盘";
            btnHideTray.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            btnHideTray.Bounds = new Rectangle(16, 636, footerBtnW, 34);
            btnHideTray.BaseColor = Color.FromArgb(30, 41, 59);
            btnHideTray.HoverColor = Color.FromArgb(51, 65, 85);
            btnHideTray.BorderColor = Color.FromArgb(71, 85, 105);
            btnHideTray.ForeColor = Color.FromArgb(226, 232, 240);
            btnHideTray.Click += (s, e) => MinimizeToTray();
            Controls.Add(btnHideTray);

            ModernButton btnExit = new ModernButton();
            btnExit.Text = "彻底退出 (恢复休眠)";
            btnExit.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            btnExit.Bounds = new Rectangle(16 + footerBtnW + 12, 636, footerBtnW, 34);
            btnExit.BaseColor = Color.FromArgb(69, 26, 36);
            btnExit.HoverColor = Color.FromArgb(153, 27, 27);
            btnExit.BorderColor = Color.FromArgb(185, 28, 28);
            btnExit.ForeColor = Color.FromArgb(254, 202, 202);
            btnExit.Click += (s, e) => ExitApplication();
            Controls.Add(btnExit);
        }

        private CheckBox CreateDarkCheckBox(string text, int x, int y, int width, bool isChecked)
        {
            CheckBox chk = new CheckBox();
            chk.Text = text;
            chk.Checked = isChecked;
            chk.ForeColor = Color.FromArgb(226, 232, 240);
            chk.BackColor = Color.Transparent;
            chk.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            chk.Bounds = new Rectangle(x, y, width, 22);
            chk.Cursor = Cursors.Hand;
            return chk;
        }

        private void DragWindow_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                NativeMethods.ReleaseCapture();
                NativeMethods.SendMessage(this.Handle, NativeMethods.WM_NCLBUTTONDOWN, NativeMethods.HT_CAPTION, 0);
            }
        }

        // ================= AI QUOTA REFRESH LOGIC =================
        private void TriggerQuotaRefresh()
        {
            if (_refreshingQuotas) return;
            _refreshingQuotas = true;

            if (_btnRefreshQuota != null)
            {
                _btnRefreshQuota.Enabled = false;
                _btnRefreshQuota.Text = "查询中";
            }
            if (_lblQuotaUpdated != null)
            {
                _lblQuotaUpdated.Text = "正在同步...";
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                QuotaSnapshot codexRes = null;
                QuotaSnapshot agyRes = null;

                using (ManualResetEvent doneCodex = new ManualResetEvent(false))
                using (ManualResetEvent doneAgy = new ManualResetEvent(false))
                {
                    ThreadPool.QueueUserWorkItem(__ =>
                    {
                        try { codexRes = QuotaService.FetchCodexQuota(); }
                        catch (Exception ex) { codexRes = new QuotaSnapshot { ProviderTitle = "Codex", ErrorMessage = ex.Message }; }
                        finally { try { doneCodex.Set(); } catch { } }
                    });

                    ThreadPool.QueueUserWorkItem(__ =>
                    {
                        try { agyRes = QuotaService.FetchAntigravityQuota(); }
                        catch (Exception ex) { agyRes = new QuotaSnapshot { ProviderTitle = "Antigravity", ErrorMessage = ex.Message }; }
                        finally { try { doneAgy.Set(); } catch { } }
                    });

                    doneCodex.WaitOne(16000);
                    doneAgy.WaitOne(16000);
                }

                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        _refreshingQuotas = false;
                        _codexSnap = codexRes;
                        _agySnap = agyRes;

                        if (_btnRefreshQuota != null)
                        {
                            _btnRefreshQuota.Enabled = true;
                            _btnRefreshQuota.Text = "刷新";
                        }
                        if (_lblQuotaUpdated != null)
                        {
                            _lblQuotaUpdated.Text = "更新于 " + DateTime.Now.ToString("HH:mm");
                        }

                        RenderQuotaUI();
                    }));
                }
                catch { _refreshingQuotas = false; }
            });
        }

        private Color GetRemainingColor(double pct, Color normalColor)
        {
            if (pct <= 15) return Color.FromArgb(248, 113, 113);
            if (pct <= 35) return Color.FromArgb(251, 191, 36);
            return normalColor;
        }

        private void RenderQuotaUI()
        {
            // Render Codex
            if (_codexSnap != null && _codexSnap.Success)
            {
                double displayPct = _codexSnap.WeeklyRemainingPct >= 0 ? _codexSnap.WeeklyRemainingPct : _codexSnap.FiveHourRemainingPct;
                string suffix = _codexSnap.WeeklyRemainingPct >= 0 ? " · 周剩余" : " · 5h 剩余";
                _lblCodexTitle.Text = _codexSnap.ProviderTitle + suffix;
                _lblCodexPct.Text = QuotaService.FormatPct(displayPct);
                _lblCodexPct.ForeColor = GetRemainingColor(displayPct, Color.FromArgb(52, 211, 153));
                _barCodex.Value = Math.Max(0, displayPct);

                List<string> parts = new List<string>();
                if (_codexSnap.WeeklyRemainingPct >= 0 && _codexSnap.FiveHourRemainingPct >= 0)
                    parts.Add("5h 剩余 " + QuotaService.FormatPct(_codexSnap.FiveHourRemainingPct));
                string resetTxt = QuotaService.FormatResetCountdown(_codexSnap.WeeklyResetUtc ?? _codexSnap.FiveHourResetUtc);
                if (!string.IsNullOrEmpty(resetTxt))
                    parts.Add("周额度 " + resetTxt);
                _lblCodexDetail.Text = parts.Count > 0 ? string.Join(" · ", parts.ToArray()) : "数据来源：Codex 官方接口";
                _lblCodexDetail.ForeColor = Color.FromArgb(148, 163, 184);
            }
            else
            {
                _lblCodexTitle.Text = "Codex · 周剩余";
                _lblCodexPct.Text = "--";
                _lblCodexPct.ForeColor = Color.FromArgb(100, 116, 139);
                _barCodex.Value = 0;
                _lblCodexDetail.Text = (_codexSnap != null && !string.IsNullOrEmpty(_codexSnap.ErrorMessage))
                    ? _codexSnap.ErrorMessage : "未读取到 Codex 额度";
                _lblCodexDetail.ForeColor = Color.FromArgb(248, 113, 113);
            }

            // Render Antigravity
            if (_agySnap != null && _agySnap.Success)
            {
                double displayPct = _agySnap.WeeklyRemainingPct >= 0 ? _agySnap.WeeklyRemainingPct : _agySnap.FiveHourRemainingPct;
                string suffix = _agySnap.WeeklyRemainingPct >= 0 ? " · Gemini 周剩余" : " · Gemini 5h 剩余";
                _lblAgyTitle.Text = "Antigravity" + suffix;
                _lblAgyPct.Text = QuotaService.FormatPct(displayPct);
                _lblAgyPct.ForeColor = GetRemainingColor(displayPct, Color.FromArgb(167, 139, 250));
                _barAgy.Value = Math.Max(0, displayPct);

                List<string> parts = new List<string>();
                if (_agySnap.WeeklyRemainingPct >= 0 && _agySnap.FiveHourRemainingPct >= 0)
                    parts.Add("5h " + QuotaService.FormatPct(_agySnap.FiveHourRemainingPct));
                if (_agySnap.SecondaryWeeklyRemainingPct >= 0)
                    parts.Add((_agySnap.SecondaryGroupLabel ?? "3P") + " 周 " + QuotaService.FormatPct(_agySnap.SecondaryWeeklyRemainingPct));
                string resetTxt = QuotaService.FormatResetCountdown(_agySnap.WeeklyResetUtc ?? _agySnap.FiveHourResetUtc);
                if (!string.IsNullOrEmpty(resetTxt))
                    parts.Add(resetTxt);
                _lblAgyDetail.Text = parts.Count > 0 ? string.Join(" · ", parts.ToArray()) : "数据来源：Antigravity 官方 CLI";
                _lblAgyDetail.ForeColor = Color.FromArgb(148, 163, 184);
            }
            else
            {
                _lblAgyTitle.Text = "Antigravity · Gemini 周剩余";
                _lblAgyPct.Text = "--";
                _lblAgyPct.ForeColor = Color.FromArgb(100, 116, 139);
                _barAgy.Value = 0;
                _lblAgyDetail.Text = (_agySnap != null && !string.IsNullOrEmpty(_agySnap.ErrorMessage))
                    ? _agySnap.ErrorMessage : "未读取到 Antigravity 额度";
                _lblAgyDetail.ForeColor = Color.FromArgb(248, 113, 113);
            }

            UpdateTrayQuotaSummary();
        }

        private void UpdateTrayQuotaSummary()
        {
            string cPct = (_codexSnap != null && _codexSnap.Success && _codexSnap.WeeklyRemainingPct >= 0)
                ? QuotaService.FormatPct(_codexSnap.WeeklyRemainingPct) : "--";
            string aPct = (_agySnap != null && _agySnap.Success && _agySnap.WeeklyRemainingPct >= 0)
                ? QuotaService.FormatPct(_agySnap.WeeklyRemainingPct) : "--";

            if (_trayQuotaStatusItem != null)
            {
                _trayQuotaStatusItem.Text = string.Format("周剩余：Codex {0} | AGY {1}", cPct, aPct);
            }

            if (_trayIcon != null)
            {
                string awakeTag = _keepAwake ? "防休眠" : "已暂停";
                string tip = string.Format("Illuminate ({0}) | Codex {1} · AGY {2}", awakeTag, cPct, aPct);
                if (tip.Length > 63) tip = tip.Substring(0, 63);
                _trayIcon.Text = tip;
            }
        }

        // ================= KEEP AWAKE LOGIC =================
        private void ToggleKeepAwake()
        {
            _keepAwake = !_keepAwake;
            if (_keepAwake) _awakeStart = DateTime.Now;
            ApplyKeepAwakeState();
        }

        private void ApplyKeepAwakeState()
        {
            if (_keepAwake)
            {
                NativeMethods.SetThreadExecutionState(
                    NativeMethods.ES_CONTINUOUS | NativeMethods.ES_SYSTEM_REQUIRED | NativeMethods.ES_DISPLAY_REQUIRED);
            }
            else
            {
                NativeMethods.SetThreadExecutionState(NativeMethods.ES_CONTINUOUS);
            }

            if (_lblAwakeStatus != null)
            {
                _lblAwakeStatus.Text = _keepAwake ? "电脑防休眠：已开启" : "电脑防休眠：已暂停";
                _btnToggleAwake.Text = _keepAwake ? "暂停防休眠" : "开启防休眠";
                _btnToggleAwake.BaseColor = _keepAwake ? Color.FromArgb(16, 185, 129) : Color.FromArgb(71, 85, 105);
                _btnToggleAwake.HoverColor = _keepAwake ? Color.FromArgb(5, 150, 105) : Color.FromArgb(100, 116, 139);
                _statusDot.Invalidate();
            }

            if (_trayAwakeItem != null)
            {
                _trayAwakeItem.Checked = _keepAwake;
                _trayAwakeItem.Text = _keepAwake ? "防休眠：已开启" : "防休眠：已暂停";
            }

            UpdateTrayQuotaSummary();
            UpdateUptimeUI();
        }

        private void UpdateUptimeUI()
        {
            if (_lblUptime == null) return;
            if (_keepAwake)
            {
                TimeSpan ts = DateTime.Now - _awakeStart;
                _lblUptime.Text = string.Format("已保持常亮：{0:D2}:{1:D2}:{2:D2}", (int)ts.TotalHours, ts.Minutes, ts.Seconds);
            }
            else
            {
                _lblUptime.Text = "已暂停，电脑将按系统设置休眠";
            }
        }

        // ================= HOTKEY & SCREEN TOGGLE LOGIC =================
        private string GetHotkeyDisplayName()
        {
            List<string> parts = new List<string>();
            if (_hkCtrl) parts.Add("Ctrl");
            if (_hkAlt) parts.Add("Alt");
            if (_hkShift) parts.Add("Shift");
            string keyName = _hkKey.ToString();
            if (keyName.Length == 2 && keyName[0] == 'D' && char.IsDigit(keyName[1]))
                keyName = keyName.Substring(1);
            parts.Add(keyName);
            return string.Join(" + ", parts.ToArray());
        }

        private void ApplyHotkey()
        {
            NativeMethods.UnregisterHotKey(this.Handle, HOTKEY_ID);

            uint mods = NativeMethods.MOD_NOREPEAT;
            if (_hkCtrl) mods |= NativeMethods.MOD_CONTROL;
            if (_hkAlt) mods |= NativeMethods.MOD_ALT;
            if (_hkShift) mods |= NativeMethods.MOD_SHIFT;

            bool ok = NativeMethods.RegisterHotKey(this.Handle, HOTKEY_ID, mods, (uint)_hkKey);
            string hkText = GetHotkeyDisplayName();

            if (_trayScreenOffItem != null)
                _trayScreenOffItem.Text = "立即息屏 (" + hkText + ")";

            if (_lblHotkeyStatus != null)
            {
                if (ok)
                {
                    _lblHotkeyStatus.Text = "已生效：按 " + hkText + " 息屏，再按亮屏";
                    _lblHotkeyStatus.ForeColor = Color.FromArgb(52, 211, 153);
                }
                else
                {
                    _lblHotkeyStatus.Text = "快捷键 " + hkText + " 已被其他程序占用，请换一个组合";
                    _lblHotkeyStatus.ForeColor = Color.FromArgb(248, 113, 113);
                }
            }
        }

        private void HandleHotkeyPressed()
        {
            if ((DateTime.Now - _lastHotkeyTime).TotalMilliseconds < 350)
                return;
            _lastHotkeyTime = DateTime.Now;

            if (_isBlackoutActive)
            {
                ExitBlackoutMode();
                return;
            }

            if (!_useHardwarePowerOff)
            {
                EnterBlackoutMode();
            }
            else
            {
                if (_isHardwareScreenOff || (DateTime.Now - _lastDisplayWakeTime).TotalMilliseconds < 1500)
                {
                    TurnHardwareScreenOn();
                }
                else
                {
                    TurnHardwareScreenOffAfterKeyRelease();
                }
            }
        }

        private void TurnScreenOffFromButton()
        {
            if (!_useHardwarePowerOff)
            {
                EnterBlackoutMode();
            }
            else
            {
                TriggerHardwareScreenOffDelayed(400);
            }
        }

        private void EnterBlackoutMode()
        {
            if (_isBlackoutActive) return;
            _isBlackoutActive = true;

            foreach (Screen scr in Screen.AllScreens)
            {
                BlackoutForm bf = new BlackoutForm(scr.Bounds, () =>
                {
                    try { BeginInvoke((Action)ExitBlackoutMode); } catch { }
                });
                _blackoutForms.Add(bf);
                bf.Show();
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                int current = BrightnessHelper.GetBrightness();
                if (current >= 0)
                {
                    _savedBrightness = current;
                    BrightnessHelper.SetBrightness(0);
                }
            });
        }

        private void ExitBlackoutMode()
        {
            if (!_isBlackoutActive) return;
            _isBlackoutActive = false;

            foreach (BlackoutForm bf in _blackoutForms)
            {
                try { bf.Close(); bf.Dispose(); } catch { }
            }
            _blackoutForms.Clear();

            RestoreBrightnessIfNeeded();
        }

        private void RestoreBrightnessIfNeeded()
        {
            int target = _savedBrightness;
            _savedBrightness = -1;
            if (target >= 0)
            {
                ThreadPool.QueueUserWorkItem(_ => BrightnessHelper.SetBrightness(target));
            }
        }

        private void TurnHardwareScreenOffAfterKeyRelease()
        {
            Keys triggerKey = _hkKey;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                int waited = 0;
                while (waited < 900)
                {
                    bool ctrlDown = (NativeMethods.GetAsyncKeyState((int)Keys.ControlKey) & 0x8000) != 0;
                    bool altDown = (NativeMethods.GetAsyncKeyState((int)Keys.Menu) & 0x8000) != 0;
                    bool shiftDown = (NativeMethods.GetAsyncKeyState((int)Keys.ShiftKey) & 0x8000) != 0;
                    bool keyDown = (NativeMethods.GetAsyncKeyState((int)triggerKey) & 0x8000) != 0;
                    if (!ctrlDown && !altDown && !shiftDown && !keyDown)
                        break;
                    Thread.Sleep(35);
                    waited += 35;
                }
                Thread.Sleep(150);
                _isHardwareScreenOff = true;
                if (_keepAwake)
                    NativeMethods.SetThreadExecutionState(NativeMethods.ES_CONTINUOUS | NativeMethods.ES_SYSTEM_REQUIRED);
                NativeMethods.PostMessage(NativeMethods.HWND_BROADCAST, NativeMethods.WM_SYSCOMMAND, (IntPtr)NativeMethods.SC_MONITORPOWER, (IntPtr)2);
            });
        }

        private void TriggerHardwareScreenOffDelayed(int delayMs)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Thread.Sleep(delayMs);
                _isHardwareScreenOff = true;
                if (_keepAwake)
                    NativeMethods.SetThreadExecutionState(NativeMethods.ES_CONTINUOUS | NativeMethods.ES_SYSTEM_REQUIRED);
                NativeMethods.PostMessage(NativeMethods.HWND_BROADCAST, NativeMethods.WM_SYSCOMMAND, (IntPtr)NativeMethods.SC_MONITORPOWER, (IntPtr)2);
            });
        }

        private void TurnHardwareScreenOn()
        {
            _isHardwareScreenOff = false;
            NativeMethods.PostMessage(NativeMethods.HWND_BROADCAST, NativeMethods.WM_SYSCOMMAND, (IntPtr)NativeMethods.SC_MONITORPOWER, (IntPtr)(-1));
            NativeMethods.mouse_event(NativeMethods.MOUSEEVENTF_MOVE, 0, 1, 0, UIntPtr.Zero);
            NativeMethods.mouse_event(NativeMethods.MOUSEEVENTF_MOVE, 0, -1, 0, UIntPtr.Zero);
            if (_keepAwake) ApplyKeepAwakeState();
        }

        // ================= MEMORY BOOST LOGIC =================
        private void UpdateMemoryUI()
        {
            NativeMethods.MEMORYSTATUSEX mem = new NativeMethods.MEMORYSTATUSEX();
            mem.dwLength = (uint)Marshal.SizeOf(typeof(NativeMethods.MEMORYSTATUSEX));
            if (NativeMethods.GlobalMemoryStatusEx(ref mem))
            {
                double totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                double usedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / (1024.0 * 1024.0 * 1024.0);
                int pct = (int)mem.dwMemoryLoad;

                if (_lblMemStats != null)
                    _lblMemStats.Text = string.Format("{0:F1} / {1:F1} GB ({2}%)", usedGb, totalGb, pct);
                if (_memBar != null)
                    _memBar.Value = pct;

                if (_autoBoost && pct >= 85 && !_boosting && (DateTime.Now - _lastAutoBoostTime).TotalMinutes >= 10)
                {
                    _lastAutoBoostTime = DateTime.Now;
                    TriggerMemoryBoost(false);
                }
            }
        }

        private void TriggerMemoryBoost(bool showTrayBalloon)
        {
            if (_boosting) return;
            _boosting = true;

            if (_btnBoostMem != null)
            {
                _btnBoostMem.Enabled = false;
                _btnBoostMem.Text = "正在优化...";
            }
            if (_lblBoostResult != null)
            {
                _lblBoostResult.Text = "正在温和整理闲置内存...";
                _lblBoostResult.ForeColor = Color.FromArgb(56, 189, 248);
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                ulong availBefore = GetAvailableMemoryBytes();

                try
                {
                    Process[] procs = Process.GetProcesses();
                    foreach (Process p in procs)
                    {
                        try
                        {
                            if (p.Id <= 4) continue;
                            IntPtr hProc = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_INFORMATION | NativeMethods.PROCESS_SET_QUOTA, false, p.Id);
                            if (hProc != IntPtr.Zero)
                            {
                                try { NativeMethods.EmptyWorkingSet(hProc); }
                                finally { NativeMethods.CloseHandle(hProc); }
                            }
                        }
                        catch { }
                        finally { p.Dispose(); }
                    }
                }
                catch { }

                try
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    NativeMethods.EmptyWorkingSet(NativeMethods.GetCurrentProcess());
                }
                catch { }

                Thread.Sleep(250);
                ulong availAfter = GetAvailableMemoryBytes();
                long freedBytes = (long)availAfter - (long)availBefore;
                double freedMb = freedBytes > 0 ? freedBytes / (1024.0 * 1024.0) : 0;

                string msg;
                if (freedMb >= 1024)
                    msg = string.Format("优化完成！已释放 {0:F2} GB 内存", freedMb / 1024.0);
                else if (freedMb >= 5)
                    msg = string.Format("优化完成！已释放 {0:F0} MB 内存", freedMb);
                else
                    msg = "优化完成！当前内存已非常充裕";

                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        _boosting = false;
                        _btnBoostMem.Enabled = true;
                        _btnBoostMem.Text = "一键清理内存";
                        _lblBoostResult.Text = msg;
                        _lblBoostResult.ForeColor = Color.FromArgb(52, 211, 153);
                        UpdateMemoryUI();

                        if (showTrayBalloon && _trayIcon != null)
                        {
                            _trayIcon.ShowBalloonTip(2000, "Illuminate 内存优化", msg, ToolTipIcon.Info);
                        }
                    }));
                }
                catch { _boosting = false; }
            });
        }

        private ulong GetAvailableMemoryBytes()
        {
            NativeMethods.MEMORYSTATUSEX mem = new NativeMethods.MEMORYSTATUSEX();
            mem.dwLength = (uint)Marshal.SizeOf(typeof(NativeMethods.MEMORYSTATUSEX));
            return NativeMethods.GlobalMemoryStatusEx(ref mem) ? mem.ullAvailPhys : 0;
        }

        // ================= TRAY & LIFECYCLE =================
        private void MinimizeToTray()
        {
            Hide();
            if (!_shownTrayTip && _trayIcon != null)
            {
                _shownTrayTip = true;
                string tip = _keepAwake
                    ? "已挂入后台托盘，电脑将保持不休眠。按 " + GetHotkeyDisplayName() + " 可随时息屏/亮屏。"
                    : "已挂入后台托盘（当前防休眠已暂停）。";
                _trayIcon.ShowBalloonTip(2500, "Illuminate 后台运行中", tip, ToolTipIcon.Info);
            }
        }

        private void RestoreFromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        private void ExitApplication()
        {
            _isExiting = true;
            ExitBlackoutMode();
            NativeMethods.SetThreadExecutionState(NativeMethods.ES_CONTINUOUS);
            NativeMethods.UnregisterHotKey(this.Handle, HOTKEY_ID);
            if (_powerNotifyHandle != IntPtr.Zero)
            {
                NativeMethods.UnregisterPowerSettingNotification(_powerNotifyHandle);
                _powerNotifyHandle = IntPtr.Zero;
            }
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            Application.Exit();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_isExiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                MinimizeToTray();
                return;
            }
            ExitBlackoutMode();
            NativeMethods.SetThreadExecutionState(NativeMethods.ES_CONTINUOUS);
            NativeMethods.UnregisterHotKey(this.Handle, HOTKEY_ID);
            base.OnFormClosing(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID)
            {
                HandleHotkeyPressed();
                return;
            }

            if (m.Msg == NativeMethods.WM_POWERBROADCAST && m.WParam.ToInt32() == NativeMethods.PBT_POWERSETTINGCHANGE)
            {
                try
                {
                    NativeMethods.POWERBROADCAST_SETTING ps = (NativeMethods.POWERBROADCAST_SETTING)Marshal.PtrToStructure(m.LParam, typeof(NativeMethods.POWERBROADCAST_SETTING));
                    if (ps.PowerSetting == NativeMethods.GUID_CONSOLE_DISPLAY_STATE)
                    {
                        bool nowOff = (ps.Data == 0);
                        if (_isHardwareScreenOff && !nowOff)
                        {
                            _lastDisplayWakeTime = DateTime.Now;
                            if (_keepAwake) ApplyKeepAwakeState();
                        }
                        _isHardwareScreenOff = nowOff;
                    }
                }
                catch { }
            }

            if (WM_SHOWME != 0 && m.Msg == (int)WM_SHOWME)
            {
                RestoreFromTray();
                return;
            }

            base.WndProc(ref m);
        }

        // ================= SETTINGS PERSISTENCE =================
        private void LoadSettings()
        {
            try
            {
                if (!File.Exists(_configPath)) return;
                foreach (string line in File.ReadAllLines(_configPath, Encoding.UTF8))
                {
                    int idx = line.IndexOf('=');
                    if (idx <= 0) continue;
                    string k = line.Substring(0, idx).Trim();
                    string v = line.Substring(idx + 1).Trim();
                    if (k == "Ctrl") _hkCtrl = (v == "1");
                    else if (k == "Alt") _hkAlt = (v == "1");
                    else if (k == "Shift") _hkShift = (v == "1");
                    else if (k == "AutoBoost") _autoBoost = (v == "1");
                    else if (k == "HardwareOff") _useHardwarePowerOff = (v == "1");
                    else if (k == "Key")
                    {
                        Keys parsed;
                        if (Enum.TryParse(v, out parsed)) _hkKey = parsed;
                    }
                }
                if (!_hkCtrl && !_hkAlt && !_hkShift) _hkCtrl = true;
            }
            catch { }
        }

        private void SaveSettings()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("Ctrl=" + (_hkCtrl ? "1" : "0"));
                sb.AppendLine("Alt=" + (_hkAlt ? "1" : "0"));
                sb.AppendLine("Shift=" + (_hkShift ? "1" : "0"));
                sb.AppendLine("Key=" + _hkKey.ToString());
                sb.AppendLine("HardwareOff=" + (_useHardwarePowerOff ? "1" : "0"));
                sb.AppendLine("AutoBoost=" + (_autoBoost ? "1" : "0"));
                File.WriteAllText(_configPath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        [STAThread]
        static void Main(string[] args)
        {
            // Optional diagnostic CLI switch: Illuminate.exe --check-quotas
            if (args != null && args.Length > 0 && args[0] == "--check-quotas")
            {
                QuotaSnapshot c = QuotaService.FetchCodexQuota();
                QuotaSnapshot a = QuotaService.FetchAntigravityQuota();
                string report =
                    "Codex: Success=" + c.Success + " Title=" + c.ProviderTitle +
                    " Weekly=" + QuotaService.FormatPct(c.WeeklyRemainingPct) +
                    " 5h=" + QuotaService.FormatPct(c.FiveHourRemainingPct) +
                    " Reset=" + QuotaService.FormatResetCountdown(c.WeeklyResetUtc) +
                    " Err=" + (c.ErrorMessage ?? "") + Environment.NewLine +
                    "Antigravity: Success=" + a.Success + " Title=" + a.ProviderTitle +
                    " Weekly=" + QuotaService.FormatPct(a.WeeklyRemainingPct) +
                    " 5h=" + QuotaService.FormatPct(a.FiveHourRemainingPct) +
                    " 3PWeekly=" + QuotaService.FormatPct(a.SecondaryWeeklyRemainingPct) +
                    " Reset=" + QuotaService.FormatResetCountdown(a.WeeklyResetUtc) +
                    " Err=" + (a.ErrorMessage ?? "");
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "illuminate_quota_check.txt"), report, Encoding.UTF8);
                return;
            }

            try { NativeMethods.SetProcessDPIAware(); } catch { }

            WM_SHOWME = NativeMethods.RegisterWindowMessage("WM_ILLUMINATE_APP_SHOWME");

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\Illuminate_Awake_App_SingleInstance_v1", out createdNew))
            {
                if (!createdNew)
                {
                    NativeMethods.PostMessage(NativeMethods.HWND_BROADCAST, (int)WM_SHOWME, IntPtr.Zero, IntPtr.Zero);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
        }
    }
}
