<#
.SYNOPSIS
    Builds self-contained Windows 11 x64 and ARM64 packages (no .NET runtime required)
    and compiles standalone single-file Setup .exe installers into dist\ using Inno Setup 6.

    By default builds the standard domain-client edition (asInvoker, uiAccess=false):
    installs and launches cleanly for standard non-admin domain users with zero UAC prompts.
    Pass -EnableUIAccess to additionally build the signed UIAccess edition (requires Admin).
#>
param(
    [string[]]$Runtimes = @("win-x64", "win-arm64"),
    [string]$Version = "0.1.0",
    [switch]$EnableUIAccess
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSCommandPath
$csproj = Join-Path $repoRoot "src\KeyWin11Lati\KeyWin11Lati.csproj"
$issPath = Join-Path $repoRoot "installer\KeyWin11Lati.iss"
$publishRoot = Join-Path $repoRoot "publish"
$distDir = Join-Path $repoRoot "dist"

$dotnetExe = "C:\Program Files\dotnet\dotnet.exe"
if (-not (Test-Path $dotnetExe)) {
    $dotnetExe = "dotnet"
}

$isccCandidates = @(
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe",
    (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe")
)
$isccExe = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $isccExe) {
    throw "Khong tim thay Inno Setup 6 (ISCC.exe). Hay cai dat bang: winget install JRSoftware.InnoSetup"
}

New-Item -ItemType Directory -Path $publishRoot -Force | Out-Null
New-Item -ItemType Directory -Path $distDir -Force | Out-Null

$uiAccessFlag = if ($EnableUIAccess) { "true" } else { "false" }
$uiAccessIss = if ($EnableUIAccess) { "1" } else { "0" }
$cert = $null
$certFile = ""

if ($EnableUIAccess) {
    Write-Host "[1/4] Chuan bi chung chi Code Signing (UIAccess)..." -ForegroundColor Cyan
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

    $certFile = Join-Path $publishRoot "KeyWin11Lati-UIAccess.cer"
    Export-Certificate -Cert $cert -FilePath $certFile -Force | Out-Null
}
else {
    Write-Host "[1/3] Che do Domain Client chuan (asInvoker, khong yeu cau quyen Admin khi chay)..." -ForegroundColor Cyan
}

foreach ($rid in $Runtimes) {
    $arch = if ($rid -eq "win-arm64") { "arm64" } else { "x64" }
    $suffix = if ($EnableUIAccess) { "-uiaccess" } else { "" }
    $outDir = Join-Path $publishRoot "$rid$suffix"

    if (Test-Path $outDir) {
        Remove-Item -Path $outDir -Recurse -Force
    }

    Write-Host "Dang publish self-contained cho $rid (uiAccess=$uiAccessFlag)..." -ForegroundColor Cyan
    & $dotnetExe publish $csproj `
        -c Release `
        -r $rid `
        --self-contained true `
        -p:EnableUIAccess=$uiAccessFlag `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=false `
        -p:EnableCompressionInSingleFile=false `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -o $outDir
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish cho $rid that bai voi ma loi $LASTEXITCODE"
    }

    $exePath = Join-Path $outDir "KeyWin11Lati.exe"
    if ($EnableUIAccess -and $cert) {
        Write-Host "Dang ky so $exePath..." -ForegroundColor Cyan
        $sig = Set-AuthenticodeSignature -FilePath $exePath -Certificate $cert -HashAlgorithm SHA256
        if ($sig.Status -eq "HashMismatch" -or $sig.Status -eq "NotSigned") {
            throw "Ky so that bai cho $rid : $($sig.Status) - $($sig.StatusMessage)"
        }
    }

    Write-Host "Dang dong goi 1 file cai dat Setup .exe cho $rid bang Inno Setup..." -ForegroundColor Cyan
    $isccExit = 1
    for ($attempt = 1; $attempt -le 2; $attempt++) {
        & $isccExe `
            "/DAppVersion=$Version" `
            "/DArch=$arch" `
            "/DEnableUIAccess=$uiAccessIss" `
            "/DSourceDir=$outDir" `
            "/DCertFile=$certFile" `
            "/DOutputDir=$distDir" `
            $issPath
        $isccExit = $LASTEXITCODE
        if ($isccExit -eq 0) { break }
        Write-Host "ISCC thu lai lan $($attempt + 1) sau 2s (tranh lock file tam thoi)..." -ForegroundColor Yellow
        Start-Sleep -Seconds 2
    }
    if ($isccExit -ne 0) {
        throw "ISCC dong goi cho $rid that bai voi ma loi $isccExit"
    }

    $setupName = if ($EnableUIAccess) { "KeyWin11Lati-Setup-$Version-$rid-UIAccess.exe" } else { "KeyWin11Lati-Setup-$Version-$rid.exe" }
    $setupExe = Join-Path $distDir $setupName
    if (Test-Path $setupExe) {
        if ($EnableUIAccess -and $cert) {
            $null = Set-AuthenticodeSignature -FilePath $setupExe -Certificate $cert -HashAlgorithm SHA256
        }

        $sizeMb = [Math]::Round((Get-Item $setupExe).Length / 1MB, 2)
        Write-Host "  -> Hoan tat: $setupExe ($sizeMb MB)" -ForegroundColor Green
    }
}

Write-Host "`nTat ca file cai dat da san sang trong thu muc: $distDir" -ForegroundColor Green
