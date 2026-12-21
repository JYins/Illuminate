<p align="center">
  <img src="assets/logo.png" alt="Illuminate Logo" width="120" height="120" />
</p>

<h1 align="center">💡 Illuminate</h1>

<p align="center">
  <strong>Keep your PC / Mac wide awake, put your screen to sleep, track your Codex & Antigravity weekly quotas, and manage RAM — native on Windows (~105 KB) & macOS (Menu Bar Hover Preview).</strong><br />
  <strong>让电脑熬夜干活，让屏幕先睡一步，盯紧 Codex & Antigravity 剩余额度，顺手管理内存——现已原生支持 Windows 与 macOS（顶栏鼠标悬停直接预览与开关）。</strong>
</p>

<p align="center">
  <a href="https://github.com/JYins/Illuminate/releases/latest/download/Illuminate.exe">
    <img src="https://img.shields.io/badge/Download-Illuminate.exe-F59E0B?style=for-the-badge&logo=windows&logoColor=white" alt="Download Illuminate.exe" />
  </a>
  <a href="https://github.com/JYins/Illuminate/releases/latest">
    <img src="https://img.shields.io/github/v/release/JYins/Illuminate?style=for-the-badge&color=10B981" alt="Latest Release" />
  </a>
  <img src="https://img.shields.io/badge/Windows%2010%20%2F%2011-Zero%20Install-0EA5E9?style=for-the-badge" alt="Windows 10/11 Zero Install" />
  <img src="https://img.shields.io/badge/macOS%2013%2B-Native%20Swift-8B5CF6?style=for-the-badge&logo=apple&logoColor=white" alt="macOS 13+ Native Swift" />
</p>

<p align="center">
  <a href="#english">English</a> • <a href="#简体中文">简体中文</a>
</p>

---

## English

Tired of typing terminal commands just to stop your computer from falling asleep mid-download, mid-training, or mid-agent run? Run **Illuminate** on Windows or macOS and call it a day.

### What it does
- ☕ **Keep Awake** — Open it and your machine stays awake (Win11 S0 Modern Standby friendly on Windows; native IOKit `PreventUserIdleSystemSleep` + `PreventUserIdleDisplaySleep` assertions on macOS). Exit completely and normal sleep resumes immediately.
- 🖱️ **macOS Menu Bar Hover Preview & Instant Switches** — Hover your cursor over the menu bar lightbulb icon to smoothly reveal remaining **Codex & Antigravity** quotas, live RAM/Swap/pressure & top consumers, and direct one-click switches (Keep Awake toggle, Blackout screen, Boost RAM, Refresh quotas) without stealing focus from your IDE. Click to pin, right-click for quick menu.
- 📊 **Live AI Weekly Quota Monitor (Codex & Antigravity)** — Displays exact remaining **Weekly** & **5-hour** quotas plus reset countdowns directly via official local CLIs (zero password storage, auto-refreshes every 5 minutes):
  - **OpenAI Codex**: Queries `account/rateLimits/read` via official `codex app-server` (auto-detects Codex CLI, ChatGPT/Codex Desktop Apps, VS Code/Cursor extensions, and Microsoft Store app on Windows, with automatic fallback).
  - **Google Antigravity**: Queries official `agy usage --json` for Gemini and Claude/GPT model groups.
- 🌙 **One-Key Blackout (`Ctrl + I` for *Illuminate*)** — Tap once to turn all screens pitch-black and drop laptop brightness to 0%; tap again (or `Esc`) to light it right back up. No flicker, no accidental lock-screen password prompt. Hotkey is fully customizable!
- 🧹 **Live Memory Telemetry & Gentle Boost** — Live RAM bar + one-click gentle cleanup (`EmptyWorkingSet` on Windows; Activity Monitor-accurate Mach VM / Swap / Pressure / Top processes + gentle reclaim & optional `purge` on macOS), plus optional auto-clean above 85%.

### Build & Run on macOS (Zero Third-Party Dependencies)
macOS already includes `swiftc`, `sips`, and `iconutil` (via Xcode Command Line Tools):
```bash
git clone https://github.com/JYins/Illuminate.git
cd Illuminate
./build_macos.sh --install --run
```
- Produces native `dist/Illuminate.app` (~1.1 MB), optionally installs to `/Applications/Illuminate.app` (`--install`), and launches straight into your menu bar (`--run`).
- Run `./dist/Illuminate.app/Contents/MacOS/Illuminate --check-quotas` for quick CLI quota & memory diagnostics.

### Build & Run on Windows (No SDK Needed)
👉 **[Download Illuminate.exe](https://github.com/JYins/Illuminate/releases/latest/download/Illuminate.exe)** — single file, ~105 KB, zero install, double-click and go.

Or build from source with built-in `csc.exe` (~1 second):
```bat
git clone https://github.com/JYins/Illuminate.git
cd Illuminate
build.bat
```

---

## 简体中文

不想再为了挂下载、跑模型、Vibecoding 挂 AI Agent 去敲命令防休眠，还想随时看一眼自己 **Codex** 和 **Antigravity** 还剩多少额度、实时盯着内存占用？用这个原生轻量小灯泡 **Illuminate** 一步搞定（支持 Windows 与 macOS）。

### 它能干嘛
- ☕ **打开就防休眠，退出就恢复** — 开着它电脑就不睡（Windows 兼容 Win11 S0 现代待机；macOS 基于原生 IOKit 电源断言防系统与屏幕休眠锁屏）；彻底退出后立刻恢复系统自动休眠。
- 🖱️ **macOS 顶栏鼠标悬停直接预览与开关** — 鼠标移到顶部菜单栏小灯泡上方，自动弹出悬浮预览面板（不抢占当前 IDE 焦点）：直接看 **Codex & Antigravity** 剩余额度条、实时内存 / Swap / 内存压力 / 高占用进程，还能直接点**防休眠开关、一键息屏、一键清内存、刷新额度**；单击可固定面板，右键打开快捷菜单。
- 📊 **Codex & Antigravity 实时剩余额度** — 直接调用官方本地 CLI 获取精准数据（无需额外输入密码，每 5 分钟自动刷新）：
  - **OpenAI Codex**：通过官方 `codex app-server` 的 `account/rateLimits/read` 协议实时获取周剩余额度、5 小时额度与精确重置倒计时（macOS 自动识别并容错回退 ChatGPT / Codex 桌面端内置二进制、Homebrew / 本地 CLI、VS Code / Cursor 插件；Windows 自动识别 CLI、Microsoft Store 桌面版与 VS Code 插件）。
  - **Google Antigravity**：通过官方 `agy usage --json` 实时获取 Gemini 与 Claude/GPT 模型组的周剩余额度、5 小时额度与重置倒计时。
- 🌙 **一键息屏 / 亮屏（默认 `Ctrl + I`，取自 *Illuminate*）** — 按一下全屏纯黑 + 压低内屏背光，电脑继续在后台默默干活；再按一下（或 `Esc`）瞬间点亮，**不闪烁、不弹锁屏输密码**。快捷键可随心改！
- 🧹 **实时内存监控与温和清理** — macOS 精准显示与活动监视器一致的内存占用、压缩内存、Swap、内存压力与 Top 占用进程，支持免密温和优化、超过 85% 自动优化，以及可选的深度 `purge` 磁盘缓存释放。

### macOS 一键编译并安装（零第三方依赖）
直接调用 macOS 自带 `swiftc` 原生编译为 `.app`：
```bash
git clone https://github.com/JYins/Illuminate.git
cd Illuminate
./build_macos.sh --install --run
```
- 自动生成 `dist/Illuminate.app`（约 1.1 MB 原生二进制），加 `--install` 安装到 `/Applications/Illuminate.app`，加 `--run` 立即启动至顶栏。
- 也可在终端运行 `./dist/Illuminate.app/Contents/MacOS/Illuminate --check-quotas` 查看实时额度与内存诊断。

### Windows 下载或编译（不用装任何开发环境）
👉 **[直接下载 Illuminate.exe](https://github.com/JYins/Illuminate/releases/latest/download/Illuminate.exe)** — 绿色单文件，~105 KB，免安装，双击即用。

或直接调用 Windows 自带 C# 编译器，1 秒出包：
```bat
git clone https://github.com/JYins/Illuminate.git
cd Illuminate
build.bat
```

---

<p align="center">MIT License © 2026 <a href="https://github.com/JYins">JYins</a></p>
