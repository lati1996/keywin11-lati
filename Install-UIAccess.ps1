<#
.SYNOPSIS
    Builds, locally code-signs, and installs KeyWin11 Lati into C:\Program Files\KeyWin11Lati
    with uiAccess="true" so the virtual keyboard renders above Windows 11 Start Menu, Search,
    Taskbar, and elevated Administrator windows (official Microsoft UIAccess mechanism).
#>
param(
    [string]$InstallDir = "C:\Program Files\KeyWin11Lati",
    [switch]$NoLaunch
)

$ErrorActionPreference = "Stop"

# Ensure Administrator privileges (required for Program Files and LocalMachine certificate store).
$currentPrincipal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $currentPrincipal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host "Dang yeu cau quyen Administrator de cai dat KeyWin11 Lati (UIAccess)..." -ForegroundColor Yellow
    $argList = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -InstallDir `"$InstallDir`""
    if ($NoLaunch) { $argList += " -NoLaunch" }
    Start-Process powershell.exe -Verb RunAs -ArgumentList $argList
    exit 0
}

$repoRoot = Split-Path -Parent $PSCommandPath
$csproj = Join-Path $repoRoot "src\KeyWin11Lati\KeyWin11Lati.csproj"
$dotnetExe = "C:\Program Files\dotnet\dotnet.exe"
if (-not (Test-Path $dotnetExe)) {
    $dotnetExe = "dotnet"
}

Write-Host "[1/5] Dang dung KeyWin11Lati neu dang chay..." -ForegroundColor Cyan
Get-Process -Name "KeyWin11Lati" -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 300

$arch = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
$rid = if ($arch -eq "arm64") { "win-arm64" } else { "win-x64" }

Write-Host "[2/5] Dang build ban Release ($rid) voi uiAccess=true..." -ForegroundColor Cyan
if (-not (Test-Path $InstallDir)) {
    New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
}
& $dotnetExe publish $csproj -c Release -r $rid --self-contained false -p:EnableUIAccess=true -o $InstallDir
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish that bai voi ma loi $LASTEXITCODE"
}

Write-Host "[3/5] Dang chuan bi chung chi Code Signing tin cay cuc bo..." -ForegroundColor Cyan
$certSubject = "CN=KeyWin11Lati Local UIAccess"
$cert = Get-ChildItem -Path Cert:\CurrentUser\My -CodeSigningCert |
    Where-Object { $_.Subject -eq $certSubject -and $_.NotAfter -gt (Get-Date).AddDays(7) } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1

if (-not $cert) {
    $cert = New-SelfSignedCertificate `
        -Subject $certSubject `
        -Type CodeSigningCert `
        -CertStoreLocation "Cert:\CurrentUser\My" `
        -KeyAlgorithm RSA `
        -KeyLength 2048 `
        -NotAfter (Get-Date).AddYears(5)
}

$tempCer = Join-Path $env:TEMP "KeyWin11Lati_UIAccess.cer"
Export-Certificate -Cert $cert -FilePath $tempCer -Force | Out-Null
Import-Certificate -FilePath $tempCer -CertStoreLocation "Cert:\LocalMachine\Root" | Out-Null
Import-Certificate -FilePath $tempCer -CertStoreLocation "Cert:\LocalMachine\TrustedPublisher" | Out-Null
Remove-Item -Path $tempCer -Force -ErrorAction SilentlyContinue

Write-Host "[4/5] Dang ky so KeyWin11Lati.exe..." -ForegroundColor Cyan
$exePath = Join-Path $InstallDir "KeyWin11Lati.exe"
$sig = Set-AuthenticodeSignature -FilePath $exePath -Certificate $cert -HashAlgorithm SHA256
if ($sig.Status -ne "Valid") {
    throw "Ky so that bai: $($sig.Status) - $($sig.StatusMessage)"
}

Write-Host "[5/5] Cai dat thanh cong tai: $exePath" -ForegroundColor Green
Write-Host "Ban phim hien da co UIAccess: co the noi tren Start Menu, Windows Search, Taskbar va cua so Admin." -ForegroundColor Green

if (-not $NoLaunch) {
    Start-Process -FilePath $exePath
}
