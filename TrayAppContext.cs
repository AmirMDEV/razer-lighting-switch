using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace RazerLightingSwitch;

internal sealed class TrayAppContext : ApplicationContext
{
    private const string StartupKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupValueName = "AmirRazerLightingSwitch";
    private readonly RazerHidClient _lighting;
    private readonly AppSettings _settings;
    private readonly CancellationTokenSource _lifetime;
    private readonly NotifyIcon _tray;
    private readonly RgbPickerForm _picker;
    private readonly DailyScheduleForm _scheduleForm;
    private readonly DailyScheduleRunner _scheduleRunner;
    private readonly HotkeyWindow _hotkeys;
    private readonly ToolStripMenuItem _startupItem;
    private readonly ToolStripMenuItem _logoItem;
    private bool _updatingLogo;

    internal TrayAppContext(
        RazerHidClient lighting,
        AppSettings settings,
        CancellationTokenSource lifetime,
        string? initialScheduleOccurrenceKey)
    {
        _lighting = lighting;
        _settings = settings;
        _lifetime = lifetime;
        _picker = new RgbPickerForm(settings);
        _ = _picker.Handle;
        _picker.ColorCommitted += (_, e) => ApplyRgb(e.Color, e.Brightness);
        _picker.ScheduleRequested += (_, _) => ShowSchedule();
        _picker.LogoChanged += (_, enabled) => SetLogoFollowing(enabled);
        _scheduleForm = new DailyScheduleForm(settings);
        _ = _scheduleForm.Handle;
        _hotkeys = new HotkeyWindow(command =>
        {
            if (command == "show") ShowPicker(); else ApplyPreset(command);
        });

        var menu = new ContextMenuStrip { ShowImageMargin = false };
        var blackItem = menu.Items.Add("Black    Ctrl+Alt+B", null, (_, _) => ApplyPreset("black"));
        menu.Items.Add("White    Ctrl+Alt+W", null, (_, _) => ApplyPreset("white"));
        menu.Items.Add("RGB wheel    Ctrl+Alt+L", null, (_, _) => ShowPicker());
        _logoItem = new ToolStripMenuItem("Razer logo light")
        {
            Checked = settings.LogoFollowsLighting,
            CheckOnClick = true
        };
        _logoItem.CheckedChanged += (_, _) =>
        {
            if (!_updatingLogo) SetLogoFollowing(_logoItem.Checked);
        };
        menu.Items.Add(_logoItem);
        menu.Items.Add("Daily schedule...", null, (_, _) => ShowSchedule());
        menu.Items.Add(new ToolStripSeparator());
        _startupItem = new ToolStripMenuItem("Start with Windows") { Checked = IsStartupEnabled(), CheckOnClick = true };
        _picker.StartupChanged += (_, enabled) => _startupItem.Checked = enabled;
        _startupItem.CheckedChanged += (_, _) =>
        {
            SetStartup(_startupItem.Checked);
            _picker.SetStartupState(_startupItem.Checked);
        };
        _picker.SetStartupState(_startupItem.Checked);
        menu.Items.Add(_startupItem);
        menu.Items.Add("Exit", null, (_, _) => ExitThread());

        _tray = new NotifyIcon
        {
            Icon = LoadTrayIcon(),
            Text = AppPaths.ProductName,
            Visible = true,
            ContextMenuStrip = menu
        };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowPicker(); };

        _scheduleRunner = new DailyScheduleRunner(
            lighting,
            settings,
            lifetime.Token,
            initialScheduleOccurrenceKey,
            entry =>
            {
                _picker.SetColor(entry.Color, entry.Brightness);
                _tray.Text = $"Razer Lighting - scheduled {entry.TimeText}";
            });
        _scheduleForm.SchedulesChanged += (_, _) => _scheduleRunner.SchedulesChanged();
        _hotkeys.Register();
        _scheduleRunner.Start();
        blackItem.Text = $"Black    {_hotkeys.BlackShortcutText}";
        AppPaths.Log($"Picker hwnd={_picker.Handle.ToInt64()}");
        AppPaths.Log($"Schedule hwnd={_scheduleForm.Handle.ToInt64()}");
        AppPaths.Log($"Tray ready with hotkeys {_hotkeys.BlackShortcutText} Ctrl+Alt+W Ctrl+Alt+L");
    }

    internal void ShowPickerSoon()
    {
        EventHandler? handler = null;
        handler = (_, _) =>
        {
            Application.Idle -= handler;
            ShowPicker();
        };
        Application.Idle += handler;
    }

    internal void ShowScheduleSoon(bool light)
    {
        EventHandler? handler = null;
        handler = (_, _) =>
        {
            Application.Idle -= handler;
            ShowSchedule(light, true);
        };
        Application.Idle += handler;
    }

    internal void HandleExternalCommand(string command)
    {
        if (_picker.IsDisposed) return;
        _picker.BeginInvoke(new Action(() =>
        {
            switch (command)
            {
                case "black": ApplyPreset("black"); break;
                case "white": ApplyPreset("white"); break;
                case "show-light": ShowPicker(true, true); break;
                case "show-dark": ShowPicker(false, true); break;
                case "show-schedule-light": ShowSchedule(true, true); break;
                case "show-schedule-dark": ShowSchedule(false, true); break;
                case "startup-on": _startupItem.Checked = true; break;
                case "startup-off": _startupItem.Checked = false; break;
                case "logo-on": SetLogoFollowing(true); break;
                case "logo-off": SetLogoFollowing(false); break;
                case "exit": ExitThread(); break;
                case var rgb when rgb.StartsWith("rgb:", StringComparison.OrdinalIgnoreCase): ApplyRgbCommand(rgb); break;
                default: ShowPicker(); break;
            }
        }));
    }

    private void ApplyRgbCommand(string command)
    {
        var parts = command.Split(':');
        if (parts.Length != 3 || parts[1].Length != 6 ||
            !int.TryParse(parts[2], out var brightness)) return;
        try
        {
            var color = ColorTranslator.FromHtml("#" + parts[1]);
            _picker.SetColor(color, Math.Clamp(brightness, 0, 100));
            ApplyRgb(color, Math.Clamp(brightness, 0, 100));
        }
        catch { }
    }

    private async void ApplyPreset(string command)
    {
        if (await _lighting.ApplyCommandAsync(command, _settings, _lifetime.Token))
        {
            _settings.LastMode = command;
            if (command is "black" or "white")
            {
                _settings.ColorArgb = command == "black" ? Color.Black.ToArgb() : Color.White.ToArgb();
                _settings.Brightness = 100;
                _picker.SetColor(command == "black" ? Color.Black : Color.White, 100);
            }
            _settings.Save();
            _tray.Text = command == "black" ? "Razer Lighting - Black" : "Razer Lighting - White";
        }
    }

    private async void ApplyRgb(Color color, int brightness)
    {
        if (await _lighting.ApplyColorAsync(color, brightness, "rgb", _settings, _lifetime.Token))
        {
            _settings.LastMode = "rgb";
            _settings.ColorArgb = color.ToArgb();
            _settings.Brightness = brightness;
            _settings.Save();
            _tray.Text = $"Razer Lighting - #{color.R:X2}{color.G:X2}{color.B:X2} {brightness}%";
        }
    }

    private async void SetLogoFollowing(bool enabled)
    {
        _updatingLogo = true;
        try
        {
            _logoItem.Checked = enabled;
            _picker.SetLogoState(enabled);
        }
        finally
        {
            _updatingLogo = false;
        }

        _settings.LogoFollowsLighting = enabled;
        _settings.Save();
        await _lighting.ApplyCommandAsync(_settings.LastMode, _settings, _lifetime.Token);
        AppPaths.Log($"Razer logo light {(enabled ? "enabled" : "disabled")}");
    }

    private void ShowPicker(bool? lightOverride = null, bool keepOpenForTest = false)
    {
        _picker.ApplyTheme(lightOverride ?? SystemThemeIsLight());
        _picker.ShowNearTray(keepOpenForTest);
        AppPaths.Log("Picker shown");
    }

    private void ShowSchedule(bool? lightOverride = null, bool keepOpenForTest = false)
    {
        _scheduleForm.ShowNearTray(lightOverride ?? SystemThemeIsLight(), keepOpenForTest);
        AppPaths.Log("Daily schedule shown");
    }

    private void SetStartup(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(StartupKeyPath);
        if (enabled)
            key.SetValue(StartupValueName, $"\"{Environment.ProcessPath}\" startup");
        else
            key.DeleteValue(StartupValueName, false);
        _settings.StartWithWindows = enabled;
        _settings.Save();
        AppPaths.Log($"Startup {(enabled ? "enabled" : "disabled")}");
    }

    private static bool IsStartupEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(StartupKeyPath);
        return key?.GetValue(StartupValueName) is string;
    }

    private static bool SystemThemeIsLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return (key?.GetValue("AppsUseLightTheme") as int? ?? 1) != 0;
    }

    private static Icon LoadTrayIcon()
    {
        var iconPath = Path.Combine(AppContext.BaseDirectory, "assets", "keyboard-white.ico");
        if (File.Exists(iconPath)) return new Icon(iconPath);
        return Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? string.Empty) ?? SystemIcons.Application;
    }

    protected override void ExitThreadCore()
    {
        AppPaths.Log("Controller exit requested");
        _lifetime.Cancel();
        base.ExitThreadCore();
        _scheduleRunner.Dispose();
        _hotkeys.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        _scheduleForm.Dispose();
        _picker.Dispose();
        AppPaths.Log("Controller exit complete");
    }

    private sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        private const int WmHotkey = 0x0312;
        private const uint ModAlt = 0x0001;
        private const uint ModControl = 0x0002;
        private const uint ModShift = 0x0004;
        private const uint ModNoRepeat = 0x4000;
        private readonly Action<string> _callback;
        internal string BlackShortcutText { get; private set; } = "Ctrl+Alt+B";

        internal HotkeyWindow(Action<string> callback)
        {
            _callback = callback;
            CreateHandle(new CreateParams { Caption = "RazerLightingHotkeys", Parent = new IntPtr(-3) });
        }

        internal void Register()
        {
            var black = RegisterHotKey(Handle, 1, ModControl | ModAlt | ModNoRepeat, (uint)Keys.B);
            if (!black)
            {
                BlackShortcutText = "Ctrl+Alt+Shift+B";
                black = RegisterHotKey(Handle, 1, ModControl | ModAlt | ModShift | ModNoRepeat, (uint)Keys.B);
            }
            var white = RegisterHotKey(Handle, 2, ModControl | ModAlt | ModNoRepeat, (uint)Keys.W);
            var rgb = RegisterHotKey(Handle, 3, ModControl | ModAlt | ModNoRepeat, (uint)Keys.L);
            AppPaths.Log($"Hotkey registration black={black} white={white} rgb={rgb} hwnd={Handle.ToInt64()} blackShortcut={BlackShortcutText}");
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmHotkey)
            {
                _callback(m.WParam.ToInt32() switch { 1 => "black", 2 => "white", _ => "show" });
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            UnregisterHotKey(Handle, 1);
            UnregisterHotKey(Handle, 2);
            UnregisterHotKey(Handle, 3);
            DestroyHandle();
        }

        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint virtualKey);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    }
}
