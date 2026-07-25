using RazerLightingSwitch;
using System.Drawing;

var morning = new LightingScheduleEntry
{
    Id = "morning",
    MinuteOfDay = 8 * 60,
    ColorArgb = Color.FromArgb(255, 214, 102).ToArgb(),
    Brightness = 40
};
var evening = new LightingScheduleEntry
{
    Id = "evening",
    MinuteOfDay = (18 * 60) + 30,
    ColorArgb = Color.FromArgb(102, 51, 153).ToArgb(),
    Brightness = 70
};
var disabled = new LightingScheduleEntry
{
    Id = "disabled",
    Enabled = false,
    MinuteOfDay = 12 * 60
};
var schedules = new[] { morning, disabled, evening };

AssertActive(schedules, new DateTime(2026, 7, 25, 7, 0, 0), "evening", new DateOnly(2026, 7, 24));
AssertActive(schedules, new DateTime(2026, 7, 25, 12, 0, 0), "morning", new DateOnly(2026, 7, 25));
AssertActive(schedules, new DateTime(2026, 7, 25, 20, 0, 0), "evening", new DateOnly(2026, 7, 25));

if (LightingScheduleLogic.SelectActive([disabled], DateTime.Now) is not null)
    throw new InvalidOperationException("Disabled schedule was selected.");

var beforeDue = LightingScheduleLogic.SelectActive(
    [evening],
    new DateTime(2026, 7, 25, 18, 0, 0));
var afterDue = LightingScheduleLogic.SelectActive(
    [evening],
    new DateTime(2026, 7, 25, 19, 0, 0));
if (beforeDue?.OccurrenceKey == afterDue?.OccurrenceKey)
    throw new InvalidOperationException("A new daily occurrence was not detected.");

Console.WriteLine("Scheduler logic passed: wraparound, ordering, disabled entries, and next-day occurrence.");
return;

static void AssertActive(
    IEnumerable<LightingScheduleEntry> schedules,
    DateTime localNow,
    string expectedId,
    DateOnly expectedDate)
{
    var active = LightingScheduleLogic.SelectActive(schedules, localNow)
        ?? throw new InvalidOperationException("Expected an active schedule.");
    if (active.Entry.Id != expectedId || active.OccurrenceDate != expectedDate)
        throw new InvalidOperationException(
            $"Expected {expectedId} on {expectedDate}, got {active.Entry.Id} on {active.OccurrenceDate}.");
}
