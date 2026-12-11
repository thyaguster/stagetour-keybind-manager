param(
    [string]$GameDir = "D:\Jogos\STAGE.TOUR",
    [string]$Version = "1.0.0",
    [string]$BepInExZip = ""
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

dotnet build StageTourKeybinds.csproj -c Release -p:GameDir="$GameDir"
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }

if (-not $BepInExZip) {
    $candidate = Join-Path (Split-Path -Parent $PSScriptRoot) "_ref\BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793+dbc82f0.zip"
    if (Test-Path $candidate) { $BepInExZip = $candidate }
}

$name = "StageTourKeybindManager-v$Version"
Remove-Item -Recurse -Force "release" -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path "release" | Out-Null
$releaseDir = (Resolve-Path "release").Path

Add-Type -AssemblyName System.IO.Compression.FileSystem

function Copy-PluginFiles([string]$rootDir) {
    $pluginDest = Join-Path $rootDir "BepInEx\plugins\StageTourKeybinds"
    New-Item -ItemType Directory -Force -Path $pluginDest | Out-Null
    Copy-Item "bin\Release\net6.0\StageTourKeybinds.dll" $pluginDest -Force

    $meshesSrc = Join-Path $GameDir "BepInEx\plugins\StageTourKeybinds\FretMeshes"
    if (Test-Path $meshesSrc) {
        $meshesDest = Join-Path $pluginDest "FretMeshes"
        New-Item -ItemType Directory -Force -Path $meshesDest | Out-Null
        Copy-Item "$meshesSrc\*.obj" $meshesDest -Force
    }
    Copy-Item "THIRD-PARTY-NOTICES.txt" $rootDir -Force
}

# 1. Plugin-only zip
$stagePlugin = Join-Path $releaseDir "plugin-only"
New-Item -ItemType Directory -Force -Path $stagePlugin | Out-Null
Copy-PluginFiles $stagePlugin
$zipPlugin = Join-Path $releaseDir "$name.zip"
[System.IO.Compression.ZipFile]::CreateFromDirectory($stagePlugin, $zipPlugin, [System.IO.Compression.CompressionLevel]::Optimal, $false)
Write-Host "Created $zipPlugin" -ForegroundColor Green

# 2. All-in-one zip (with BepInEx 6)
if ($BepInExZip -and (Test-Path $BepInExZip)) {
    $stageFull = Join-Path $releaseDir "with-bepinex"
    New-Item -ItemType Directory -Force -Path $stageFull | Out-Null
    [System.IO.Compression.ZipFile]::ExtractToDirectory((Resolve-Path $BepInExZip), $stageFull)
    Copy-PluginFiles $stageFull
    $zipFull = Join-Path $releaseDir "$name-WithBepInEx.zip"
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stageFull, $zipFull, [System.IO.Compression.CompressionLevel]::Optimal, $false)
    Write-Host "Created $zipFull" -ForegroundColor Green
} else {
    Write-Warning "BepInEx zip not found; skipped $name-WithBepInEx.zip"
}
