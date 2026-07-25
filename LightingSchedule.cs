namespace RazerLightingSwitch;

internal sealed class LightingScheduleEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public bool Enabled { get; set; } = true;
    public int MinuteOfDay { get; set; } = 8 * 60;
    public int ColorArgb { get; set; } = Color.White.ToArgb();
    public int Brightness { get; set; } = 100;

    internal Color Color => Color.FromArgb(ColorArgb);
    internal string TimeText => $"{MinuteOfDay / 60:00}:{MinuteOfDay % 60:00}";
    internal string ColorText => $"#{Color.R:X2}{Color.G:X2}{Color.B:X2}";

    internal LightingScheduleEntry Clone() => new()
    {
        Id = Id,
        Enabled = Enabled,
        MinuteOfDay = MinuteOfDay,
        ColorArgb = ColorArgb,
        Brightness = Brightness
    };

    internal LightingScheduleEntry CloneNormalized()
    {
        var clone = Clone();
        if (string.IsNullOrWhiteSpace(clone.Id)) clone.Id = Guid.NewGuid().ToString("N");
        clone.MinuteOfDay = Math.Clamp(clone.MinuteOfDay, 0, (24 * 60) - 1);
        clone.Brightness = Math.Clamp(clone.Brightness, 0, 100);
        return clone;
    }
}

internal sealed record ActiveLightingSchedule(
    LightingScheduleEntry Entry,
    DateOnly OccurrenceDate)
{
    internal string OccurrenceKey => $"{Entry.Id}:{OccurrenceDate:yyyyMMdd}";
}

internal static class LightingScheduleLogic
{
    internal static ActiveLightingSchedule? SelectActive(
        IEnumerable<LightingScheduleEntry> schedules,
        DateTime localNow)
    {
        var enabled = schedules
            .Where(entry => entry.Enabled)
            .Select(entry => entry.CloneNormalized())
            .OrderBy(entry => entry.MinuteOfDay)
            .ToArray();
        if (enabled.Length == 0) return null;

        var minuteNow = (localNow.Hour * 60) + localNow.Minute;
        var selected = enabled.LastOrDefault(entry => entry.MinuteOfDay <= minuteNow);
        var occurrenceDate = DateOnly.FromDateTime(localNow);
        if (selected is null)
        {
            selected = enabled[^1];
            occurrenceDate = occurrenceDate.AddDays(-1);
        }

        return new ActiveLightingSchedule(selected, occurrenceDate);
    }
}
