<#
.SYNOPSIS
    Automatically builds the Unity Xbox One UWP project and packages the .msix/.appx (x64 Master SideloadOnly).
.EXAMPLE
    .\build_xbox_appx.ps1
#>

$ErrorActionPreference = "Stop"

$ProjectPath = Split-Path -Parent $MyInvocation.MyCommand.Path
$UnityExe = "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe"
$SlnPath = Join-Path $ProjectPath "Builds\XboxOne_UWP\CS2 Mirage Prototype.sln"
$UnityLog = Join-Path $ProjectPath "xbox_build.log"

if (-not (Test-Path $UnityExe)) {
    $hubRoot = "C:\Program Files\Unity\Hub\Editor"
    $found = Get-ChildItem $hubRoot -Directory -ErrorAction SilentlyContinue | Sort-Object Name -Descending | Select-Object -First 1
    if ($found) { $UnityExe = Join-Path $found.FullName "Editor\Unity.exe" }
}
if (-not (Test-Path $UnityExe)) {
    Write-Error "Unity.exe not found! Update `$UnityExe in build_xbox_appx.ps1."
    exit 1
}

Write-Host "[1/3] Exporting Xbox One UWP (x64 D3D IL2CPP) from Unity..." -ForegroundColor Cyan
$uProc = Start-Process -FilePath $UnityExe -ArgumentList "-batchmode -nographics -quit -projectPath `"$ProjectPath`" -buildTarget WSAPlayer -executeMethod AutoSceneBuilder.BuildForXboxOneUWP -logFile `"$UnityLog`"" -Wait -PassThru
if ($uProc.ExitCode -ne 0) {
    Write-Error "Unity UWP export failed (ExitCode $($uProc.ExitCode)). Check $UnityLog"
    exit $uProc.ExitCode
}

Write-Host "[2/3] Locating MSBuild.exe..." -ForegroundColor Cyan
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
if (-not (Test-Path $vswhere)) {
    Write-Error "Visual Studio Installer (vswhere.exe) not found."
    exit 1
}
$msbuild = & $vswhere -latest -requires Microsoft.Component.MSBuild -find "MSBuild\**\Bin\MSBuild.exe" | Select-Object -First 1
if (-not $msbuild -or -not (Test-Path $msbuild)) {
    Write-Error "MSBuild.exe not found! Install Visual Studio with the UWP development workload."
    exit 1
}

Write-Host "[3/3] Packaging Xbox One .msix/.appx (Master x64 SideloadOnly)..." -ForegroundColor Cyan
$buildStarted = Get-Date
& $msbuild $SlnPath /p:Configuration=Master /p:Platform=x64 /p:UapAppxPackageBuildMode=SideloadOnly /p:AppxBundle=Never /p:GenerateAppxPackageOnBuild=true /m /v:minimal
if ($LASTEXITCODE -ne 0) {
    Write-Error "MSBuild failed with exit code $LASTEXITCODE"
    exit $LASTEXITCODE
}

$pkg = Get-ChildItem (Join-Path $ProjectPath "Builds\XboxOne_UWP\AppPackages") -Recurse -Include "*.msix","*.appx" |
    Where-Object { $_.FullName -notlike "*Dependencies*" -and $_.FullName -notlike "*Telemetry*" -and $_.LastWriteTime -ge $buildStarted } |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1
if (-not $pkg) {
    Write-Error "MSBuild terminou sem gerar pacote .msix/.appx nesta build. Verifique a pasta AppPackages."
    exit 1
}

Write-Host ""
Write-Host "=== XBOX ONE PACKAGE READY ===" -ForegroundColor Green
if ($pkg) {
    Write-Host "Package:      $($pkg.FullName)" -ForegroundColor Yellow
    Write-Host "Dependencies: $(Join-Path $pkg.DirectoryName 'Dependencies\x64')" -ForegroundColor Yellow
}
Write-Host "Upload via Xbox Device Portal: https://<XBOX_IP>:11443" -ForegroundColor Cyan
