param(
    [string]$PublishDirectory = "$PSScriptRoot\..\publish"
)

$ErrorActionPreference = 'Stop'
$exe = Join-Path $PublishDirectory 'RazorLightweightKeyboardLightingControl.exe'
$log = Join-Path $env:LOCALAPPDATA 'Amir\RazerLightingSwitch\controller.log'
$settingsPath = Join-Path $env:LOCALAPPDATA 'Amir\RazerLightingSwitch\settings.json'
$desktop = [Environment]::GetFolderPath('Desktop')
$blackShortcut = Join-Path $desktop 'Keyboard Black.lnk'
$whiteShortcut = Join-Path $desktop 'Keyboard White.lnk'

Get-Process -Name 'RazerLightingSwitch','RazorLightweightKeyboardLightingControl' -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
Remove-Item -LiteralPath $log -Force -ErrorAction SilentlyContinue

$hostStart = [Diagnostics.Stopwatch]::StartNew()
Start-Process -FilePath $blackShortcut
while (-not (Test-Path -LiteralPath $log)) {
    if ($hostStart.Elapsed.TotalSeconds -gt 12) { throw 'Controller did not create its log within 12 seconds' }
    Start-Sleep -Milliseconds 50
}
while ((Get-Content -LiteralPath $log -Raw) -notmatch 'Applied black') {
    if ($hostStart.Elapsed.TotalSeconds -gt 12) { throw 'Black state did not apply within 12 seconds' }
    Start-Sleep -Milliseconds 50
}
$hostStart.Stop()
$hostProcess = Get-Process -Name 'RazorLightweightKeyboardLightingControl' | Select-Object -First 1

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
} while (-not ($rgbResult -match 'Applied rgb') -and $rgbTimer.Elapsed.TotalSeconds -lt 3)
if (-not ($rgbResult -match 'Applied rgb')) { throw 'RGB setup command did not apply' }
$blackCommandStart = @(Get-Content -LiteralPath $log).Count
Start-Process -FilePath $exe -ArgumentList 'black' -Wait
Start-Sleep -Milliseconds 250
$afterBlack = @(Get-Content -LiteralPath $log)
$blackResult = $afterBlack[$blackCommandStart..($afterBlack.Count - 1)]
if (-not ($blackResult -match 'Applied black')) { throw 'Black preset did not apply' }
if ($blackResult -match 'Applied rgb') { throw 'Black preset was overwritten by a programmatic RGB commit' }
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
    while ((Get-Content -LiteralPath $log).Count -le ($before + 1)) {
        if ($timer.Elapsed.TotalSeconds -gt 3) { throw "$state command was not applied within 3 seconds" }
        Start-Sleep -Milliseconds 20
    }
    $timer.Stop()
    $switchTimes[$state] = [math]::Round($timer.Elapsed.TotalMilliseconds)
}

Start-Sleep -Seconds 6
if ((Get-Content -LiteralPath $log -Raw) -match 'Heartbeat failed') { throw 'Heartbeat failed' }
if (-not (Get-Process -Id $hostProcess.Id -ErrorAction SilentlyContinue)) { throw 'Hidden controller exited unexpectedly' }

$sessionLine = Get-Content -LiteralPath $log |
    Where-Object { $_ -match 'Connected to Chroma session \d+ at http://localhost:\d+/chromasdk' } |
    Select-Object -Last 1
if ($sessionLine -notmatch '(http://localhost:\d+/chromasdk)') { throw 'Current Chroma session URI was not logged' }
$sessionUri = $Matches[1]
$reconnectStart = @(Get-Content -LiteralPath $log).Count
$deleteResult = Invoke-RestMethod -Method Delete -Uri $sessionUri
if ($deleteResult.result -ne 0) { throw "Chroma session invalidation failed: $($deleteResult | ConvertTo-Json -Compress)" }

$reconnectTimer = [Diagnostics.Stopwatch]::StartNew()
do {
    Start-Sleep -Milliseconds 100
    $reconnectLines = @(Get-Content -LiteralPath $log)
    $newReconnectLines = if ($reconnectLines.Count -gt $reconnectStart) {
        $reconnectLines[$reconnectStart..($reconnectLines.Count - 1)]
    } else {
        @()
    }
} while (-not ($newReconnectLines -match 'Chroma session restored on attempt 1') -and $reconnectTimer.Elapsed.TotalSeconds -lt 15)
if (-not ($newReconnectLines -match 'Chroma session restored on attempt 1')) {
    throw 'Controller did not restore the invalidated Chroma session on its first retry'
}

$recoveredBlackStart = @(Get-Content -LiteralPath $log).Count
Start-Process -FilePath $exe -ArgumentList 'black' -Wait
$recoveredBlackTimer = [Diagnostics.Stopwatch]::StartNew()
do {
    Start-Sleep -Milliseconds 20
    $recoveredBlackLines = @(Get-Content -LiteralPath $log)
    $newRecoveredBlackLines = if ($recoveredBlackLines.Count -gt $recoveredBlackStart) {
        $recoveredBlackLines[$recoveredBlackStart..($recoveredBlackLines.Count - 1)]
    } else {
        @()
    }
} while (-not ($newRecoveredBlackLines -match 'Applied black') -and $recoveredBlackTimer.Elapsed.TotalSeconds -lt 3)
if (-not ($newRecoveredBlackLines -match 'Applied black')) { throw 'Command pipe did not apply Black after session recovery' }
if (-not (Get-Process -Id $hostProcess.Id -ErrorAction SilentlyContinue)) { throw 'Controller process changed during session recovery' }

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
    ChromaSuccessCount = ([regex]::Matches((Get-Content -LiteralPath $log -Raw), 'Applied (black|white)')).Count
    HeartbeatHealthy = $true
    SessionRecovery = 'first-attempt'
    PipeHealthyAfterRecovery = $true
    FinalState = 'black 100%'
} | ConvertTo-Json -Compress
$shortcutResults | Format-Table -AutoSize
Get-Content -LiteralPath $log
