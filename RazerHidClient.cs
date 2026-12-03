using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace RazerLightingSwitch;

internal sealed class RazerHidClient : IDisposable
{
    private const ushort VendorId = 0x1532;
    private const ushort ProductId = 0x0276;
    private const byte ReportId = 0;
    private const byte TransactionId = 3;
    private const byte LogoLedId = 0x04;
    private const int ReportBodyLength = 90;
    private static readonly TimeSpan HealthyEnforcementDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan FailedEnforcementDelay = TimeSpan.FromSeconds(5);
    private readonly Action<string> _log;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private LightingState? _desiredLightingState;
    private string? _lastDevicePath;
    private bool _loggedCurrentEnforcement;
    private DateTimeOffset _lastEnforcementFailureLog;

    internal RazerHidClient(Action<string> log) => _log = log;

    internal Task<bool> ApplyCommandAsync(string command, AppSettings settings, CancellationToken token)
    {
        var color = command switch
        {
            "black" => Color.Black,
            "white" => Color.White,
            _ => settings.BaseColor
        };
        var brightness = command is "black" or "white" ? 100 : settings.Brightness;
        var label = command is "black" or "white" ? command : "rgb";
        return ApplyColorAsync(color, brightness, label, settings, token);
    }

    internal Task<bool> ApplyColorAsync(
        Color color,
        int brightness,
        string label,
        AppSettings settings,
        CancellationToken token)
    {
        brightness = Math.Clamp(brightness, 0, 100);
        var logoOn = settings.LogoFollowsLighting &&
                     brightness > 0 &&
                     (color.R | color.G | color.B) != 0;
        var state = new LightingState(color, brightness, label, logoOn);
        _desiredLightingState = state;
        _loggedCurrentEnforcement = false;
        return ApplyLightingStateAsync(state, false, token);
    }

    internal async Task RunEnforcementAsync(CancellationToken token)
    {
        var lastApplySucceeded = true;
        while (!token.IsCancellationRequested)
        {
            await Task.Delay(lastApplySucceeded ? HealthyEnforcementDelay : FailedEnforcementDelay, token);
            var state = _desiredLightingState;
            if (state is null) continue;
            lastApplySucceeded = await ApplyLightingStateAsync(state, true, token);
        }
    }

    private async Task<bool> ApplyLightingStateAsync(
        LightingState state,
        bool isEnforcement,
        CancellationToken token)
    {
        await _writeLock.WaitAsync(token);
        try
        {
            var result = await Task.Run(() => ApplyLightingState(state), token);
            if (result.Success)
            {
                _lastDevicePath = result.DevicePath;
                if (!isEnforcement || !_loggedCurrentEnforcement)
                {
                    var logoText = result.LogoError is null
                        ? $"logo={(result.LogoState == 1 ? "on" : "off")}"
                        : "logo=failed";
                    _log(
                        $"{(isEnforcement ? "Enforced" : "Applied")} {state.Label} via Razer HID " +
                        $"RGB={result.Red},{result.Green},{result.Blue} brightness={state.Brightness}% " +
                        $"status={result.Status} bytes={result.BytesWritten} {logoText}");
                    if (result.LogoError is not null)
                        _log($"Apply logo {(state.LogoOn ? "on" : "off")} failed: {result.LogoError}");
                    if (isEnforcement) _loggedCurrentEnforcement = true;
                }
                return true;
            }

            if (!isEnforcement || DateTimeOffset.Now - _lastEnforcementFailureLog >= TimeSpan.FromMinutes(1))
            {
                _log($"Apply {state.Label} via Razer HID failed: {result.Error}");
                if (isEnforcement) _lastEnforcementFailureLog = DateTimeOffset.Now;
            }
            return false;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log($"Apply {state.Label} via Razer HID failed: {ex.Message}");
            return false;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private HidApplyResult ApplyLightingState(LightingState state)
    {
        var factor = state.Brightness / 100d;
        var red = (byte)Math.Round(state.Color.R * factor);
        var green = (byte)Math.Round(state.Color.G * factor);
        var blue = (byte)Math.Round(state.Color.B * factor);
        var report = BuildStaticEffectReport(red, green, blue);
        var candidates = HidNative
            .EnumerateDevicePaths()
            .Where(IsTargetPath)
            .OrderByDescending(path => string.Equals(path, _lastDevicePath, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (candidates.Length == 0)
            return HidApplyResult.Failed("Razer Blade HID interface MI_02 was not found");

        var errors = new List<string>();
        HidApplyResult? applied = null;
        foreach (var path in candidates)
        {
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                var result = TrySendKeyboard(path, report, red, green, blue);
                if (result.Success)
                {
                    applied = result;
                    break;
                }
                errors.Add($"{ShortPath(path)} attempt {attempt}: {result.Error}");
                Thread.Sleep(10);
            }
            if (applied is not null) break;
        }

        if (applied is null)
            return HidApplyResult.Failed(string.Join(" | ", errors));

        var logo = ApplyLogoState(candidates, state.LogoOn);
        return applied with
        {
            LogoOn = state.LogoOn,
            LogoState = logo.State,
            LogoError = logo.Error
        };
    }

    private static LogoApplyResult ApplyLogoState(IEnumerable<string> candidates, bool on)
    {
        var report = BuildLogoStateReport(on);
        var errors = new List<string>();
        foreach (var path in candidates)
        {
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                var result = TrySendLogo(path, report, on);
                if (result.Success) return result;
                errors.Add($"{ShortPath(path)} attempt {attempt}: {result.Error}");
                Thread.Sleep(10);
            }
        }

        return LogoApplyResult.Failed(string.Join(" | ", errors));
    }

    private static HidApplyResult TrySendKeyboard(
        string path,
        byte[] report,
        byte red,
        byte green,
        byte blue)
    {
        var sent = SendFeatureReport(path, report, expectedCommand: 10);
        if (!sent.Success)
            return HidApplyResult.Failed(sent.Error!);
        return new HidApplyResult(
            true, path, report.Length, sent.Response![1], red, green, blue, false, null, null, null);
    }

    private static LogoApplyResult TrySendLogo(string path, byte[] report, bool on)
    {
        var sent = SendFeatureReport(path, report, expectedCommand: 0);
        if (!sent.Success)
            return LogoApplyResult.Failed(sent.Error!);

        var actual = sent.Response![11];
        var expected = on ? (byte)1 : (byte)0;
        if (actual != expected)
            return LogoApplyResult.Failed($"device reported logo state {actual} expected {expected}");
        return new LogoApplyResult(true, actual, null);
    }

    private static HidReportResult SendFeatureReport(string path, byte[] report, byte expectedCommand)
    {
        using var handle = HidNative.CreateFile(
            path,
            0,
            HidNative.FileShareRead | HidNative.FileShareWrite,
            IntPtr.Zero,
            HidNative.OpenExisting,
            0,
            IntPtr.Zero);
        if (handle.IsInvalid)
            return HidReportResult.Failed(new Win32Exception(Marshal.GetLastWin32Error()).Message);

        var attributes = new HidNative.HiddAttributes { Size = Marshal.SizeOf<HidNative.HiddAttributes>() };
        if (!HidNative.HidD_GetAttributes(handle, ref attributes))
            return HidReportResult.Failed($"HidD_GetAttributes failed: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
        if (attributes.VendorId != VendorId || attributes.ProductId != ProductId)
            return HidReportResult.Failed($"wrong HID identity {attributes.VendorId:X4}:{attributes.ProductId:X4}");

        if (!HidNative.HidD_SetFeature(handle, report, report.Length))
            return HidReportResult.Failed($"HidD_SetFeature failed: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");

        var response = new byte[report.Length];
        for (var readAttempt = 1; readAttempt <= 10; readAttempt++)
        {
            Thread.Sleep(5);
            Array.Clear(response);
            response[0] = ReportId;
            if (!HidNative.HidD_GetFeature(handle, response, response.Length))
                return HidReportResult.Failed($"HidD_GetFeature failed: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
            if (response[1] != 1) break;
        }

        var responseChecksum = (byte)0;
        for (var index = 3; index <= 88; index++) responseChecksum ^= response[index];
        if (response[89] != responseChecksum)
            return HidReportResult.Failed($"invalid response checksum {response[89]} expected {responseChecksum}");
        if (response[1] != 2)
            return HidReportResult.Failed($"device returned status {response[1]}");
        if (response[2] != TransactionId || response[7] != 3 || response[8] != expectedCommand)
            return HidReportResult.Failed(
                $"unexpected response txn={response[2]} class={response[7]} command={response[8]}");

        return new HidReportResult(true, response, null);
    }

    private static byte[] BuildStaticEffectReport(byte red, byte green, byte blue)
    {
        var body = new byte[ReportBodyLength];
        body[0] = 0;
        body[1] = TransactionId;
        body[2] = 0;
        body[3] = 0;
        body[4] = 0;
        body[5] = 4;
        body[6] = 3;
        body[7] = 10;
        body[8] = 6;
        body[9] = red;
        body[10] = green;
        body[11] = blue;

        var checksum = (byte)0;
        for (var index = 2; index <= 87; index++) checksum ^= body[index];
        body[88] = checksum;
        body[89] = 0;

        return [ReportId, .. body];
    }

    private static byte[] BuildLogoStateReport(bool on)
    {
        var body = new byte[ReportBodyLength];
        body[1] = TransactionId;
        body[5] = 3;
        body[6] = 3;
        body[7] = 0;
        body[8] = 0;
        body[9] = LogoLedId;
        body[10] = on ? (byte)1 : (byte)0;

        var checksum = (byte)0;
        for (var index = 2; index <= 87; index++) checksum ^= body[index];
        body[88] = checksum;
        body[89] = 0;

        return [ReportId, .. body];
    }

    private static bool IsTargetPath(string path) =>
        path.Contains("vid_1532&pid_0276&mi_02#", StringComparison.OrdinalIgnoreCase);

    private static string ShortPath(string path)
    {
        var marker = path.IndexOf("#{", StringComparison.Ordinal);
        return marker > 0 ? path[..marker] : path;
    }

    public void Dispose() => _writeLock.Dispose();

    private sealed record LightingState(Color Color, int Brightness, string Label, bool LogoOn);

    private sealed record HidApplyResult(
        bool Success,
        string? DevicePath,
        int BytesWritten,
        byte Status,
        byte Red,
        byte Green,
        byte Blue,
        bool LogoOn,
        byte? LogoState,
        string? LogoError,
        string? Error)
    {
        internal static HidApplyResult Failed(string error) =>
            new(false, null, 0, 0, 0, 0, 0, false, null, null, error);
    }

    private sealed record LogoApplyResult(bool Success, byte? State, string? Error)
    {
        internal static LogoApplyResult Failed(string error) => new(false, null, error);
    }

    private sealed record HidReportResult(bool Success, byte[]? Response, string? Error)
    {
        internal static HidReportResult Failed(string error) => new(false, null, error);
    }

    private static class HidNative
    {
        internal const uint FileShareRead = 0x00000001;
        internal const uint FileShareWrite = 0x00000002;
        internal const uint OpenExisting = 3;
        private const uint DigcfPresent = 0x00000002;
        private const uint DigcfDeviceInterface = 0x00000010;
        private const int ErrorNoMoreItems = 259;
        private static readonly IntPtr InvalidHandleValue = new(-1);

        internal static IEnumerable<string> EnumerateDevicePaths()
        {
            HidD_GetHidGuid(out var hidGuid);
            var infoSet = SetupDiGetClassDevs(
                ref hidGuid,
                null,
                IntPtr.Zero,
                DigcfPresent | DigcfDeviceInterface);
            if (infoSet == InvalidHandleValue)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "SetupDiGetClassDevs failed");

            try
            {
                for (uint index = 0; ; index++)
                {
                    var interfaceData = new SpDeviceInterfaceData
                    {
                        Size = Marshal.SizeOf<SpDeviceInterfaceData>()
                    };
                    if (!SetupDiEnumDeviceInterfaces(infoSet, IntPtr.Zero, ref hidGuid, index, ref interfaceData))
                    {
                        var error = Marshal.GetLastWin32Error();
                        if (error == ErrorNoMoreItems) yield break;
                        throw new Win32Exception(error, "SetupDiEnumDeviceInterfaces failed");
                    }

                    SetupDiGetDeviceInterfaceDetail(
                        infoSet,
                        ref interfaceData,
                        IntPtr.Zero,
                        0,
                        out var requiredSize,
                        IntPtr.Zero);
                    var detail = Marshal.AllocHGlobal((int)requiredSize);
                    try
                    {
                        Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(
                                infoSet,
                                ref interfaceData,
                                detail,
                                requiredSize,
                                out _,
                                IntPtr.Zero))
                            throw new Win32Exception(
                                Marshal.GetLastWin32Error(),
                                "SetupDiGetDeviceInterfaceDetail failed");

                        var path = Marshal.PtrToStringUni(IntPtr.Add(detail, 4));
                        if (!string.IsNullOrWhiteSpace(path)) yield return path;
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detail);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(infoSet);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct HiddAttributes
        {
            internal int Size;
            internal ushort VendorId;
            internal ushort ProductId;
            internal ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SpDeviceInterfaceData
        {
            internal int Size;
            internal Guid InterfaceClassGuid;
            internal int Flags;
            internal IntPtr Reserved;
        }

        [DllImport("hid.dll")]
        private static extern void HidD_GetHidGuid(out Guid hidGuid);

        [DllImport("hid.dll", SetLastError = true)]
        internal static extern bool HidD_GetAttributes(
            SafeFileHandle hidDeviceObject,
            ref HiddAttributes attributes);

        [DllImport("hid.dll", SetLastError = true)]
        internal static extern bool HidD_SetFeature(
            SafeFileHandle hidDeviceObject,
            byte[] reportBuffer,
            int reportBufferLength);

        [DllImport("hid.dll", SetLastError = true)]
        internal static extern bool HidD_GetFeature(
            SafeFileHandle hidDeviceObject,
            byte[] reportBuffer,
            int reportBufferLength);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern SafeFileHandle CreateFile(
            string fileName,
            uint desiredAccess,
            uint shareMode,
            IntPtr securityAttributes,
            uint creationDisposition,
            uint flagsAndAttributes,
            IntPtr templateFile);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(
            ref Guid classGuid,
            string? enumerator,
            IntPtr hwndParent,
            uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(
            IntPtr deviceInfoSet,
            IntPtr deviceInfoData,
            ref Guid interfaceClassGuid,
            uint memberIndex,
            ref SpDeviceInterfaceData deviceInterfaceData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(
            IntPtr deviceInfoSet,
            ref SpDeviceInterfaceData deviceInterfaceData,
            IntPtr deviceInterfaceDetailData,
            uint deviceInterfaceDetailDataSize,
            out uint requiredSize,
            IntPtr deviceInfoData);

        [DllImport("setupapi.dll")]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);
    }
}
