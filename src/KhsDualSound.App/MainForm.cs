using System.Drawing;
using System.Runtime.InteropServices;
using KhsDualSound.App.Audio;
using KhsDualSound.App.Models;
using KhsDualSound.App.Services;
using KhsDualSound.App.Sync;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;

namespace KhsDualSound.App;

public sealed class MainForm : Form
{
    private const int WmHotkey = 0x0312;
    private const int HotkeyId = 0x4B48;
    private const int DwmwaUseImmersiveDarkMode = 20;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly AudioEngine _engine;
    private readonly SyncSessionManager _syncManager;
    private readonly WebView2 _webView;
    private readonly NotifyIcon _trayIcon;
    private readonly ToolStripMenuItem _trayToggleItem;
    private readonly Icon _appIcon;

    private AppBridge? _bridge;
    private bool _allowClose;
    private bool _shownTrayHint;

    public MainForm(AudioEngine engine, SyncSessionManager syncManager, bool startMinimized)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _syncManager = syncManager ?? throw new ArgumentNullException(nameof(syncManager));
        _appIcon = TrayIconHelper.CreateKhsIcon();

        Text = "KHS DualSound — صدای دوگانه";
        Icon = _appIcon;
        Size = new Size(940, 700);
        MinimumSize = new Size(740, 580);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(0xF5, 0xF5, 0xF2);

        _webView = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = Color.FromArgb(0xF5, 0xF5, 0xF2)
        };
        Controls.Add(_webView);

        _trayToggleItem = new ToolStripMenuItem("شروع پخش دوگانه");
        _trayToggleItem.Click += (_, _) =>
        {
            _ = Task.Run(() =>
            {
                try
                {
                    var (ok, err) = _engine.Toggle();
                    if (!ok && err != null && !IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke(() => _trayIcon?.ShowBalloonTip(3000, "KHS DualSound", err, ToolTipIcon.Warning));
                    }
                }
                catch (Exception ex)
                {
                    AppLogger.Error("Tray toggle failed", ex);
                }
            });
        };

        var trayMenu = new ContextMenuStrip();
        trayMenu.RightToLeft = RightToLeft.Yes;
        var openItem = new ToolStripMenuItem("باز کردن KHS DualSound");
        openItem.Font = new Font(trayMenu.Font, FontStyle.Bold);
        openItem.Click += (_, _) => RestoreFromTray();

        var exitItem = new ToolStripMenuItem("خروج کامل و بازگردانی صدا");
        exitItem.Click += (_, _) => ExitApplication();

        trayMenu.Items.Add(openItem);
        trayMenu.Items.Add(_trayToggleItem);
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add(exitItem);

        _trayIcon = new NotifyIcon
        {
            Icon = _appIcon,
            Text = "KHS DualSound — صدای دوگانه",
            ContextMenuStrip = trayMenu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();

        _engine.StateChanged += OnEngineStateChanged;

        Load += async (_, _) =>
        {
            var settings = _engine.GetSettings();
            ApplyThemeToWindow(settings.Theme);
            UpdateGlobalHotkey(settings.GlobalHotkeyEnabled, settings.GlobalHotkey);
            await InitializeWebViewAsync();

            if (startMinimized)
            {
                MinimizeToTray(showHint: false);
            }
        };

        FormClosing += OnFormClosing;
    }

    private async Task InitializeWebViewAsync()
    {
        try
        {
            string userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "KhsDualSound",
                "WebView2");

            var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
            await _webView.EnsureCoreWebView2Async(env);

            var core = _webView.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = true;
            core.Settings.IsStatusBarEnabled = false;

            _bridge = new AppBridge(
                _engine,
                _syncManager,
                _webView,
                this,
                ApplyThemeToWindow,
                UpdateGlobalHotkey,
                () => MinimizeToTray(showHint: false));

            core.WebMessageReceived += (_, e) => _bridge.HandleWebMessage(e.WebMessageAsJson);
            core.NavigationCompleted += (_, e) =>
            {
                if (e.IsSuccess)
                    _bridge.PushCurrentState();
            };

            string? devUrl = Environment.GetEnvironmentVariable("KHS_DEV_URL");
            if (!string.IsNullOrWhiteSpace(devUrl))
            {
                core.Navigate(devUrl);
            }
            else
            {
                string wwwroot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
                if (!Directory.Exists(wwwroot))
                    Directory.CreateDirectory(wwwroot);

                core.SetVirtualHostNameToFolderMapping(
                    "app.khs.local",
                    wwwroot,
                    CoreWebView2HostResourceAccessKind.Allow);

                core.Navigate("https://app.khs.local/index.html");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"راه‌اندازی رابط کاربری WebView2 با خطا مواجه شد:\n{ex.Message}",
                "KHS DualSound",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private void OnEngineStateChanged(EngineSnapshot snapshot)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke(() =>
            {
                if (IsDisposed) return;
                _trayToggleItem.Text = snapshot.IsRunning ? "توقف پخش دوگانه" : "شروع پخش دوگانه";
                _trayIcon.Text = snapshot.IsRunning
                    ? "KHS DualSound — پخش دوگانه فعال"
                    : "KHS DualSound — متوقف";
            });
        }
        catch (Exception ex)
        {
            AppLogger.Error("MainForm.OnEngineStateChanged BeginInvoke failed", ex);
        }
    }

    private void ApplyThemeToWindow(ThemeMode theme)
    {
        bool isDark = theme switch
        {
            ThemeMode.Dark => true,
            ThemeMode.Light => false,
            _ => IsWindowsDarkMode()
        };

        int useDark = isDark ? 1 : 0;
        if (IsHandleCreated)
        {
            DwmSetWindowAttribute(Handle, DwmwaUseImmersiveDarkMode, ref useDark, sizeof(int));
        }
        BackColor = isDark ? Color.FromArgb(0x10, 0x11, 0x0F) : Color.FromArgb(0xF5, 0xF5, 0xF2);
    }

    private static bool IsWindowsDarkMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            object? val = key?.GetValue("AppsUseLightTheme");
            return val is int i && i == 0;
        }
        catch
        {
            return false;
        }
    }

    private void UpdateGlobalHotkey(bool enabled, string hotkey)
    {
        if (!IsHandleCreated) return;
        UnregisterHotKey(Handle, HotkeyId);

        if (!enabled || string.IsNullOrWhiteSpace(hotkey))
            return;

        uint modifiers = 0x4000; // MOD_NOREPEAT
        uint vk = (uint)Keys.D;

        foreach (string part in hotkey.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)) modifiers |= 0x0002;
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase)) modifiers |= 0x0001;
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase)) modifiers |= 0x0004;
            else if (part.Length == 1 && char.IsLetterOrDigit(part[0]))
            {
                vk = char.ToUpperInvariant(part[0]);
            }
        }

        RegisterHotKey(Handle, HotkeyId, modifiers, vk);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam.ToInt32() == HotkeyId)
        {
            _ = Task.Run(() =>
            {
                try { _engine.Toggle(); }
                catch (Exception ex) { AppLogger.Error("Global hotkey toggle failed", ex); }
            });
            return;
        }
        base.WndProc(ref m);
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            MinimizeToTray(showHint: true);
        }
    }

    private void MinimizeToTray(bool showHint)
    {
        Hide();
        ShowInTaskbar = false;
        if (showHint && !_shownTrayHint)
        {
            _shownTrayHint = true;
            _trayIcon.ShowBalloonTip(
                2500,
                "KHS DualSound",
                "برنامه در پس‌زمینه (System Tray) فعال ماند تا پخش صدا قطع نشود.",
                ToolTipIcon.Info);
        }
    }

    public void RestoreFromTray()
    {
        ShowInTaskbar = true;
        Show();
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        Activate();
    }

    private void ExitApplication()
    {
        _allowClose = true;
        _engine.Stop(silent: true);
        _syncManager.StopSession(silent: true);
        _trayIcon.Visible = false;
        Close();
        Application.Exit();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (IsHandleCreated)
                UnregisterHotKey(Handle, HotkeyId);

            _engine.StateChanged -= OnEngineStateChanged;
            _bridge?.Dispose();
            _trayIcon.Dispose();
            _appIcon.Dispose();
            _webView.Dispose();
        }
        base.Dispose(disposing);
    }
}
