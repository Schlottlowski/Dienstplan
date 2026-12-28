<#
.SYNOPSIS
Erzeugt die portable Dienstplan-Version (self-contained, win-x64) und optional ein ZIP.
.EXAMPLE
.\scripts\Publish-Portable.ps1
.\scripts\Publish-Portable.ps1 -NoZip
#>
[CmdletBinding()]
param(
    [string]$OutputDir,
    [string]$ZipPath,
    [switch]$NoZip
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
if (-not $OutputDir) { $OutputDir = Join-Path $root 'artifacts\publish-win-x64' }
if (-not $ZipPath) { $ZipPath = Join-Path $root 'artifacts\Dienstplan-portable-win-x64.zip' }
$project = Join-Path $root 'Dienstplan.App\Dienstplan.App.csproj'
$OutputDir = [System.IO.Path]::GetFullPath($OutputDir)
$ZipPath = [System.IO.Path]::GetFullPath($ZipPath)

if (Test-Path $OutputDir) { Remove-Item $OutputDir -Recurse -Force }

dotnet publish $project `
    --configuration Release `
    --runtime win-x64 `
    --self-contained true `
    --output $OutputDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish fehlgeschlagen ($LASTEXITCODE)" }

$exe = Join-Path $OutputDir 'Dienstplan.App.exe'
$template = Join-Path $OutputDir 'Dienstplan_Template_Makros_Repariert.xlsm'
foreach ($required in $exe, $template) {
    if (-not (Test-Path $required)) { throw "Fehlt im Publish-Ordner: $required" }
}

if (-not $NoZip) {
    if (Test-Path $ZipPath) { Remove-Item $ZipPath -Force }
    Compress-Archive -Path (Join-Path $OutputDir '*') -DestinationPath $ZipPath
    Write-Host "ZIP: $ZipPath"
}

Write-Host "Portable Ausgabe: $OutputDir"
