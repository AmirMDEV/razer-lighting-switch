namespace RazerLightingSwitch;

internal sealed class DailyScheduleForm : Form
{
    private readonly AppSettings _settings;
    private readonly ListBox _list;
    private readonly DateTimePicker _time;
    private readonly Button _colorButton;
    private readonly NumericUpDown _brightness;
    private readonly CheckBox _enabled;
    private readonly Button _add;
    private readonly Button _update;
    private readonly Button _remove;
    private readonly Label _status;
    private Color _selectedColor;
    private bool _keepOpen;
    private bool _showWithoutActivation;
    private bool _suspendAutoHide;

    internal event EventHandler? SchedulesChanged;

    protected override bool ShowWithoutActivation => _showWithoutActivation;

    internal DailyScheduleForm(AppSettings settings)
    {
        _settings = settings;
        _selectedColor = settings.BaseColor;

        Text = "Daily lighting schedule";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        ClientSize = new Size(456, 410);
        Padding = new Padding(16);
        Font = new Font("Segoe UI", 9f);
        AutoScaleMode = AutoScaleMode.Dpi;

        var title = new Label
        {
            Text = "Daily colour and brightness",
            Font = new Font(Font, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(16, 16)
        };
        var help = new Label
        {
            Text = "Each enabled time runs every day.",
            AutoSize = true,
            Location = new Point(16, 38)
        };
        _list = new ListBox
        {
            Location = new Point(16, 65),
            Size = new Size(424, 132),
            IntegralHeight = false,
            AccessibleName = "Daily lighting times"
        };
        _list.SelectedIndexChanged += (_, _) => LoadSelected();

        var timeLabel = new Label { Text = "Time", AutoSize = true, Location = new Point(16, 216) };
        _time = new DateTimePicker
        {
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "HH:mm",
            ShowUpDown = true,
            Location = new Point(16, 238),
            Size = new Size(90, 27),
            AccessibleName = "Schedule time"
        };

        var colorLabel = new Label { Text = "Colour", AutoSize = true, Location = new Point(126, 216) };
        _colorButton = new Button
        {
            Location = new Point(126, 237),
            Size = new Size(138, 29),
            AccessibleName = "Choose schedule colour"
        };
        _colorButton.Click += (_, _) => ChooseColor();

        var brightnessLabel = new Label
        {
            Text = "Brightness",
            AutoSize = true,
            Location = new Point(284, 216)
        };
        _brightness = new NumericUpDown
        {
            Minimum = 0,
            Maximum = 100,
            Value = Math.Clamp(settings.Brightness, 0, 100),
            Location = new Point(284, 238),
            Size = new Size(72, 27),
            TextAlign = HorizontalAlignment.Right,
            AccessibleName = "Schedule brightness"
        };
        var percent = new Label { Text = "%", AutoSize = true, Location = new Point(360, 242) };
        _enabled = new CheckBox
        {
            Text = "Enabled",
            Checked = true,
            AutoSize = true,
            Location = new Point(382, 239),
            AccessibleName = "Schedule enabled"
        };

        _add = new Button
        {
            Text = "Add time",
            Location = new Point(16, 286),
            Size = new Size(126, 34),
            AccessibleName = "Add daily lighting time"
        };
        _add.Click += (_, _) => SaveEntry(null);
        _update = new Button
        {
            Text = "Update selected",
            Location = new Point(152, 286),
            Size = new Size(142, 34),
            Enabled = false,
            AccessibleName = "Update selected daily lighting time"
        };
        _update.Click += (_, _) =>
        {
            if (_list.SelectedItem is ScheduleListItem item) SaveEntry(item.Entry.Id);
        };
        _remove = new Button
        {
            Text = "Remove",
            Location = new Point(304, 286),
            Size = new Size(136, 34),
            Enabled = false,
            AccessibleName = "Remove selected daily lighting time"
        };
        _remove.Click += (_, _) => RemoveSelected();

        _status = new Label
        {
            Text = "At startup, the latest enabled time is restored.",
            AutoSize = false,
            Location = new Point(16, 340),
            Size = new Size(424, 52),
            AccessibleName = "Schedule status"
        };

        Controls.AddRange([
            title, help, _list, timeLabel, _time, colorLabel, _colorButton,
            brightnessLabel, _brightness, percent, _enabled,
            _add, _update, _remove, _status
        ]);

        Deactivate += (_, _) => { if (!_keepOpen && !_suspendAutoHide) Hide(); };
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Hide(); };
        UpdateColorButton();
        ReloadEntries();
    }

    internal void ShowNearTray(bool light, bool keepOpenForTest = false)
    {
        _keepOpen = keepOpenForTest;
        _showWithoutActivation = keepOpenForTest;
        ApplyTheme(light);
        ReloadEntries();

        var work = keepOpenForTest
            ? Screen.AllScreens.FirstOrDefault(screen => !screen.Primary)?.WorkingArea
                ?? Screen.PrimaryScreen?.WorkingArea
                ?? Screen.FromPoint(Cursor.Position).WorkingArea
            : Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(work.Right - Width - 12, work.Bottom - Height - 12);

        if (!Visible) Show();
        if (!keepOpenForTest)
        {
            Activate();
            _time.Focus();
        }
        AppPaths.Log($"Schedule window shown keepOpen={keepOpenForTest}");
    }

    internal void ApplyTheme(bool light)
    {
        var background = light ? Color.FromArgb(248, 249, 251) : Color.FromArgb(20, 24, 31);
        var foreground = light ? Color.FromArgb(22, 32, 49) : Color.FromArgb(239, 242, 246);
        BackColor = background;
        ForeColor = foreground;
        _list.BackColor = light ? Color.White : Color.FromArgb(31, 37, 46);
        _list.ForeColor = foreground;
        _time.CalendarForeColor = foreground;
        _time.CalendarMonthBackground = background;
        _brightness.BackColor = light ? Color.White : Color.FromArgb(31, 37, 46);
        _brightness.ForeColor = foreground;
        _enabled.ForeColor = foreground;
        _status.ForeColor = light ? Color.FromArgb(69, 78, 90) : Color.FromArgb(194, 201, 211);
        UpdateColorButton();
    }

    private void ReloadEntries(string? selectId = null)
    {
        var entries = _settings.GetSchedulesSnapshot()
            .OrderBy(entry => entry.MinuteOfDay)
            .ToArray();
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var entry in entries) _list.Items.Add(new ScheduleListItem(entry));
        _list.EndUpdate();

        if (selectId is not null)
        {
            for (var index = 0; index < _list.Items.Count; index++)
            {
                if (_list.Items[index] is ScheduleListItem item && item.Entry.Id == selectId)
                {
                    _list.SelectedIndex = index;
                    break;
                }
            }
        }

        if (_list.SelectedIndex < 0)
        {
            _time.Value = DateTime.Today.AddHours(DateTime.Now.Hour).AddMinutes(DateTime.Now.Minute);
            _selectedColor = _settings.BaseColor;
            _brightness.Value = Math.Clamp(_settings.Brightness, 0, 100);
            _enabled.Checked = true;
            _update.Enabled = false;
            _remove.Enabled = false;
            UpdateColorButton();
        }
    }

    private void LoadSelected()
    {
        if (_list.SelectedItem is not ScheduleListItem item)
        {
            _update.Enabled = false;
            _remove.Enabled = false;
            return;
        }

        var entry = item.Entry;
        _time.Value = DateTime.Today.AddMinutes(entry.MinuteOfDay);
        _selectedColor = entry.Color;
        _brightness.Value = entry.Brightness;
        _enabled.Checked = entry.Enabled;
        _update.Enabled = true;
        _remove.Enabled = true;
        UpdateColorButton();
    }

    private void ChooseColor()
    {
        using var dialog = new ColorDialog
        {
            Color = _selectedColor,
            FullOpen = true,
            AnyColor = true
        };
        _suspendAutoHide = true;
        try
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            _selectedColor = dialog.Color;
            UpdateColorButton();
        }
        finally
        {
            _suspendAutoHide = false;
        }
    }

    private void SaveEntry(string? selectedId)
    {
        var minute = (_time.Value.Hour * 60) + _time.Value.Minute;
        var entries = _settings.GetSchedulesSnapshot().Select(entry => entry.Clone()).ToList();
        var target = selectedId is null
            ? entries.FirstOrDefault(entry => entry.MinuteOfDay == minute)
            : entries.FirstOrDefault(entry => entry.Id == selectedId);
        target ??= new LightingScheduleEntry();

        var duplicate = entries.FirstOrDefault(entry =>
            entry.MinuteOfDay == minute && entry.Id != target.Id);
        if (duplicate is not null)
        {
            entries.Remove(target);
            target = duplicate;
        }
        if (!entries.Any(entry => entry.Id == target.Id)) entries.Add(target);

        target.MinuteOfDay = minute;
        target.ColorArgb = _selectedColor.ToArgb();
        target.Brightness = (int)_brightness.Value;
        target.Enabled = _enabled.Checked;
        _settings.ReplaceSchedules(entries);
        SchedulesChanged?.Invoke(this, EventArgs.Empty);
        ReloadEntries(target.Id);
        _status.Text = $"Saved {target.TimeText}  {target.ColorText}  {target.Brightness}% every day.";
    }

    private void RemoveSelected()
    {
        if (_list.SelectedItem is not ScheduleListItem selected) return;
        var entries = _settings.GetSchedulesSnapshot()
            .Where(entry => entry.Id != selected.Entry.Id)
            .ToArray();
        _settings.ReplaceSchedules(entries);
        SchedulesChanged?.Invoke(this, EventArgs.Empty);
        ReloadEntries();
        _status.Text = $"Removed {selected.Entry.TimeText}.";
    }

    private void UpdateColorButton()
    {
        _colorButton.Text = _selectedColor == Color.Black
            ? "Black  #000000"
            : _selectedColor == Color.White
                ? "White  #FFFFFF"
                : $"Pick  #{_selectedColor.R:X2}{_selectedColor.G:X2}{_selectedColor.B:X2}";
        _colorButton.BackColor = _selectedColor;
        var luminance = (0.2126 * _selectedColor.R) + (0.7152 * _selectedColor.G) + (0.0722 * _selectedColor.B);
        _colorButton.ForeColor = luminance < 130 ? Color.White : Color.Black;
        _colorButton.FlatStyle = FlatStyle.Flat;
        _colorButton.FlatAppearance.BorderColor = luminance < 130 ? Color.White : Color.FromArgb(70, 80, 92);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnFormClosing(e);
    }

    private sealed record ScheduleListItem(LightingScheduleEntry Entry)
    {
        public override string ToString() =>
            $"{(Entry.Enabled ? "On " : "Off")}   {Entry.TimeText}     {Entry.ColorText}     {Entry.Brightness}%";
    }
}
