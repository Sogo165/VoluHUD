# Builds dist\VoluHUD.exe (single-file launcher with the helper script embedded).
# Requirements: Windows 10/11 with .NET Framework 4.x (csc.exe is part of Windows), PowerShell 5.1.
# Usage:  powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 [-NoIcon]
param([switch]$NoIcon)
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'src'
$dist = Join-Path $root 'dist'
$helperScript = Join-Path $src 'VoluHUD.ps1'
$launcher = Join-Path $src 'Launcher.cs'
$icon = Join-Path $src 'icon.ico'

# 1) syntax check of the PowerShell helper
$errs = $null; $toks = $null
[System.Management.Automation.Language.Parser]::ParseFile($helperScript, [ref]$toks, [ref]$errs) | Out-Null
if ($errs.Count -gt 0) {
    $errs | Select-Object -First 5 | ForEach-Object { Write-Host $_.Message }
    throw "PowerShell parse errors: $($errs.Count)"
}

# 2) locate the C# compiler shipped with Windows
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'csc.exe (.NET Framework 4.x) not found' }

New-Item -ItemType Directory -Force -Path $dist | Out-Null
$out = Join-Path $dist 'VoluHUD.exe'
if (Test-Path $out) { Remove-Item $out -Force }

$cscArgs = @('/nologo', '/target:winexe', '/optimize+', '/platform:anycpu', '/r:System.Management.dll')
if ((Test-Path $icon) -and -not $NoIcon) { $cscArgs += "/win32icon:$icon" }
$cscArgs += "/out:$out"
$cscArgs += "/resource:$helperScript,VoluHUD.ps1"
$cscArgs += $launcher

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "csc failed with exit code $LASTEXITCODE" }

$item = Get-Item $out
$hash = (Get-FileHash $out -Algorithm SHA256).Hash
Write-Output ("built {0} ({1:N0} bytes)" -f $item.FullName, $item.Length)
Write-Output ("sha256 {0}" -f $hash)
