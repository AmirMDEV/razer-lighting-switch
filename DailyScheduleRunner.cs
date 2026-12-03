namespace RazerLightingSwitch;

internal sealed class DailyScheduleRunner : IDisposable
{
    private readonly RazerHidClient _lighting;
    private readonly AppSettings _settings;
    private readonly CancellationToken _token;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly Action<LightingScheduleEntry> _applied;
    private string? _handledOccurrenceKey;
    private bool _applying;

    internal DailyScheduleRunner(
        RazerHidClient lighting,
        AppSettings settings,
        CancellationToken token,
        string? initialOccurrenceKey,
        Action<LightingScheduleEntry> applied)
    {
        _lighting = lighting;
        _settings = settings;
        _token = token;
        _handledOccurrenceKey = initialOccurrenceKey;
        _applied = applied;
        _timer = new System.Windows.Forms.Timer { Interval = 10_000 };
        _timer.Tick += async (_, _) => await CheckAsync();
    }

    internal void Start() => _timer.Start();

    internal void SchedulesChanged()
    {
        _handledOccurrenceKey = LightingScheduleLogic
            .SelectActive(_settings.GetSchedulesSnapshot(), DateTime.Now)
            ?.OccurrenceKey;
        AppPaths.Log("Daily schedule saved; next due time will apply automatically");
    }

    private async Task CheckAsync()
    {
        if (_applying || _token.IsCancellationRequested) return;
        var active = LightingScheduleLogic.SelectActive(_settings.GetSchedulesSnapshot(), DateTime.Now);
        if (active is null || active.OccurrenceKey == _handledOccurrenceKey) return;

        _applying = true;
        try
        {
            var entry = active.Entry;
            if (!await _lighting.ApplyColorAsync(
                    entry.Color,
                    entry.Brightness,
                    $"schedule {entry.TimeText}",
                    _settings,
                    _token))
                return;

            _settings.LastMode = "rgb";
            _settings.ColorArgb = entry.ColorArgb;
            _settings.Brightness = entry.Brightness;
            _settings.Save();
            _handledOccurrenceKey = active.OccurrenceKey;
            _applied(entry);
            AppPaths.Log(
                $"Daily schedule applied {entry.TimeText} {entry.ColorText} {entry.Brightness}%");
        }
        catch (OperationCanceledException) when (_token.IsCancellationRequested) { }
        finally
        {
            _applying = false;
        }
    }

    public void Dispose()
    {
        _timer.Stop();
        _timer.Dispose();
    }
}
