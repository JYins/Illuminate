<p align="center">
  <img src="assets/logo.png" alt="Illuminate Logo" width="120" height="120" />
</p>

<h1 align="center">💡 Illuminate</h1>

<p align="center">
  <strong>Keep your PC wide awake, put your screen to sleep, track your Codex & Antigravity weekly quotas, and clear RAM — all in ~105 KB.</strong><br />
  <strong>让电脑熬夜干活，让屏幕先睡一步，盯紧 Codex & Antigravity 周剩余额度，顺手给内存清个脑子——全塞进一个 105 KB 的小灯泡里。</strong>
</p>

<p align="center">
  <a href="https://github.com/JYins/Illuminate/releases/latest/download/Illuminate.exe">
    <img src="https://img.shields.io/badge/Download-Illuminate.exe-F59E0B?style=for-the-badge&logo=windows&logoColor=white" alt="Download Illuminate.exe" />
  </a>
  <a href="https://github.com/JYins/Illuminate/releases/latest">
    <img src="https://img.shields.io/github/v/release/JYins/Illuminate?style=for-the-badge&color=10B981" alt="Latest Release" />
  </a>
  <img src="https://img.shields.io/badge/Windows%2010%20%2F%2011-Zero%20Install-0EA5E9?style=for-the-badge" alt="Windows 10/11 Zero Install" />
</p>

<p align="center">
  <a href="#english">English</a> • <a href="#简体中文">简体中文</a>
</p>

---

## English

Tired of typing terminal commands just to stop Windows from falling asleep mid-download, mid-training, or mid-agent run? Drop **Illuminate** on your desktop and call it a day.

👉 **[Download Illuminate.exe](https://github.com/JYins/Illuminate/releases/latest/download/Illuminate.exe)** — single file, ~105 KB, zero install, double-click and go.

### What it does
- ☕ **Keep Awake (S0 Modern Standby Friendly)** — Open it and your PC stays awake. Exit completely and Windows goes back to napping normally.
- 📊 **Live AI Weekly Quota Monitor (Codex & Antigravity)** — Displays exact remaining **Weekly** & **5-hour** quotas plus reset countdowns directly via official local CLIs (zero password storage, auto-refreshes every 5 minutes + tray summary):
  - **OpenAI Codex**: Queries `account/rateLimits/read` via official `codex app-server` (auto-detects Codex CLI, npm/cargo installs, VS Code extension, and the Microsoft Store Codex Desktop App).
  - **Google Antigravity**: Queries official `agy usage --json` for Gemini and Claude/GPT model groups.
- 🌙 **One-Key Blackout (`Ctrl + I` for *Illuminate*)** — Tap once to turn all screens pitch-black and drop laptop brightness to 0%; tap again (or `Esc`) to light it right back up. No flicker, no accidental lock-screen password prompt. Hotkey is fully customizable!
- 👻 **Lives in Your Tray** — Hit `×` to tuck it neatly into the system tray; hover or right-click to check remaining quotas, turn off the screen, boost RAM, or exit.
- 🧹 **Gentle Memory Boost** — Live RAM bar + one-click cleanup (`EmptyWorkingSet`) for PCs that stay on for days, plus an optional auto-clean if RAM ever crosses 85%.

### Build it yourself (no SDK needed)
Windows already has `csc.exe` built in, so building takes ~1 second:
```bat
git clone https://github.com/JYins/Illuminate.git
cd Illuminate
build.bat
```

---

## 简体中文

不想再为了挂下载、跑模型、挂 AI Agent 去敲命令防休眠，还想随时看一眼自己 **Codex** 和 **Antigravity** 这周还剩多少额度？把这个 **105 KB 的小灯泡** 往桌面一放，双击搞定。

👉 **[直接下载 Illuminate.exe](https://github.com/JYins/Illuminate/releases/latest/download/Illuminate.exe)** — 绿色单文件，免安装，双击即用。

### 它能干嘛
- ☕ **打开就防休眠，退出就恢复** — 开着它电脑就不睡（完美兼容 Win11 S0 现代待机，不自动锁屏）；彻底退出后，电脑立刻恢复正常自动休眠。
- 📊 **Codex & Antigravity 实时周剩余额度** — 直接调用官方本地 CLI 获取精准数据（无需额外输入密码，每 5 分钟自动刷新，托盘悬停/右键也能看）：
  - **OpenAI Codex**：通过官方 `codex app-server` 的 `account/rateLimits/read` 协议实时获取周剩余额度、5 小时额度与精确重置倒计时（自动识别 Codex CLI、Microsoft Store 桌面版 Codex App 与 VS Code 插件）。
  - **Google Antigravity**：通过官方 `agy usage --json` 实时获取 Gemini 与 Claude/GPT 模型组的周剩余额度、5 小时额度与重置倒计时。
- 🌙 **一键息屏 / 亮屏（默认 `Ctrl + I`，取自 *Illuminate*）** — 按一下全屏纯黑 + 背光压到最低，电脑继续在后台默默干活；再按一下（或 `Esc`）瞬间点亮，**不闪烁、不弹锁屏输密码**。快捷键可随心改！
- 👻 **乖乖挂在后台托盘** — 点关闭 `×` 自动缩到右下角托盘继续生效，悬停就能看到额度摘要，右键随时刷新额度、息屏、清内存或彻底退出。
- 🧹 **给长期开机的电脑温和清内存** — 实时看内存占用，一键释放长期挂机残留的闲置内存（也可开启超过 85% 自动温和整理），不杀进程、不伤系统。

### 自己动手编译（不用装任何开发环境）
直接调用 Windows 自带的 C# 编译器，1 秒出包：
```bat
git clone https://github.com/JYins/Illuminate.git
cd Illuminate
build.bat
```

---

<p align="center">MIT License © 2026 <a href="https://github.com/JYins">JYins</a></p>
