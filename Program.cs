using System.IO.Pipes;

namespace RazerLightingSwitch;

internal static class Program
{
    internal const string MutexName = "Local\\Amir.RazerLightingSwitch.Host";
    internal const string PipeName = "Amir.RazerLightingSwitch.Commands";

    [STAThread]
    private static void Main(string[] args)
    {
        AppPaths.EnsureCreated();
        var command = ParseCommand(args);

        using var mutex = new Mutex(true, MutexName, out var ownsMutex);
        if (!ownsMutex)
        {
            SendToHostAsync(command ?? "show").GetAwaiter().GetResult();
            return;
        }

        ApplicationConfiguration.Initialize();
        using var lifetime = new CancellationTokenSource();
        var settings = AppSettings.Load();
        if (command is "logo-on" or "logo-off")
        {
            settings.LogoFollowsLighting = command == "logo-on";
            settings.Save();
        }
        using var lighting = new RazerHidClient(AppPaths.Log);
        ActiveLightingSchedule? initialSchedule = null;
        var initialApplied = false;
        if (command is not "black" and not "white" &&
            (command is null || !command.StartsWith("rgb:", StringComparison.OrdinalIgnoreCase)))
        {
            initialSchedule = LightingScheduleLogic.SelectActive(
                settings.GetSchedulesSnapshot(),
                DateTime.Now);
        }

        if (initialSchedule is not null)
        {
            var entry = initialSchedule.Entry;
            initialApplied = lighting.ApplyColorAsync(
                    entry.Color,
                    entry.Brightness,
                    $"schedule {entry.TimeText}",
                    settings,
                    lifetime.Token)
                .GetAwaiter()
                .GetResult();
            if (initialApplied)
            {
                settings.LastMode = "rgb";
                settings.ColorArgb = entry.ColorArgb;
                settings.Brightness = entry.Brightness;
                settings.Save();
                AppPaths.Log(
                    $"Daily schedule restored at startup: {entry.TimeText} {entry.ColorText} {entry.Brightness}%");
            }
        }

        if (!initialApplied)
        {
            var initialCommand = command is "black" or "white" ? command : settings.LastMode;
            lighting.ApplyCommandAsync(initialCommand, settings, lifetime.Token).GetAwaiter().GetResult();
        }

        using var context = new TrayAppContext(
            lighting,
            settings,
            lifetime,
            initialApplied ? initialSchedule?.OccurrenceKey : null);
        var enforcement = lighting.RunEnforcementAsync(lifetime.Token);
        var pipe = RunPipeServerAsync(context, lifetime.Token);

        if (command is null or "show") context.ShowPickerSoon();
        else if (command is "show-schedule-light") context.ShowScheduleSoon(true);
        else if (command is "show-schedule-dark") context.ShowScheduleSoon(false);
        Application.Run(context);

        lifetime.Cancel();
        IgnoreCancellation(enforcement).GetAwaiter().GetResult();
        IgnoreCancellation(pipe).GetAwaiter().GetResult();
    }

    private static string? ParseCommand(string[] args)
    {
        foreach (var raw in args)
        {
            var arg = raw.TrimStart('-').ToLowerInvariant();
            if (arg is "black" or "white" or "show" or "startup" or "show-light" or "show-dark" or
                "show-schedule-light" or "show-schedule-dark" or "logo-on" or "logo-off" or
                "startup-on" or "startup-off" or "exit" || arg.StartsWith("rgb:"))
                return arg;
        }
        return null;
    }

    private static async Task<bool> SendToHostAsync(string command)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.Asynchronous);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await pipe.ConnectAsync(timeout.Token);
            await using var writer = new StreamWriter(pipe) { AutoFlush = true };
            await writer.WriteLineAsync(command);
            AppPaths.Log($"Sent {command} to host");
            return true;
        }
        catch (Exception ex)
        {
            AppPaths.Log($"Pipe send failed: {ex.Message}");
            return false;
        }
    }

    private static async Task RunPipeServerAsync(TrayAppContext context, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(
                    PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(token);
                using var reader = new StreamReader(pipe);
                var command = await reader.ReadLineAsync(token);
                if (!string.IsNullOrWhiteSpace(command)) context.HandleExternalCommand(command);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                AppPaths.Log($"Pipe server recovered after error: {ex.Message}");
                await Task.Delay(250, token);
            }
        }
    }

    private static async Task IgnoreCancellation(Task task)
    {
        try { await task; } catch (OperationCanceledException) { }
    }
}
