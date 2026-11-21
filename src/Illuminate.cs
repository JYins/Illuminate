using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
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

            // Create a 1x1 transparent cursor so cursor disappears cleanly over blackout without global Cursor.Hide bugs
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

    // Custom Rounded Progress Bar for Memory
    class ModernProgressBar : Control
    {
        private int _value;
        public int Value
        {
            get { return _value; }
            set { _value = Math.Max(0, Math.Min(100, value)); Invalidate(); }
        }

        public ModernProgressBar()
        {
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

            int fillW = (int)(Width * (_value / 100.0));
            if (fillW > radius * 2)
            {
                Color barColor = _value >= 85 ? Color.FromArgb(239, 68, 68)
                               : (_value >= 70 ? Color.FromArgb(245, 158, 11)
                               : Color.FromArgb(14, 165, 233));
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
        private DateTime _awakeStart = DateTime.Now;
        private DateTime _lastHotkeyTime = DateTime.MinValue;
        private DateTime _lastDisplayWakeTime = DateTime.MinValue;
        private DateTime _lastAutoBoostTime = DateTime.MinValue;
        private IntPtr _powerNotifyHandle = IntPtr.Zero;

        // Blackout state
        private List<BlackoutForm> _blackoutForms = new List<BlackoutForm>();
        private int _savedBrightness = -1;

        // User Config
        private bool _hkCtrl = true;
        private bool _hkAlt = false;
        private bool _hkShift = false;
        private Keys _hkKey = Keys.I;
        private bool _useHardwarePowerOff = false; // Default false = Anti-lock Blackout + 0% backlight (ideal for S0 Modern Standby!)
        private bool _autoBoost = false;
        private bool _suppressConfigEvents = false;

        private string _configPath;

        // UI Controls
        private NotifyIcon _trayIcon;
        private ToolStripMenuItem _trayAwakeItem;
        private ToolStripMenuItem _trayScreenOffItem;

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

        private Label _lblMemStats;
        private ModernProgressBar _memBar;
        private ModernButton _btnBoostMem;
        private Label _lblBoostResult;
        private CheckBox _chkAutoBoost;

        private System.Windows.Forms.Timer _uiTimer;
        private System.Windows.Forms.Timer _keepAwakeTimer;

        public MainForm()
        {
            string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Illuminate");
            Directory.CreateDirectory(appData);
            _configPath = Path.Combine(appData, "settings.ini");
            LoadSettings();

            InitializeWindow();
            InitializeTray();
            BuildUI();

            // Register display state notification
            Guid guid = NativeMethods.GUID_CONSOLE_DISPLAY_STATE;
            _powerNotifyHandle = NativeMethods.RegisterPowerSettingNotification(this.Handle, ref guid, NativeMethods.DEVICE_NOTIFY_WINDOW_HANDLE);

            // Restore brightness safely if system logs off/shuts down while blacked out
            SystemEvents.SessionEnding += (s, e) => RestoreBrightnessIfNeeded();

            // Start keeping awake immediately on launch
            ApplyKeepAwakeState();
            ApplyHotkey();
            UpdateMemoryUI();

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
        }

        private void InitializeWindow()
        {
            Text = "Illuminate";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(390, 558);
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
            // Top draggable header bar
            Panel header = new Panel();
            header.Bounds = new Rectangle(1, 1, Width - 2, 56);
            header.BackColor = Color.FromArgb(15, 23, 42);
            header.MouseDown += DragWindow_MouseDown;
            Controls.Add(header);

            PictureBox logoBox = new PictureBox();
            logoBox.Bounds = new Rectangle(16, 12, 32, 32);
            logoBox.SizeMode = PictureBoxSizeMode.StretchImage;
            if (this.Icon != null) logoBox.Image = this.Icon.ToBitmap();
            logoBox.MouseDown += DragWindow_MouseDown;
            header.Controls.Add(logoBox);

            Label lblTitle = new Label();
            lblTitle.Text = "Illuminate";
            lblTitle.Font = new Font("Segoe UI", 13f, FontStyle.Bold);
            lblTitle.ForeColor = Color.FromArgb(254, 240, 138);
            lblTitle.Bounds = new Rectangle(56, 8, 180, 24);
            lblTitle.MouseDown += DragWindow_MouseDown;
            header.Controls.Add(lblTitle);

            Label lblSub = new Label();
            lblSub.Text = "防休眠 · 快捷键息屏 · 内存优化";
            lblSub.Font = new Font("Microsoft YaHei UI", 8f);
            lblSub.ForeColor = Color.FromArgb(148, 163, 184);
            lblSub.Bounds = new Rectangle(57, 32, 220, 16);
            lblSub.MouseDown += DragWindow_MouseDown;
            header.Controls.Add(lblSub);

            // Minimize to tray button
            ModernButton btnMin = new ModernButton();
            btnMin.Text = "—";
            btnMin.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnMin.Bounds = new Rectangle(Width - 78, 14, 30, 28);
            btnMin.BaseColor = Color.FromArgb(30, 41, 59);
            btnMin.HoverColor = Color.FromArgb(51, 65, 85);
            btnMin.ForeColor = Color.FromArgb(203, 213, 225);
            btnMin.CornerRadius = 6;
            btnMin.Click += (s, e) => MinimizeToTray();
            header.Controls.Add(btnMin);

            // Close (Hide to tray) button
            ModernButton btnClose = new ModernButton();
            btnClose.Text = "×";
            btnClose.Font = new Font("Segoe UI", 12f, FontStyle.Regular);
            btnClose.Bounds = new Rectangle(Width - 42, 14, 30, 28);
            btnClose.BaseColor = Color.FromArgb(30, 41, 59);
            btnClose.HoverColor = Color.FromArgb(220, 38, 38);
            btnClose.ForeColor = Color.FromArgb(203, 213, 225);
            btnClose.CornerRadius = 6;
            btnClose.Click += (s, e) => MinimizeToTray();
            header.Controls.Add(btnClose);

            // ================= CARD 1: KEEP AWAKE =================
            RoundedPanel cardAwake = new RoundedPanel();
            cardAwake.Bounds = new Rectangle(16, 66, Width - 32, 98);
            Controls.Add(cardAwake);

            _statusDot = new Panel();
            _statusDot.Bounds = new Rectangle(16, 20, 12, 12);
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
            _lblAwakeStatus.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            _lblAwakeStatus.ForeColor = Color.FromArgb(248, 250, 252);
            _lblAwakeStatus.Bounds = new Rectangle(36, 15, 190, 24);
            cardAwake.Controls.Add(_lblAwakeStatus);

            _lblUptime = new Label();
            _lblUptime.Text = "已保持常亮：00:00:00";
            _lblUptime.Font = new Font("Microsoft YaHei UI", 8.5f);
            _lblUptime.ForeColor = Color.FromArgb(148, 163, 184);
            _lblUptime.Bounds = new Rectangle(16, 46, 210, 18);
            cardAwake.Controls.Add(_lblUptime);

            Label lblAwakeHint = new Label();
            lblAwakeHint.Text = "兼容 S0 现代待机防休眠锁屏，退出后自动恢复";
            lblAwakeHint.Font = new Font("Microsoft YaHei UI", 7.7f);
            lblAwakeHint.ForeColor = Color.FromArgb(100, 116, 139);
            lblAwakeHint.Bounds = new Rectangle(16, 68, 270, 18);
            cardAwake.Controls.Add(lblAwakeHint);

            _btnToggleAwake = new ModernButton();
            _btnToggleAwake.Text = "暂停防休眠";
            _btnToggleAwake.Bounds = new Rectangle(cardAwake.Width - 112, 22, 96, 36);
            _btnToggleAwake.BaseColor = Color.FromArgb(16, 185, 129);
            _btnToggleAwake.HoverColor = Color.FromArgb(5, 150, 105);
            _btnToggleAwake.Click += (s, e) => ToggleKeepAwake();
            cardAwake.Controls.Add(_btnToggleAwake);

            // ================= CARD 2: SCREEN HOTKEY =================
            RoundedPanel cardHotkey = new RoundedPanel();
            cardHotkey.Bounds = new Rectangle(16, 176, Width - 32, 174);
            Controls.Add(cardHotkey);

            Label lblHkTitle = new Label();
            lblHkTitle.Text = "快捷键息屏 / 亮屏 (Illuminate)";
            lblHkTitle.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            lblHkTitle.ForeColor = Color.FromArgb(253, 224, 71);
            lblHkTitle.Bounds = new Rectangle(16, 14, 240, 22);
            cardHotkey.Controls.Add(lblHkTitle);

            _btnScreenOffNow = new ModernButton();
            _btnScreenOffNow.Text = "立即息屏";
            _btnScreenOffNow.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
            _btnScreenOffNow.Bounds = new Rectangle(cardHotkey.Width - 94, 11, 78, 28);
            _btnScreenOffNow.BaseColor = Color.FromArgb(245, 158, 11);
            _btnScreenOffNow.HoverColor = Color.FromArgb(217, 119, 6);
            _btnScreenOffNow.ForeColor = Color.FromArgb(15, 23, 42);
            _btnScreenOffNow.Click += (s, e) => TurnScreenOffFromButton();
            cardHotkey.Controls.Add(_btnScreenOffNow);

            _suppressConfigEvents = true;

            _chkCtrl = CreateDarkCheckBox("Ctrl", 16, 48, 56, _hkCtrl);
            _chkAlt = CreateDarkCheckBox("Alt", 76, 48, 52, _hkAlt);
            _chkShift = CreateDarkCheckBox("Shift", 132, 48, 60, _hkShift);
            cardHotkey.Controls.Add(_chkCtrl);
            cardHotkey.Controls.Add(_chkAlt);
            cardHotkey.Controls.Add(_chkShift);

            Label lblPlus = new Label();
            lblPlus.Text = "+";
            lblPlus.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            lblPlus.ForeColor = Color.FromArgb(148, 163, 184);
            lblPlus.Bounds = new Rectangle(196, 48, 18, 24);
            cardHotkey.Controls.Add(lblPlus);

            _cmbKey = new ComboBox();
            _cmbKey.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbKey.BackColor = Color.FromArgb(15, 23, 42);
            _cmbKey.ForeColor = Color.FromArgb(248, 250, 252);
            _cmbKey.FlatStyle = FlatStyle.Flat;
            _cmbKey.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _cmbKey.Bounds = new Rectangle(218, 45, 122, 26);

            List<Keys> availableKeys = new List<Keys>();
            for (Keys k = Keys.A; k <= Keys.Z; k++) availableKeys.Add(k);
            for (Keys k = Keys.F1; k <= Keys.F12; k++) availableKeys.Add(k);
            for (Keys k = Keys.D0; k <= Keys.D9; k++) availableKeys.Add(k);
            foreach (Keys k in availableKeys) _cmbKey.Items.Add(k);
            if (_cmbKey.Items.Contains(_hkKey)) _cmbKey.SelectedItem = _hkKey;
            else _cmbKey.SelectedItem = Keys.I;
            cardHotkey.Controls.Add(_cmbKey);

            // Screen-off mode radio buttons
            _radBlackout = new RadioButton();
            _radBlackout.Text = "黑屏熄灯 (推荐·防锁屏秒亮)";
            _radBlackout.Checked = !_useHardwarePowerOff;
            _radBlackout.ForeColor = Color.FromArgb(226, 232, 240);
            _radBlackout.BackColor = Color.Transparent;
            _radBlackout.Font = new Font("Microsoft YaHei UI", 8.2f);
            _radBlackout.Bounds = new Rectangle(16, 82, 185, 22);
            _radBlackout.Cursor = Cursors.Hand;
            cardHotkey.Controls.Add(_radBlackout);

            _radHardwareOff = new RadioButton();
            _radHardwareOff.Text = "硬件断电 (可能锁屏)";
            _radHardwareOff.Checked = _useHardwarePowerOff;
            _radHardwareOff.ForeColor = Color.FromArgb(148, 163, 184);
            _radHardwareOff.BackColor = Color.Transparent;
            _radHardwareOff.Font = new Font("Microsoft YaHei UI", 8.2f);
            _radHardwareOff.Bounds = new Rectangle(205, 82, 145, 22);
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
            _lblHotkeyStatus.Font = new Font("Microsoft YaHei UI", 8.5f);
            _lblHotkeyStatus.ForeColor = Color.FromArgb(52, 211, 153);
            _lblHotkeyStatus.Bounds = new Rectangle(16, 114, cardHotkey.Width - 32, 20);
            cardHotkey.Controls.Add(_lblHotkeyStatus);

            Label lblHkTip = new Label();
            lblHkTip.Text = "黑屏熄灯模式会自动压低背光并全黑遮罩，不触发S0休眠锁屏";
            lblHkTip.Font = new Font("Microsoft YaHei UI", 7.5f);
            lblHkTip.ForeColor = Color.FromArgb(100, 116, 139);
            lblHkTip.Bounds = new Rectangle(16, 140, cardHotkey.Width - 32, 20);
            cardHotkey.Controls.Add(lblHkTip);

            // ================= CARD 3: MEMORY BOOST =================
            RoundedPanel cardMem = new RoundedPanel();
            cardMem.Bounds = new Rectangle(16, 362, Width - 32, 132);
            Controls.Add(cardMem);

            Label lblMemTitle = new Label();
            lblMemTitle.Text = "内存温和优化 (Memory Boost)";
            lblMemTitle.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            lblMemTitle.ForeColor = Color.FromArgb(56, 189, 248);
            lblMemTitle.Bounds = new Rectangle(16, 14, 220, 22);
            cardMem.Controls.Add(lblMemTitle);

            _lblMemStats = new Label();
            _lblMemStats.Text = "读取中...";
            _lblMemStats.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            _lblMemStats.ForeColor = Color.FromArgb(203, 213, 225);
            _lblMemStats.TextAlign = ContentAlignment.MiddleRight;
            _lblMemStats.Bounds = new Rectangle(cardMem.Width - 175, 14, 159, 22);
            cardMem.Controls.Add(_lblMemStats);

            _memBar = new ModernProgressBar();
            _memBar.Bounds = new Rectangle(16, 44, cardMem.Width - 32, 10);
            cardMem.Controls.Add(_memBar);

            _btnBoostMem = new ModernButton();
            _btnBoostMem.Text = "一键清理内存";
            _btnBoostMem.Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold);
            _btnBoostMem.Bounds = new Rectangle(16, 64, 118, 32);
            _btnBoostMem.BaseColor = Color.FromArgb(14, 165, 233);
            _btnBoostMem.HoverColor = Color.FromArgb(2, 132, 199);
            _btnBoostMem.Click += (s, e) => TriggerMemoryBoost(false);
            cardMem.Controls.Add(_btnBoostMem);

            _lblBoostResult = new Label();
            _lblBoostResult.Text = "适合长时间开机后释放闲置内存";
            _lblBoostResult.Font = new Font("Microsoft YaHei UI", 8.2f);
            _lblBoostResult.ForeColor = Color.FromArgb(148, 163, 184);
            _lblBoostResult.TextAlign = ContentAlignment.MiddleLeft;
            _lblBoostResult.Bounds = new Rectangle(144, 64, cardMem.Width - 156, 32);
            cardMem.Controls.Add(_lblBoostResult);

            _chkAutoBoost = CreateDarkCheckBox("内存超过 85% 时自动温和优化 (每10分钟最多一次)", 16, 103, cardMem.Width - 32, _autoBoost);
            _chkAutoBoost.Font = new Font("Microsoft YaHei UI", 8f);
            _chkAutoBoost.ForeColor = Color.FromArgb(148, 163, 184);
            _chkAutoBoost.CheckedChanged += (s, e) =>
            {
                _autoBoost = _chkAutoBoost.Checked;
                SaveSettings();
            };
            cardMem.Controls.Add(_chkAutoBoost);

            // ================= FOOTER BUTTONS =================
            ModernButton btnHideTray = new ModernButton();
            btnHideTray.Text = "挂入后台托盘";
            btnHideTray.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            btnHideTray.Bounds = new Rectangle(16, 506, 170, 36);
            btnHideTray.BaseColor = Color.FromArgb(30, 41, 59);
            btnHideTray.HoverColor = Color.FromArgb(51, 65, 85);
            btnHideTray.BorderColor = Color.FromArgb(71, 85, 105);
            btnHideTray.ForeColor = Color.FromArgb(226, 232, 240);
            btnHideTray.Click += (s, e) => MinimizeToTray();
            Controls.Add(btnHideTray);

            ModernButton btnExit = new ModernButton();
            btnExit.Text = "彻底退出 (恢复休眠)";
            btnExit.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            btnExit.Bounds = new Rectangle(Width - 186, 506, 170, 36);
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
                // Include ES_DISPLAY_REQUIRED so S0 Modern Standby laptops NEVER enter standby or auto-lock!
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
                _trayIcon.Text = _keepAwake ? "Illuminate - 防休眠运行中" : "Illuminate - 已暂停防休眠";
            }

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

            // If blackout mode is currently active, always wake immediately!
            if (_isBlackoutActive)
            {
                ExitBlackoutMode();
                return;
            }

            if (!_useHardwarePowerOff)
            {
                // Default Mode: Instant pure-black curtain + dim backlight to 0% (Zero flicker, Zero S0 lock!)
                EnterBlackoutMode();
            }
            else
            {
                // Hardware Power Off mode with anti-flicker wake guard:
                // Pressing Ctrl before I often wakes the monitor 50ms BEFORE WM_HOTKEY arrives!
                // If the display JUST woke up within the last 1.5s, treat this Ctrl+I as "wake complete" and do NOT turn off again!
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

        // ---- Mode 1: Anti-Lock Blackout + Minimum Backlight ----
        private void EnterBlackoutMode()
        {
            if (_isBlackoutActive) return;
            _isBlackoutActive = true;

            // Cover every connected screen immediately with pure #000000
            foreach (Screen scr in Screen.AllScreens)
            {
                BlackoutForm bf = new BlackoutForm(scr.Bounds, () =>
                {
                    try { BeginInvoke((Action)ExitBlackoutMode); } catch { }
                });
                _blackoutForms.Add(bf);
                bf.Show();
            }

            // Dim laptop backlight to 0% in background (instant visual blackout, no UI stall)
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

        // ---- Mode 2: Hardware Monitor Power Off (with anti-flicker wake guard) ----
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
                // Release ES_DISPLAY_REQUIRED briefly so hardware monitor power off is respected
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
                            // Display just woke up from hardware-off! Record timestamp to prevent Ctrl+I double-toggle flicker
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
        static void Main()
        {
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
