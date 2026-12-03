param(
    [string]$PublishDirectory = "$PSScriptRoot\..\publish",
    [switch]$IncludeRuntimeTransition
)

$ErrorActionPreference = 'Stop'
$exe = [IO.Path]::GetFullPath((Join-Path $PublishDirectory 'RazorLightweightKeyboardLightingControl.exe'))
$dataDirectory = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Amir\RazerLightingSwitch'
$settingsPath = Join-Path $dataDirectory 'settings.json'
$logPath = Join-Path $dataDirectory 'controller.log'
if (-not (Test-Path -LiteralPath $exe)) { throw "Missing installed app: $exe" }

$hadSettings = Test-Path -LiteralPath $settingsPath
$originalSettingsBytes = if ($hadSettings) { [IO.File]::ReadAllBytes($settingsPath) } else { $null }
$original = if ($hadSettings) { [System.Text.Encoding]::UTF8.GetString($originalSettingsBytes) | ConvertFrom-Json } else { $null }
$startWithWindows = if ($null -ne $original) { [bool]$original.StartWithWindows } else { $true }
$minuteOfDay = ([DateTime]::Now.Hour * 60) + [DateTime]::Now.Minute
$timeText = '{0:00}:{1:00}' -f [Math]::Floor($minuteOfDay / 60), ($minuteOfDay % 60)
$nextMinuteOfDay = ($minuteOfDay + 1) % (24 * 60)
$nextTimeText = '{0:00}:{1:00}' -f [Math]::Floor($nextMinuteOfDay / 60), ($nextMinuteOfDay % 60)
Add-Type -AssemblyName System.Drawing
$testColor = [Drawing.Color]::FromArgb(51, 102, 153)
$nextTestColor = [Drawing.Color]::FromArgb(102, 51, 153)

try {
    Get-CimInstance Win32_Process -Filter "Name='RazorLightweightKeyboardLightingControl.exe'" |
        Where-Object { $_.ExecutablePath -eq $exe } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
    Start-Sleep -Milliseconds 400

    $schedules = @(
        [ordered]@{
            Id = 'scheduler-startup-test'
            Enabled = $true
            MinuteOfDay = $minuteOfDay
            ColorArgb = $testColor.ToArgb()
            Brightness = 42
        }
    )
    if ($IncludeRuntimeTransition) {
        $schedules += [ordered]@{
            Id = 'scheduler-runtime-test'
            Enabled = $true
            MinuteOfDay = $nextMinuteOfDay
            ColorArgb = $nextTestColor.ToArgb()
            Brightness = 55
        }
    }

    $testSettings = [ordered]@{
        LastMode = 'black'
        ColorArgb = [Drawing.Color]::Black.ToArgb()
        Brightness = 100
        StartWithWindows = $startWithWindows
        Schedules = $schedules
    }
    $testSettings | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $settingsPath -Encoding UTF8
    $logStart = @(Get-Content -LiteralPath $logPath -ErrorAction SilentlyContinue).Count
    Start-Process -FilePath $exe -ArgumentList 'startup' -WindowStyle Hidden

    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        Start-Sleep -Milliseconds 50
        $lines = @(Get-Content -LiteralPath $logPath -ErrorAction SilentlyContinue)
        $newLines = if ($lines.Count -gt $logStart) { $lines[$logStart..($lines.Count - 1)] } else { @() }
    } while (-not ($newLines -match "Applied schedule $([regex]::Escape($timeText)) via Razer HID RGB=21,43,64 brightness=42% status=2 bytes=91 logo=on") -and $timer.Elapsed.TotalSeconds -lt 8)

    if (-not ($newLines -match "Applied schedule $([regex]::Escape($timeText)) via Razer HID RGB=21,43,64 brightness=42% status=2 bytes=91 logo=on")) {
        throw "Scheduled direct-HID state did not apply: $($newLines -join ' | ')"
    }
    if (-not ($newLines -match 'Daily schedule restored at startup')) {
        throw 'Startup did not report schedule restoration.'
    }

    $saved = Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json
    if ($saved.LastMode -ne 'rgb' -or $saved.ColorArgb -ne $testColor.ToArgb() -or
        $saved.Brightness -ne 42 -or $saved.Schedules.Count -ne $schedules.Count) {
        throw "Scheduled state persistence failed: $($saved | ConvertTo-Json -Compress -Depth 5)"
    }

    $runtimeTransition = $false
    if ($IncludeRuntimeTransition) {
        $runtimeTimer = [Diagnostics.Stopwatch]::StartNew()
        do {
            Start-Sleep -Milliseconds 100
            $runtimeLines = @(Get-Content -LiteralPath $logPath -ErrorAction SilentlyContinue)
            $runtimeResult = if ($runtimeLines.Count -gt $logStart) {
                $runtimeLines[$logStart..($runtimeLines.Count - 1)]
            } else {
                @()
            }
        } while (-not ($runtimeResult -match "Applied schedule $([regex]::Escape($nextTimeText)) via Razer HID RGB=56,28,84 brightness=55% status=2 bytes=91 logo=on") -and $runtimeTimer.Elapsed.TotalSeconds -lt 75)

        if (-not ($runtimeResult -match "Applied schedule $([regex]::Escape($nextTimeText)) via Razer HID RGB=56,28,84 brightness=55% status=2 bytes=91 logo=on")) {
            throw "Running controller did not apply the next daily occurrence: $($runtimeResult -join ' | ')"
        }
        $runtimeTransition = $true
    }
    $runtimeTime = if ($runtimeTransition) { $nextTimeText } else { $null }

    [pscustomobject]@{
        ScheduleTime = $timeText
        AppliedColor = '#336699'
        AppliedBrightness = 42
        HidStatus = 2
        HidBytes = 91
        StartupRestore = $true
        RuntimeTransition = $runtimeTransition
        RuntimeTime = $runtimeTime
    } | ConvertTo-Json -Compress
}
finally {
    Get-CimInstance Win32_Process -Filter "Name='RazorLightweightKeyboardLightingControl.exe'" |
        Where-Object { $_.ExecutablePath -eq $exe } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
    Start-Sleep -Milliseconds 300
    if ($hadSettings) {
        [IO.File]::WriteAllBytes($settingsPath, $originalSettingsBytes)
    } elseif (Test-Path -LiteralPath $settingsPath) {
        Remove-Item -LiteralPath $settingsPath -Force
    }
    Start-Process -FilePath $exe -ArgumentList 'startup' -WindowStyle Hidden
}
