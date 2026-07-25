param(
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$publish = Join-Path $repo 'publish'
$installedExe = Join-Path $publish 'RazorLightweightKeyboardLightingControl.exe'

Get-CimInstance Win32_Process -Filter "Name='RazorLightweightKeyboardLightingControl.exe'" |
    Where-Object { $_.ExecutablePath -eq $installedExe } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
Start-Sleep -Milliseconds 400
$oldExe = Join-Path $publish 'RazerLightingSwitch.exe'
if (Test-Path -LiteralPath $oldExe) { Remove-Item -LiteralPath $oldExe -Force }

& dotnet publish (Join-Path $repo 'RazerLightingSwitch.csproj') -c $Configuration -o $publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'install.ps1') -PublishDirectory $publish
if ($LASTEXITCODE -ne 0) { throw "install failed with exit code $LASTEXITCODE" }

Write-Output 'Build install complete'
