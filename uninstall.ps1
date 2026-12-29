# ExplorerShorts entfernen und die Seitenleiste auf den urspruenglichen Stand bringen:
#   irm https://raw.githubusercontent.com/super2298/win11-explorershorts/main/uninstall.ps1 | iex
& {
    $dir = Join-Path $env:LOCALAPPDATA 'ExplorerShorts'
    $exe = Join-Path $dir 'ExplorerShorts.exe'
    if (Test-Path $exe) {
        $p = Start-Process $exe '--reset' -Wait -PassThru
        if ($p.ExitCode -ne 0) {
            Write-Host 'Nicht alles liess sich zuruecksetzen. ExplorerShorts bleibt installiert, bitte dort "Alles zuruecksetzen" versuchen.' -ForegroundColor Red
            return
        }
        Get-Process ExplorerShorts -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force
        Start-Sleep -Milliseconds 500
    }
    Remove-Item (Join-Path ([Environment]::GetFolderPath('Programs')) 'ExplorerShorts.lnk') -ErrorAction SilentlyContinue
    if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
    Write-Host 'ExplorerShorts ist entfernt. Neue Explorer-Fenster zeigen den alten Stand.' -ForegroundColor Green
}
