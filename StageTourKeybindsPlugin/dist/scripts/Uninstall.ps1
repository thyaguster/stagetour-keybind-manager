$ErrorActionPreference = "Stop"
$exeName = "StageTour.exe"

function Find-StageTour {
    $candidates = @()
    $steam = $null
    foreach ($key in "HKCU:\Software\Valve\Steam", "HKLM:\SOFTWARE\WOW6432Node\Valve\Steam", "HKLM:\SOFTWARE\Valve\Steam") {
        try {
            $p = Get-ItemProperty -Path $key -ErrorAction Stop
            if ($p.SteamPath) { $steam = $p.SteamPath; break }
            if ($p.InstallPath) { $steam = $p.InstallPath; break }
        } catch { }
    }
    if ($steam) {
        $steam = $steam -replace '/', '\'
        $candidates += $steam
        $vdf = Join-Path $steam "steamapps\libraryfolders.vdf"
        if (Test-Path $vdf) {
            foreach ($m in [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"')) {
                $candidates += ($m.Groups[1].Value -replace '\\\\', '\')
            }
        }
    }
    foreach ($lib in ($candidates | Select-Object -Unique)) {
        $dir = Join-Path $lib "steamapps\common\STAGE TOUR"
        if (Test-Path (Join-Path $dir $exeName)) { return $dir }
    }
    return $null
}

try {
    Write-Host ""
    Write-Host "  STAGE TOUR KEYBIND MANAGER - Uninstaller" -ForegroundColor Yellow
    Write-Host "  ----------------------------------------" -ForegroundColor DarkYellow
    Write-Host ""

    $game = Find-StageTour
    if ($game) {
        Write-Host "  Found Stage Tour at: $game" -ForegroundColor Cyan
        $answer = Read-Host "  Uninstall from here? (Y/n)"
        if ($answer -match '^[nN]') { $game = $null }
    }
    while (-not $game) {
        $path = (Read-Host "  Paste your Stage Tour folder (containing $exeName)").Trim('"', ' ')
        if ($path -and (Test-Path (Join-Path $path $exeName))) { $game = $path }
        else { Write-Host "  $exeName isn't in that folder. Try again." -ForegroundColor Red }
    }

    if (Get-Process -Name "StageTour" -ErrorAction SilentlyContinue) {
        throw "Stage Tour is running. Close the game first, then run Uninstall.bat again."
    }

    $manifest = Join-Path $game "BepInEx\plugins\StageTourKeybinds\installed-files.txt"
    if (Test-Path $manifest) {
        foreach ($rel in (Get-Content $manifest)) {
            $target = Join-Path $game $rel
            if (Test-Path $target) { Remove-Item -LiteralPath $target -Force -ErrorAction SilentlyContinue }
        }
        Remove-Item -LiteralPath $manifest -Force -ErrorAction SilentlyContinue
        Write-Host "  Removed installed files." -ForegroundColor Green
    } else {
        $pluginDir = Join-Path $game "BepInEx\plugins\StageTourKeybinds"
        if (Test-Path $pluginDir) {
            Remove-Item -LiteralPath $pluginDir -Recurse -Force
            Write-Host "  Removed StageTourKeybinds plugin folder." -ForegroundColor Green
        } else {
            Write-Host "  No StageTourKeybinds installation found in $game." -ForegroundColor Yellow
        }
    }
}
catch {
    Write-Host ""
    Write-Host "  Uninstall failed: $_" -ForegroundColor Red
    exit 1
}
