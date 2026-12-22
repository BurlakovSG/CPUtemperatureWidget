[CmdletBinding()]
param(
    [switch]$KeepCertificate,
    [switch]$RemoveLogs
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$cer = Join-Path $dist 'CPUtemperatureWidget.cer'
$serviceRoot = Join-Path (Split-Path -Parent $root) 'Service'
$serviceUninstaller = Join-Path $serviceRoot 'scripts\uninstall-service.ps1'
if (-not (Test-Path -LiteralPath $serviceUninstaller)) {
    throw "Service uninstaller script not found: $serviceUninstaller"
}

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this script from an elevated PowerShell window (Run as administrator).'
}

Get-Process -Name 'CPUtemperature.WidgetProvider' -ErrorAction SilentlyContinue |
    ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }
Get-AppxPackage -Name 'CPUtemperatureWidget' -ErrorAction SilentlyContinue | Remove-AppxPackage -ErrorAction SilentlyContinue

& $serviceUninstaller -RemoveLogs:$RemoveLogs

if (-not $KeepCertificate) {
    $thumbprint = $null
    if (Test-Path -LiteralPath $cer) {
        $certificate = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($cer)
        $thumbprint = $certificate.Thumbprint
    }

    $trusted = Get-ChildItem 'Cert:\LocalMachine\TrustedPeople' -ErrorAction SilentlyContinue |
        Where-Object { $_.Subject -like '*CN=CPUTemperatureWidget*' -or ($thumbprint -and $_.Thumbprint -eq $thumbprint) }
    $trusted | Remove-Item -Force -ErrorAction SilentlyContinue

    Get-ChildItem 'Cert:\CurrentUser\My' -ErrorAction SilentlyContinue |
        Where-Object { $_.Subject -like '*CN=CPUTemperatureWidget*' } |
        Remove-Item -Force -ErrorAction SilentlyContinue
}

if ($RemoveLogs) {
    Remove-Item -LiteralPath (Join-Path $env:LOCALAPPDATA 'CPUTemperatureWidget') -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host 'Uninstalled CPUtemperature widget package and hardware monitor service.'
