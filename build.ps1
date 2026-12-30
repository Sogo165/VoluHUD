# Builds dist\VoluHUD.exe - a single self-contained .NET Framework 4.x WinExe (no PowerShell child, no embedded script).
# Requirements: Windows 10/11 with .NET Framework 4.x (csc.exe is part of Windows), PowerShell 5.1.
# Usage:  powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 [-NoIcon] [-Out path]
param([switch]$NoIcon, [string]$Out = '')
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'src'
$dist = Join-Path $root 'dist'
$icon = Join-Path $src 'icon.ico'

# 1) locate the C# compiler shipped with Windows
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'csc.exe (.NET Framework 4.x) not found' }

# 2) WinRT projections for SMTC (GlobalSystemMediaTransportControlsSessionManager) come from the winmd files
#    that ship with Windows 10/11; async operations are polled explicitly, so System.Runtime.WindowsRuntime is not needed.
$meta = Join-Path $env:WINDIR 'System32\WinMetadata'
foreach ($w in @('Windows.Foundation.winmd', 'Windows.Media.winmd', 'Windows.Storage.winmd')) {
    if (-not (Test-Path (Join-Path $meta $w))) { throw "missing $meta\$w (Windows 10/11 required)" }
}

$files = @(Get-ChildItem -Path $src -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
if ($files.Count -eq 0) { throw 'no C# sources in src' }

New-Item -ItemType Directory -Force -Path $dist | Out-Null
if (-not $Out) { $Out = Join-Path $dist 'VoluHUD.exe' }
if (Test-Path $Out) { Remove-Item $Out -Force }

$sysRuntime = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.Runtime.dll'
if (-not (Test-Path $sysRuntime)) { $sysRuntime = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\System.Runtime.dll' }

$cscArgs = @('/nologo', '/target:winexe', '/optimize+', '/platform:anycpu', '/codepage:65001',
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:Microsoft.CSharp.dll')
$cscArgs += "/r:$sysRuntime"
foreach ($w in @('Windows.Foundation.winmd', 'Windows.Media.winmd', 'Windows.Storage.winmd')) { $cscArgs += "/r:$(Join-Path $meta $w)" }
if ((Test-Path $icon) -and -not $NoIcon) { $cscArgs += "/win32icon:$icon" }
$cscArgs += "/out:$Out"
$cscArgs += $files

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "csc failed with exit code $LASTEXITCODE" }

if (Test-Path $Out) {
    $item = Get-Item $Out
    $hash = (Get-FileHash $Out -Algorithm SHA256).Hash
    Write-Output ("built {0} ({1:N0} bytes)" -f $item.FullName, $item.Length)
    Write-Output ("sha256 {0}" -f $hash)
}
