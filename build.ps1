<#
.SYNOPSIS
  Builds GlassDeck, runs the tests, and publishes a portable ZIP.

.DESCRIPTION
  Local equivalent of .github/workflows/build.yml:
    1. Build Core, CLI, App and Tests
    2. Run the console test suite
    3. Publish App + CLI self-contained single-file win-x64 into
       dist\GlassDeck-portable (with locales\ and portable.txt)
    4. Zip it to dist\GlassDeck-portable.zip

.PARAMETER Configuration
  Build configuration. Default: Release.

.PARAMETER SkipTests
  Skip running the test suite.

.EXAMPLE
  .\build.ps1
  .\build.ps1 -Configuration Debug -SkipTests
#>
[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

function Invoke-Dotnet {
    param([Parameter(ValueFromRemainingArguments)][string[]]$Args)
    & dotnet @Args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($Args -join ' ') failed with exit code $LASTEXITCODE" }
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw ".NET SDK not found. Install the .NET 8 SDK: https://dotnet.microsoft.com/download/dotnet/8.0"
}

Write-Host "==> Building ($Configuration)" -ForegroundColor Cyan
Invoke-Dotnet build src/GlassDeck.Core/GlassDeck.Core.csproj -c $Configuration
Invoke-Dotnet build src/GlassDeck.Cli/GlassDeck.Cli.csproj -c $Configuration
Invoke-Dotnet build src/GlassDeck.App/GlassDeck.App.csproj -c $Configuration
Invoke-Dotnet build tests/GlassDeck.Tests/GlassDeck.Tests.csproj -c $Configuration

if (-not $SkipTests) {
    Write-Host "==> Running tests" -ForegroundColor Cyan
    Invoke-Dotnet run --project tests/GlassDeck.Tests/GlassDeck.Tests.csproj -c $Configuration --no-build
}

Write-Host "==> Publishing portable build (win-x64, self-contained, single-file)" -ForegroundColor Cyan
$dist = Join-Path $PSScriptRoot "dist\GlassDeck-portable"
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
New-Item -ItemType Directory -Force $dist | Out-Null

Invoke-Dotnet publish src/GlassDeck.App/GlassDeck.App.csproj -c $Configuration -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -o $dist

$cliOut = Join-Path $PSScriptRoot "dist\cli-publish"
Invoke-Dotnet publish src/GlassDeck.Cli/GlassDeck.Cli.csproj -c $Configuration -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:EnableCompressionInSingleFile=true `
    -o $cliOut
Copy-Item (Join-Path $cliOut "glassdeck-cli.exe") $dist

New-Item -ItemType Directory -Force (Join-Path $dist "locales") | Out-Null
Copy-Item (Join-Path $PSScriptRoot "locales\*.json") (Join-Path $dist "locales") -Force
Set-Content -Path (Join-Path $dist "portable.txt") `
    -Value "GlassDeck portable mode: config is stored in .\config beside the exe. Delete this file to use %APPDATA%\GlassDeck instead."
Copy-Item README.md, LICENSE $dist

$zip = Join-Path $PSScriptRoot "dist\GlassDeck-portable.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path $dist -DestinationPath $zip

Write-Host ""
Write-Host "Done:" -ForegroundColor Green
Write-Host "  App + CLI : $dist"
Write-Host "  ZIP       : $zip"
