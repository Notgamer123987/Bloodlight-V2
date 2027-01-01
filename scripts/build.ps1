#Requires -Version 5.1
Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $PSScriptRoot
Push-Location $Root
try {
    Write-Host "==> Restoring & building Bloodlight-CS (Release)..." -ForegroundColor Cyan
    dotnet build Bloodlight.slnx -c Release
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }

    Write-Host "==> Running unit tests..." -ForegroundColor Cyan
    dotnet test Bloodlight.slnx -c Release --no-build
    if ($LASTEXITCODE -ne 0) { throw "dotnet test failed" }

    $PubDir = Join-Path $Root "publish\win-x64"
    $DistDir = Join-Path $Root "dist"
    New-Item -ItemType Directory -Force -Path $DistDir | Out-Null
    if (Test-Path $PubDir) { Remove-Item $PubDir -Recurse -Force }

    Write-Host "==> Publishing Windows x64 portable build..." -ForegroundColor Cyan
    dotnet publish src\Bloodlight.App\Bloodlight.App.csproj -c Release -r win-x64 --self-contained false -o $PubDir
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

    $ZipPath = Join-Path $DistDir "Bloodlight-CS-1.0.0-win-x64.zip"
    if (Test-Path $ZipPath) { Remove-Item $ZipPath -Force }
    Compress-Archive -Path "$PubDir\*" -DestinationPath $ZipPath -CompressionLevel Optimal
    Write-Host "    Portable zip: $ZipPath" -ForegroundColor Green

    $Iscc = "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
    if (Test-Path $Iscc) {
        Write-Host "==> Building Windows Setup.exe installer..." -ForegroundColor Cyan
        & $Iscc (Join-Path $Root "installer\Bloodlight-CS.iss")
        if ($LASTEXITCODE -ne 0) { throw "ISCC failed" }
        Write-Host "    Setup exe: $(Join-Path $DistDir 'Bloodlight-CS-Setup-1.0.0.exe')" -ForegroundColor Green
    }
} finally {
    Pop-Location
}
