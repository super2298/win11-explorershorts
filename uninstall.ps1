# ExplorerShorts vollstaendig entfernen und die Seitenleiste auf den urspruenglichen Stand bringen:
#   irm https://raw.githubusercontent.com/super2298/win11-explorershorts/main/uninstall.ps1 | iex
& {
    $dir = Join-Path $env:LOCALAPPDATA 'ExplorerShorts'
    $links = Join-Path $env:LOCALAPPDATA 'ExplorerShorts.Links'
    $data = Join-Path $env:APPDATA 'ExplorerShorts'
    $exe = Join-Path $dir 'ExplorerShorts.exe'

    # Entfernt Verknuepfungen einzeln und nie das, worauf sie zeigen.
    function RemoveLinks($root) {
        if (-not (Test-Path -LiteralPath $root)) { return }
        foreach ($d in [System.IO.Directory]::GetDirectories($root)) {
            if ([System.IO.File]::GetAttributes($d) -band [System.IO.FileAttributes]::ReparsePoint) { [System.IO.Directory]::Delete($d, $false) }
            else { RemoveLinks $d }
        }
    }

    try {
        Get-Process ExplorerShorts -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Stop-Process -Force
        if (Test-Path -LiteralPath $exe) {
            $p = Start-Process $exe '--reset' -Wait -PassThru
            if ($p.ExitCode -ne 0) {
                Write-Host 'Nicht alles liess sich zuruecksetzen. Es wurde noch nichts geloescht.' -ForegroundColor Red
                return
            }
            Get-Process ExplorerShorts -ErrorAction SilentlyContinue | Stop-Process -Force
            Start-Sleep -Seconds 1
        }
        Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name ExplorerShorts -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath (Join-Path ([Environment]::GetFolderPath('Programs')) 'ExplorerShorts.lnk') -ErrorAction SilentlyContinue
        foreach ($d in $links, $dir, $data) {
            RemoveLinks $d
            if (Test-Path -LiteralPath $d) { [System.IO.Directory]::Delete($d, $true) }
        }
        $sid = (Get-Process -Id $PID).SessionId
        Get-Process explorer -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $sid } | Stop-Process -Force
        Start-Sleep -Seconds 4
        if (-not (Get-Process explorer -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $sid })) { Start-Process explorer.exe }

        $rest = @($dir, $links, $data | Where-Object { Test-Path -LiteralPath $_ })
        if ($rest.Count) { Write-Host "Uebrig geblieben: $($rest -join ', ')" -ForegroundColor Yellow }
        else { Write-Host 'ExplorerShorts ist vollstaendig entfernt.' -ForegroundColor Green }
    } catch { Write-Host "Fehler: $($_.Exception.Message)" -ForegroundColor Red }
}
