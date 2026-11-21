<p align="center">
  <img src="assets/logo.png" alt="Illuminate Logo" width="120" height="120" />
</p>

<h1 align="center">💡 Illuminate</h1>

<p align="center">
  <strong>Keep your PC wide awake, put your screen to sleep, and clear its mind — all in 85 KB.</strong><br />
  <strong>让电脑熬夜干活，让屏幕先睡一步，顺手给内存清个脑子——全塞进一个 85 KB 的小灯泡里。</strong>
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

Tired of typing terminal commands just to stop Windows from falling asleep mid-download, mid-training, or mid-vibe? Drop **Illuminate** on your desktop and call it a day.

👉 **[Download Illuminate.exe](https://github.com/JYins/Illuminate/releases/latest/download/Illuminate.exe)** — single file, ~85 KB, zero install, double-click and go.

### What it does
- ☕ **Keep Awake (S0 Modern Standby Friendly)** — Open it and your PC stays awake. Close it completely and Windows goes back to napping normally.
- 🌙 **One-Key Blackout (`Ctrl + I` for *Illuminate*)** — Tap once to turn the screen pitch-black and drop laptop brightness to 0%; tap again (or `Esc`) to light it right back up. No flicker, no accidental lock-screen password prompt. Hotkey is fully customizable!
- 👻 **Lives in Your Tray** — Hit `×` to tuck it neatly into the system tray while it keeps guarding your PC in the background.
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

不想再为了挂下载、跑模型、挂脚本去敲命令防休眠了？把这个 **85 KB 的小灯泡** 往桌面一放，双击搞定。

👉 **[直接下载 Illuminate.exe](https://github.com/JYins/Illuminate/releases/latest/download/Illuminate.exe)** — 绿色单文件，免安装，双击即用。

### 它能干嘛
- ☕ **打开就防休眠，退出就恢复** — 开着它电脑就不睡（完美兼容 Win11 S0 现代待机，不自动锁屏）；彻底退出后，电脑立刻恢复正常自动休眠。
- 🌙 **一键息屏 / 亮屏（默认 `Ctrl + I`，取自 *Illuminate*）** — 按一下全屏纯黑 + 背光压到最低，电脑继续在后台默默干活；再按一下（或 `Esc`）瞬间点亮，**不闪烁、不弹锁屏输密码**。快捷键可随心改！
- 👻 **乖乖挂在后台托盘** — 点关闭 `×` 自动缩到右下角托盘继续生效，右键随时息屏、清内存或彻底退出。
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
