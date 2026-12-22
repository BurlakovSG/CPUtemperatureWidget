[CmdletBinding()]
param(
    [string]$DistDirectory
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($DistDirectory)) {
    $DistDirectory = Join-Path $root 'dist'
}
$dist = [System.IO.Path]::GetFullPath($DistDirectory)

$msix = Join-Path $dist 'CPUtemperatureWidget.msix'
$cer = Join-Path $dist 'CPUtemperatureWidget.cer'
$serviceExe = Join-Path $dist 'HardwareMonitorService.exe'

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this script from an elevated PowerShell window (Run as administrator).'
}

foreach ($file in @($msix, $cer, $serviceExe)) {
    if (-not (Test-Path -LiteralPath $file)) {
        throw "Missing required file: $file. Run scripts\package.ps1 first."
    }
}

$serviceRoot = Join-Path (Split-Path -Parent $root) 'Service'
$serviceInstaller = Join-Path $serviceRoot 'scripts\install-service.ps1'
if (-not (Test-Path -LiteralPath $serviceInstaller)) {
    throw "Service installer script not found: $serviceInstaller"
}

Write-Host '1/4 Removing previous widget package...'
Get-Process -Name 'CPUtemperature.WidgetProvider' -ErrorAction SilentlyContinue |
    ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }
Get-AppxPackage -Name 'CPUtemperatureWidget' -ErrorAction SilentlyContinue | Remove-AppxPackage -ErrorAction SilentlyContinue

Write-Host '2/4 Installing and starting HardwareMonitorService...'
& $serviceInstaller -ServiceExe $serviceExe

Write-Host '3/4 Trusting development certificate in LocalMachine\TrustedPeople...'
Import-Certificate -FilePath $cer -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' | Out-Null

Write-Host '4/4 Installing MSIX package...'
try {
    Add-AppxPackage -Path $msix -ForceApplicationShutdown
}
catch {
    Write-Host "   First install attempt failed: $($_.Exception.Message)"
    Write-Host '   Enabling sideloading policy and retrying...'
    $unlockKey = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock'
    New-Item -Path $unlockKey -Force | Out-Null
    New-ItemProperty -Path $unlockKey -Name AllowAllTrustedApps -PropertyType DWord -Value 1 -Force | Out-Null
    Add-AppxPackage -Path $msix -ForceApplicationShutdown
}

$package = Get-AppxPackage -Name 'CPUtemperatureWidget' | Select-Object -First 1
if (-not $package) {
    throw 'Package installation did not register CPUtemperatureWidget.'
}
Write-Host "   Installed package: $($package.PackageFullName)"

Write-Host ''
Write-Host 'Installed successfully.'
Write-Host 'Open the Widgets Board with Win+W, click +, find the CPU temperature widget and pin it.'
