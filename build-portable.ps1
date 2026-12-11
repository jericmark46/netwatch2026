<#
.SYNOPSIS
    Builds the portable, self-contained NetWatch executable.

.DESCRIPTION
    Publishes src\NetWatch\NetWatch.csproj as a single-file, self-contained Windows x64
    executable into the dist folder. The resulting NetWatch.exe bundles the .NET runtime
    and can be copied to any Windows 10/11 x64 machine.

.PARAMETER Output
    Output folder, relative to the repository root. Defaults to "dist".

.PARAMETER Configuration
    Build configuration. Defaults to "Release".
#>
param(
    [string]$Output = "dist",
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $root "src\NetWatch\NetWatch.csproj"
$outputPath = if ([System.IO.Path]::IsPathRooted($Output)) { $Output } else { Join-Path $root $Output }

if (-not (Test-Path $project)) {
    throw "Project not found: $project"
}

if (Test-Path $outputPath) {
    try {
        Remove-Item $outputPath -Recurse -Force
    }
    catch {
        throw "Could not clean '$outputPath'. Close any running NetWatch.exe and try again. $($_.Exception.Message)"
    }
}

Write-Host "Publishing NetWatch ($Configuration) to $outputPath ..." -ForegroundColor Cyan
dotnet publish $project -c $Configuration -o $outputPath

$exe = Join-Path $outputPath "NetWatch.exe"
if (-not (Test-Path $exe)) {
    throw "Publish finished but NetWatch.exe was not created."
}

$sizeMb = [math]::Round((Get-Item $exe).Length / 1MB, 1)
Write-Host ""
Write-Host "Done: $exe ($sizeMb MB)" -ForegroundColor Green
Write-Host "Copy NetWatch.exe anywhere and run it. Logs and settings are created beside the exe."
