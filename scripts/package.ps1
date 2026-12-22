[CmdletBinding()]
param(
    [string]$Configuration = 'Release',

    [string]$Runtime = 'win-x64',

    [switch]$SkipCertificate
)

$ErrorActionPreference = 'Stop'
$env:WINAPP_CLI_TELEMETRY_OPTOUT = '1'

$root = Split-Path -Parent $PSScriptRoot
$serviceRoot = Join-Path (Split-Path -Parent $root) 'Service'
$dist = Join-Path $root 'dist'
$artifacts = Join-Path $root 'artifacts'
$layout = Join-Path $artifacts 'widget-layout'
$providerProject = Join-Path $root 'src\CPUtemperature.WidgetProvider\CPUtemperature.WidgetProvider.csproj'
$servicePublishScript = Join-Path $serviceRoot 'scripts\publish.ps1'

New-Item -ItemType Directory -Path $dist, $artifacts -Force | Out-Null
if (Test-Path -LiteralPath $layout) {
    Remove-Item -LiteralPath $layout -Recurse -Force
}

Write-Host 'Publishing widget provider...'
& dotnet publish $providerProject -c $Configuration -r $Runtime --self-contained false --nologo -o $layout
if ($LASTEXITCODE -ne 0) {
    throw "Widget provider publish failed with exit code $LASTEXITCODE"
}

Write-Host 'Publishing hardware monitor service...'
& $servicePublishScript -Configuration $Configuration -Runtime $Runtime
$serviceExe = Join-Path $serviceRoot 'dist\HardwareMonitorService.exe'
if (-not (Test-Path -LiteralPath $serviceExe)) {
    throw "Service executable was not produced: $serviceExe"
}
Copy-Item -LiteralPath $serviceExe -Destination (Join-Path $dist 'HardwareMonitorService.exe') -Force

Copy-Item -LiteralPath (Join-Path $root 'packaging\Package.appxmanifest') -Destination (Join-Path $layout 'Package.appxmanifest') -Force
Copy-Item -LiteralPath (Join-Path $root 'packaging\Assets') -Destination (Join-Path $layout 'Assets') -Recurse -Force
Copy-Item -LiteralPath (Join-Path $root 'packaging\ProviderAssets') -Destination (Join-Path $layout 'ProviderAssets') -Recurse -Force
Get-ChildItem -LiteralPath $layout -Recurse -File | Where-Object { $_.Extension -eq '.pdb' } | Remove-Item -Force -ErrorAction SilentlyContinue

$pfx = Join-Path $dist 'CPUtemperatureWidget.pfx'
$cer = Join-Path $dist 'CPUtemperatureWidget.cer'
if (-not (Test-Path -LiteralPath $pfx)) {
    if ($SkipCertificate) {
        throw "Signing certificate not found: $pfx"
    }

    Write-Host 'Generating development signing certificate...'
    & winapp cert generate --manifest (Join-Path $layout 'Package.appxmanifest') --output $pfx --export-cer --if-exists Skip
    if ($LASTEXITCODE -ne 0) {
        throw "Certificate generation failed with exit code $LASTEXITCODE"
    }
}

if (-not (Test-Path -LiteralPath $cer)) {
    $certificate = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($pfx, 'password')
    [System.IO.File]::WriteAllBytes($cer, $certificate.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Cert))
}

$msix = Join-Path $dist 'CPUtemperatureWidget.msix'
if (Test-Path -LiteralPath $msix) {
    Remove-Item -LiteralPath $msix -Force
}

Write-Host 'Packaging MSIX...'
& winapp package $layout --manifest (Join-Path $layout 'Package.appxmanifest') --cert $pfx --cert-password password --output $msix
if ($LASTEXITCODE -ne 0) {
    throw "MSIX packaging failed with exit code $LASTEXITCODE"
}

Write-Host "MSIX:        $msix"
Write-Host "Service:     $(Join-Path $dist 'HardwareMonitorService.exe')"
Write-Host "Certificate: $pfx"
