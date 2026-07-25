using System.Net.Http.Json;
using System.Text.Json;

namespace RazerLightingSwitch;

internal sealed class ChromaClient : IDisposable
{
    private static readonly Uri RegistrationUri = new("http://localhost:54235/razer/chromasdk");
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly TimeSpan RuntimeReconnectDelay = TimeSpan.FromSeconds(5);
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private readonly Action<string> _log;
    private readonly SemaphoreSlim _connectionLock = new(1, 1);
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private Uri? _sessionUri;
    private LightingState? _desiredLightingState;

    internal ChromaClient(Action<string> log) => _log = log;

    internal async Task<bool> ConnectAsync(CancellationToken token)
    {
        await _connectionLock.WaitAsync(token);
        try
        {
            var app = new
            {
                title = AppPaths.ProductName,
                description = "Instant keyboard lighting tray utility",
                author = new { name = "Amir Mansaray", contact = "followamir.com" },
                device_supported = new[] { "keyboard" },
                category = "application"
            };
            using var response = await _http.PostAsJsonAsync(RegistrationUri, app, token);
            response.EnsureSuccessStatusCode();
            var registration = await response.Content.ReadFromJsonAsync<Registration>(cancellationToken: token);
            if (registration?.Uri is null) return false;
            _sessionUri = new Uri(registration.Uri.TrimEnd('/'));
            _log($"Connected to Chroma session {registration.SessionId} at {_sessionUri}");
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log($"Chroma registration failed: {ex.Message}");
            return false;
        }
        finally { _connectionLock.Release(); }
    }

    internal Task<bool> ApplyCommandAsync(string command, AppSettings settings, CancellationToken token) =>
        command == "black"
            ? ApplyColorAsync(Color.Black, 100, "black", token)
            : command == "white"
                ? ApplyColorAsync(Color.White, 100, "white", token)
                : ApplyColorAsync(settings.BaseColor, settings.Brightness, "rgb", token);

    internal Task<bool> ApplyColorAsync(Color color, int brightness, string label, CancellationToken token)
    {
        var state = new LightingState(color, Math.Clamp(brightness, 1, 100), label);
        _desiredLightingState = state;
        return ApplyLightingStateAsync(state, token);
    }

    private async Task<bool> ApplyLightingStateAsync(LightingState state, CancellationToken token)
    {
        if (_sessionUri is null) return false;
        var factor = state.Brightness / 100d;
        var r = (int)Math.Round(state.Color.R * factor);
        var g = (int)Math.Round(state.Color.G * factor);
        var b = (int)Math.Round(state.Color.B * factor);
        var bgr = r | (g << 8) | (b << 16);
        var effect = new { effect = "CHROMA_STATIC", param = new { color = bgr } };

        await _writeLock.WaitAsync(token);
        try
        {
            using var response = await _http.PutAsJsonAsync(new Uri(_sessionUri + "/keyboard"), effect, token);
            var body = await response.Content.ReadAsStringAsync(token);
            response.EnsureSuccessStatusCode();
            var result = JsonSerializer.Deserialize<EffectResult>(body, JsonOptions);
            if (result?.Result != 0)
            {
                _log($"Apply {state.Label} failed with Chroma result {result?.Result}: {body}");
                return false;
            }
            _log($"Applied {state.Label}");
            return true;
        }
        catch (Exception ex)
        {
            _log($"Apply {state.Label} failed: {ex.Message}");
            return false;
        }
        finally { _writeLock.Release(); }
    }

    internal async Task RunHeartbeatAsync(CancellationToken token)
    {
        if (_sessionUri is null) return;
        while (!token.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromSeconds(5), token);
            try
            {
                using var response = await _http.PutAsJsonAsync(new Uri(_sessionUri + "/heartbeat"), new { }, token);
                if (response.IsSuccessStatusCode) continue;
                _log($"Heartbeat failed: {(int)response.StatusCode}; reconnecting");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _log($"Heartbeat failed: {ex.Message}; reconnecting");
            }

            _sessionUri = null;
            await ReconnectAndRestoreAsync(token);
        }
    }

    private async Task ReconnectAndRestoreAsync(CancellationToken token)
    {
        for (var attempt = 1; !token.IsCancellationRequested; attempt++)
        {
            if (await ConnectAsync(token))
            {
                var state = _desiredLightingState;
                if (state is null || await ApplyLightingStateAsync(state, token))
                {
                    _log($"Chroma session restored on attempt {attempt}");
                    return;
                }
            }

            _log($"Chroma reconnect attempt {attempt} failed; retrying in {RuntimeReconnectDelay.TotalSeconds:0}s");
            await Task.Delay(RuntimeReconnectDelay, token);
        }
    }

    public void Dispose()
    {
        if (_sessionUri is not null)
        {
            try { _http.DeleteAsync(_sessionUri).GetAwaiter().GetResult(); } catch { }
        }
        _connectionLock.Dispose();
        _writeLock.Dispose();
        _http.Dispose();
    }

    private sealed record LightingState(Color Color, int Brightness, string Label);
    private sealed record Registration(int SessionId, string Uri);
    private sealed record EffectResult(int Result);
}
