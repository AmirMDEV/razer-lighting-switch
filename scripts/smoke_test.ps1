param(
    [string]$PublishDirectory = "$PSScriptRoot\..\publish"
)

$ErrorActionPreference = 'Stop'
$exe = [IO.Path]::GetFullPath((Join-Path $PublishDirectory 'RazorLightweightKeyboardLightingControl.exe'))
$log = Join-Path $env:LOCALAPPDATA 'Amir\RazerLightingSwitch\controller.log'
$settingsPath = Join-Path $env:LOCALAPPDATA 'Amir\RazerLightingSwitch\settings.json'
$desktop = [Environment]::GetFolderPath('Desktop')
$blackShortcut = Join-Path $desktop 'Keyboard Black.lnk'
$whiteShortcut = Join-Path $desktop 'Keyboard White.lnk'

Get-CimInstance Win32_Process -Filter "Name='RazorLightweightKeyboardLightingControl.exe'" |
    Where-Object { $_.ExecutablePath -eq $exe } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
Start-Sleep -Milliseconds 500
$initialLogLines = @(Get-Content -LiteralPath $log -ErrorAction SilentlyContinue).Count

$hostStart = [Diagnostics.Stopwatch]::StartNew()
Start-Process -FilePath $blackShortcut
do {
    Start-Sleep -Milliseconds 50
    $startupLines = @(Get-Content -LiteralPath $log -ErrorAction SilentlyContinue)
    $newStartupLines = if ($startupLines.Count -gt $initialLogLines) {
        $startupLines[$initialLogLines..($startupLines.Count - 1)]
    } else {
        @()
    }
} while (-not ($newStartupLines -match 'Applied black via Razer HID') -and $hostStart.Elapsed.TotalSeconds -lt 12)
if (-not ($newStartupLines -match 'Applied black via Razer HID')) {
    throw 'Direct HID Black state did not apply within 12 seconds'
}
$hostStart.Stop()
$hostProcessInfo = Get-CimInstance Win32_Process -Filter "Name='RazorLightweightKeyboardLightingControl.exe'" |
    Where-Object { $_.ExecutablePath -eq $exe } |
    Select-Object -First 1
if (-not $hostProcessInfo) { throw 'Installed controller process was not found' }
$hostProcess = Get-Process -Id $hostProcessInfo.ProcessId

$rgbCommandStart = @(Get-Content -LiteralPath $log).Count
Start-Process -FilePath $exe -ArgumentList 'rgb:336699:42' -Wait
$rgbTimer = [Diagnostics.Stopwatch]::StartNew()
do {
    Start-Sleep -Milliseconds 20
    $rgbLines = @(Get-Content -LiteralPath $log)
    $rgbResult = if ($rgbLines.Count -gt $rgbCommandStart) {
        $rgbLines[$rgbCommandStart..($rgbLines.Count - 1)]
    } else {
        @()
    }
} while (-not ($rgbResult -match 'Applied rgb via Razer HID RGB=21,43,64 brightness=42% status=2 bytes=91') -and $rgbTimer.Elapsed.TotalSeconds -lt 3)
if (-not ($rgbResult -match 'Applied rgb via Razer HID RGB=21,43,64 brightness=42% status=2 bytes=91')) {
    throw 'Direct HID RGB/brightness command did not apply'
}
$rgbSettings = Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json
Add-Type -AssemblyName System.Drawing
$expectedArgb = [Drawing.Color]::FromArgb(51, 102, 153).ToArgb()
if ($rgbSettings.LastMode -ne 'rgb' -or $rgbSettings.Brightness -ne 42 -or $rgbSettings.ColorArgb -ne $expectedArgb) {
    throw "RGB persistence failed: $($rgbSettings | ConvertTo-Json -Compress)"
}
$blackCommandStart = @(Get-Content -LiteralPath $log).Count
Start-Process -FilePath $exe -ArgumentList 'black' -Wait
$blackTimer = [Diagnostics.Stopwatch]::StartNew()
do {
    Start-Sleep -Milliseconds 20
    $afterBlack = @(Get-Content -LiteralPath $log)
    $blackResult = if ($afterBlack.Count -gt $blackCommandStart) {
        $afterBlack[$blackCommandStart..($afterBlack.Count - 1)]
    } else {
        @()
    }
} while (-not ($blackResult -match 'Applied black via Razer HID') -and $blackTimer.Elapsed.TotalSeconds -lt 3)
if (-not ($blackResult -match 'Applied black via Razer HID RGB=0,0,0 brightness=100% status=2 bytes=91')) {
    throw 'Direct HID Black preset did not apply'
}
if ($blackResult -match 'Applied rgb via Razer HID') {
    throw 'Black preset was overwritten by a programmatic RGB commit'
}
$blackSettings = Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json
if ($blackSettings.LastMode -ne 'black' -or $blackSettings.Brightness -ne 100 -or $blackSettings.ColorArgb -ne -16777216) {
    throw "Black preset persistence failed: $($blackSettings | ConvertTo-Json -Compress)"
}

$switchTimes = @{}
foreach ($state in @('white', 'black', 'white')) {
    $before = (Get-Content -LiteralPath $log).Count
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $shortcutPath = if ($state -eq 'black') { $blackShortcut } else { $whiteShortcut }
    Start-Process -FilePath $shortcutPath
    while (-not ((Get-Content -LiteralPath $log)[$before..((Get-Content -LiteralPath $log).Count - 1)] -match "Applied $state via Razer HID")) {
        if ($timer.Elapsed.TotalSeconds -gt 3) { throw "$state command was not applied within 3 seconds" }
        Start-Sleep -Milliseconds 20
    }
    $timer.Stop()
    $switchTimes[$state] = [math]::Round($timer.Elapsed.TotalMilliseconds)
}

$finalBlackStart = @(Get-Content -LiteralPath $log).Count
Start-Process -FilePath $exe -ArgumentList 'black' -Wait
$finalBlackTimer = [Diagnostics.Stopwatch]::StartNew()
do {
    Start-Sleep -Milliseconds 20
    $finalBlackLines = @(Get-Content -LiteralPath $log)
    $newFinalBlackLines = if ($finalBlackLines.Count -gt $finalBlackStart) {
        $finalBlackLines[$finalBlackStart..($finalBlackLines.Count - 1)]
    } else {
        @()
    }
} while (-not ($newFinalBlackLines -match 'Applied black via Razer HID') -and $finalBlackTimer.Elapsed.TotalSeconds -lt 3)
if (-not ($newFinalBlackLines -match 'Applied black via Razer HID')) {
    throw 'Final Black state did not apply before startup restart test'
}

if (-not (Get-Process -Id $hostProcess.Id -ErrorAction SilentlyContinue)) { throw 'Hidden controller exited unexpectedly' }

$exitStart = @(Get-Content -LiteralPath $log).Count
Start-Process -FilePath $exe -ArgumentList 'exit' -Wait
$exitTimer = [Diagnostics.Stopwatch]::StartNew()
while (Get-Process -Id $hostProcess.Id -ErrorAction SilentlyContinue) {
    if ($exitTimer.Elapsed.TotalSeconds -gt 4) { throw 'Controller did not exit through its command pipe' }
    Start-Sleep -Milliseconds 50
}

$startupStart = @(Get-Content -LiteralPath $log).Count
Start-Process -FilePath $exe -ArgumentList 'startup' -WindowStyle Hidden
$startupTimer = [Diagnostics.Stopwatch]::StartNew()
do {
    Start-Sleep -Milliseconds 50
    $startupLog = @(Get-Content -LiteralPath $log)
    $startupResult = if ($startupLog.Count -gt $startupStart) {
        $startupLog[$startupStart..($startupLog.Count - 1)]
    } else {
        @()
    }
} while (-not ($startupResult -match 'Applied black via Razer HID') -and $startupTimer.Elapsed.TotalSeconds -lt 5)
if (-not ($startupResult -match 'Applied black via Razer HID')) {
    throw 'Startup launch did not restore saved Black state through direct HID'
}
$hostProcessInfo = Get-CimInstance Win32_Process -Filter "Name='RazorLightweightKeyboardLightingControl.exe'" |
    Where-Object { $_.ExecutablePath -eq $exe } |
    Select-Object -First 1
if (-not $hostProcessInfo) { throw 'Startup controller process was not found' }
$hostProcess = Get-Process -Id $hostProcessInfo.ProcessId

$enforcementStart = @(Get-Content -LiteralPath $log).Count
$enforcementTimer = [Diagnostics.Stopwatch]::StartNew()
do {
    Start-Sleep -Milliseconds 100
    $enforcementLog = @(Get-Content -LiteralPath $log)
    $enforcementResult = if ($enforcementLog.Count -gt $enforcementStart) {
        $enforcementLog[$enforcementStart..($enforcementLog.Count - 1)]
    } else {
        @()
    }
} while (-not ($enforcementResult -match 'Enforced black via Razer HID') -and $enforcementTimer.Elapsed.TotalSeconds -lt 35)
if (-not ($enforcementResult -match 'Enforced black via Razer HID')) {
    throw 'Periodic direct HID enforcement did not run within 35 seconds'
}

$shell = New-Object -ComObject WScript.Shell
$shortcutResults = foreach ($name in @('Keyboard Black', 'Keyboard White')) {
    $path = Join-Path $desktop ($name + '.lnk')
    if (-not (Test-Path -LiteralPath $path)) { throw "Missing shortcut: $path" }
    $shortcut = $shell.CreateShortcut($path)
    [pscustomobject]@{
        Name = $name
        TargetExists = Test-Path -LiteralPath $shortcut.TargetPath
        Arguments = $shortcut.Arguments
        IconExists = Test-Path -LiteralPath (($shortcut.IconLocation -split ',')[0].Trim('"'))
    }
}

[pscustomobject]@{
    HostStartMs = [math]::Round($hostStart.Elapsed.TotalMilliseconds)
    LastSwitchMs = $switchTimes['white']
    HostPid = $hostProcess.Id
    HiddenWindow = ($hostProcess.MainWindowHandle -eq 0)
    HidSuccessCount = ([regex]::Matches((Get-Content -LiteralPath $log -Raw), 'Applied (black|white|rgb) via Razer HID')).Count
    HidResponseStatus = 2
    HidReportBytes = 91
    RgbBrightnessPersistence = 'rgb #336699 42%'
    StartupRestore = 'black via direct HID'
    PeriodicEnforcement = 'black via direct HID'
    FinalState = 'black 100%'
} | ConvertTo-Json -Compress
$shortcutResults | Format-Table -AutoSize
Get-Content -LiteralPath $log
