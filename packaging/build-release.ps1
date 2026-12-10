$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $PSScriptRoot
$Version = "1.1.1"

Write-Host "==> Building KHS DualSound Frontend..." -ForegroundColor Cyan
Push-Location (Join-Path $Root "frontend")
npm run build
if ($LASTEXITCODE -ne 0) { throw "Frontend build failed." }
Pop-Location

Write-Host "==> Running .NET Unit Tests..." -ForegroundColor Cyan
Push-Location $Root
dotnet test KhsDualSound.sln -c Release
if ($LASTEXITCODE -ne 0) { throw "Unit tests failed." }

Write-Host "==> Publishing Self-Contained Windows x64 Portable Build..." -ForegroundColor Cyan
$OutDir = Join-Path $Root "dist\KhsDualSound-Windows-Portable-v$Version"
if (Test-Path $OutDir) { Remove-Item $OutDir -Recurse -Force }
dotnet publish "src\KhsDualSound.App\KhsDualSound.App.csproj" `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=false `
    -o $OutDir
if ($LASTEXITCODE -ne 0) { throw "Publish failed." }

$ZipPath = Join-Path $Root "dist\khs-dualsound-windows-portable-v$Version.zip"
if (Test-Path $ZipPath) { Remove-Item $ZipPath -Force }
Compress-Archive -Path (Join-Path $OutDir "*") -DestinationPath $ZipPath -CompressionLevel Optimal
Pop-Location

Write-Host "==> Portable ZIP ready at: $ZipPath" -ForegroundColor Green
