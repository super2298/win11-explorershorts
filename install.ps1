# ExplorerShorts installieren oder aktualisieren (ohne Adminrechte):
#   irm https://raw.githubusercontent.com/super2298/win11-explorershorts/main/install.ps1 | iex
# Laedt den Quellcode und uebersetzt ihn mit dem Compiler, der in Windows enthalten ist.
& {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'
    # Genauen Stand abfragen: GitHub liefert unter "main" einige Minuten lang noch alte Dateien aus.
    $ref = 'main'
    try { $ref = (Invoke-RestMethod 'https://api.github.com/repos/super2298/win11-explorershorts/commits/main' -UseBasicParsing).sha } catch { }
    $base = "https://raw.githubusercontent.com/super2298/win11-explorershorts/$ref/src"
    $dir = Join-Path $env:LOCALAPPDATA 'ExplorerShorts'
    $src = Join-Path $dir 'src'
    $exe = Join-Path $dir 'ExplorerShorts.exe'
    $new = Join-Path $dir 'ExplorerShorts.new.exe'
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path $csc)) { Write-Host 'Der Compiler von .NET Framework 4 fehlt auf diesem PC.' -ForegroundColor Red; return }

    Write-Host 'ExplorerShorts wird geladen ...'
    New-Item -ItemType Directory -Force $src | Out-Null
    foreach ($f in 'Core.cs', 'Ui.cs', 'Program.cs', 'app.manifest', 'app.ico') {
        Invoke-WebRequest "$base/$f" -OutFile (Join-Path $src $f) -UseBasicParsing
    }

    Write-Host 'Wird uebersetzt ...'
    $out = & $csc /nologo /codepage:65001 /target:winexe /optimize+ /platform:anycpu "/out:$new" `
        "/win32icon:$src\app.ico" "/win32manifest:$src\app.manifest" `
        /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
        /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll `
        "$src\Core.cs" "$src\Ui.cs" "$src\Program.cs"
    if ($LASTEXITCODE -ne 0) { $out | Write-Host; Write-Host 'Uebersetzen fehlgeschlagen.' -ForegroundColor Red; return }

    if (Test-Path $exe) {
        try { Start-Process $exe '--stop' -Wait } catch { }
        Get-Process ExplorerShorts -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force
        Start-Sleep -Milliseconds 500
    }
    try { Move-Item $new $exe -Force }
    catch { Write-Host 'ExplorerShorts laeuft noch. Bitte schliessen und die Zeile noch einmal ausfuehren.' -ForegroundColor Red; return }
    $version = (Get-Item $exe).VersionInfo.FileVersion

    $ws = New-Object -ComObject WScript.Shell
    $lnk = $ws.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Programs')) 'ExplorerShorts.lnk'))
    $lnk.TargetPath = $exe
    $lnk.WorkingDirectory = $dir
    $lnk.Description = 'Seitenleiste des Explorers anpassen'
    $lnk.Save()

    try {
        if (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name ExplorerShorts -ErrorAction SilentlyContinue) {
            Start-Process $exe '--agent'
        }
        Start-Process $exe
        Write-Host "Fertig: ExplorerShorts $version. Das Programm steht auch im Startmenue." -ForegroundColor Green
    } catch {
        Write-Host "Windows hat den Start verhindert: $($_.Exception.Message)" -ForegroundColor Yellow
        $sac = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy' -ErrorAction SilentlyContinue).VerifiedAndReputablePolicyState
        if ($sac -eq 1) { Write-Host 'Auf diesem PC ist die intelligente App-Steuerung aktiv. Sie blockiert Programme ohne Signatur.' -ForegroundColor Yellow }
    }
}
