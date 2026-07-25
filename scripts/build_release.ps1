param(
    [string]$Version = '1.4.0'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$publish = Join-Path $repo 'publish'
$release = Join-Path $repo 'release'

$installedExe = Join-Path $publish 'RazorLightweightKeyboardLightingControl.exe'
$running = Get-CimInstance Win32_Process -Filter "Name='RazorLightweightKeyboardLightingControl.exe'" |
    Where-Object { $_.ExecutablePath -eq $installedExe }
$running | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
if ($running) {
    Get-Process -Id $running.ProcessId -ErrorAction SilentlyContinue |
        Wait-Process -Timeout 5 -ErrorAction SilentlyContinue
}

& dotnet publish (Join-Path $repo 'RazerLightingSwitch.csproj') -c Release -o $publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

New-Item -ItemType Directory -Force -Path $release | Out-Null
$source = Join-Path $publish 'RazorLightweightKeyboardLightingControl.exe'
$asset = Join-Path $release "Razor-Lightweight-Keyboard-Lighting-Control-v$Version-win-x64.exe"
Copy-Item -LiteralPath $source -Destination $asset -Force

$packageName = "Razor-Lightweight-Keyboard-Lighting-Control-v$Version-win-x64"
$packageRoot = Join-Path $release $packageName
$packagePublish = Join-Path $packageRoot 'publish'
$package = Join-Path $release "$packageName.zip"
if (Test-Path -LiteralPath $packageRoot) { Remove-Item -LiteralPath $packageRoot -Recurse -Force }
if (Test-Path -LiteralPath $package) { Remove-Item -LiteralPath $package -Force }
New-Item -ItemType Directory -Force -Path $packagePublish | Out-Null
Copy-Item -LiteralPath $source -Destination $packagePublish -Force
Copy-Item -LiteralPath (Join-Path $publish 'assets') -Destination $packagePublish -Recurse -Force
Copy-Item -LiteralPath (Join-Path $repo 'install.ps1') -Destination (Join-Path $packageRoot 'Install.ps1') -Force
Copy-Item -LiteralPath (Join-Path $repo 'INSTALL.txt') -Destination $packageRoot -Force
Copy-Item -LiteralPath (Join-Path $repo 'README.md') -Destination $packageRoot -Force
Compress-Archive -Path (Join-Path $packageRoot '*') -DestinationPath $package -CompressionLevel Optimal
Remove-Item -LiteralPath $packageRoot -Recurse -Force

& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'install.ps1') -PublishDirectory $publish
if ($LASTEXITCODE -ne 0) { throw "install failed with exit code $LASTEXITCODE" }

$assetHash = Get-FileHash -LiteralPath $asset -Algorithm SHA256
$packageHash = Get-FileHash -LiteralPath $package -Algorithm SHA256
[pscustomobject]@{
    Version = $Version
    PortableAsset = $asset
    PortableSize = (Get-Item -LiteralPath $asset).Length
    PortableSHA256 = $assetHash.Hash
    InstallerPackage = $package
    InstallerSize = (Get-Item -LiteralPath $package).Length
    InstallerSHA256 = $packageHash.Hash
} | ConvertTo-Json -Compress
