# Probiert aus, wo der Explorer verschiedene Eintraege in der Seitenleiste anzeigt.
# Legt dafuer kurz Testeintraege an, startet den Explorer mehrmals neu und raeumt danach wieder auf.
# Fotografiert jeweils nur den linken Teil des Explorer-Fensters.
# Ergebnis: test.txt und test-0.png bis test-9.png in %APPDATA%\ExplorerShorts (das Skript laedt nichts hoch)
& {
    $ErrorActionPreference = 'Stop'
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
    $exe = Join-Path $env:LOCALAPPDATA 'ExplorerShorts\ExplorerShorts.exe'
    $out = Join-Path $env:APPDATA 'ExplorerShorts\test.txt'
    $cfgFile = Join-Path $env:APPDATA 'ExplorerShorts\config.json'
    $cls = 'HKEY_CURRENT_USER\Software\Classes\CLSID'
    $ns = 'HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace'
    $hide = 'HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel'
    $pin = 'System.IsPinnedToNameSpaceTree'
    $link = Join-Path $env:LOCALAPPDATA 'ExplorerShorts\testlink'
    $ids = '{E5E5E5E5-0001-4000-8000-000000000001}', '{E5E5E5E5-0002-4000-8000-000000000002}'
    $R = [Microsoft.Win32.Registry]
    $script:lines = New-Object System.Collections.ArrayList

    function Note($t) { [void]$script:lines.Add([string]$t); Write-Host $t }
    function SetVal($key, $name, $value, $kind) { [Microsoft.Win32.Registry]::SetValue($key, $name, $value, $kind) }
    function SetPin($id, $on) { SetVal "$cls\$id" $pin ([int]$on) 'DWord' }

    function AddEntry($id, $name, $path, $sort) {
        SetVal "$cls\$id" '' $name 'String'
        SetVal "$cls\$id" $pin 1 'DWord'
        SetVal "$cls\$id" 'SortOrderIndex' ([int]$sort) 'DWord'
        SetVal "$cls\$id\DefaultIcon" '' '%SystemRoot%\system32\imageres.dll,-3' 'ExpandString'
        SetVal "$cls\$id\InProcServer32" '' '%systemroot%\system32\shell32.dll' 'ExpandString'
        SetVal "$cls\$id\Instance" 'CLSID' '{0E5AAE11-A475-4c5b-AB00-C66DE400274E}' 'String'
        SetVal "$cls\$id\Instance\InitPropertyBag" 'Attributes' 17 'DWord'
        SetVal "$cls\$id\Instance\InitPropertyBag" 'TargetFolderPath' $path 'String'
        SetVal "$cls\$id\ShellFolder" 'FolderValueFlags' 40 'DWord'
        SetVal "$cls\$id\ShellFolder" 'Attributes' (-260046771) 'DWord'
        SetVal $hide $id 1 'DWord'
        SetVal "$ns\$id" '' $name 'String'
        SetVal "$ns\$id" 'ApplicationName' 'ExplorerShortsTest' 'String'
    }

    function DropEntries {
        foreach ($id in $ids) {
            foreach ($p in "HKCU:\Software\Classes\CLSID\$id", "HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace\$id") {
                if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Recurse -Force }
            }
            Remove-ItemProperty -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel' -Name $id -ErrorAction SilentlyContinue
        }
    }

    function RestartShell {
        $sid = (Get-Process -Id $PID).SessionId
        Get-Process explorer -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $sid } | Stop-Process -Force
        for ($i = 0; $i -lt 40; $i++) {
            Start-Sleep -Milliseconds 250
            if (Get-Process explorer -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $sid }) { break }
        }
        if (-not (Get-Process explorer -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $sid })) { Start-Process explorer.exe }
        Start-Sleep -Seconds 4
    }

    Add-Type -AssemblyName System.Drawing
    Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices; using System.Threading;
public static class EsShot {
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
  [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
  [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
  [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
  public static IntPtr Find() { return FindWindow("CabinetWClass", null); }
  public static void Close(IntPtr h) { PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); }
  // Fotografiert nur den linken Teil des Explorer-Fensters.
  public static string Take(IntPtr h, string file) {
    IntPtr old = SetThreadDpiAwarenessContext(new IntPtr(-4));
    try {
      ShowWindow(h, 9);
      int sh = GetSystemMetrics(1), sw = GetSystemMetrics(0);
      SetWindowPos(h, new IntPtr(-1), 0, 0, Math.Min(sw, 1800), sh - 100, 0x40);
      Thread.Sleep(2500);
      RECT r; GetWindowRect(h, out r);
      int w = Math.Min(700, r.R - r.L), hh = r.B - r.T;
      using (var b = new Bitmap(w, hh)) {
        using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.L, r.T, 0, 0, new Size(w, hh));
        using (var k = new Bitmap(b, w / 2, hh / 2)) k.Save(file, ImageFormat.Png);
      }
      return w + "x" + hh;
    } finally { SetThreadDpiAwarenessContext(old); }
  }
}
"@

    function Round($title) {
        RestartShell
        Note ''
        Note "== $title"
        $nr = $title.Substring(0, 1)
        try {
            $h = [IntPtr]::Zero
            for ($try = 0; $try -lt 3 -and $h -eq [IntPtr]::Zero; $try++) {
                Start-Process explorer.exe 'shell:MyComputerFolder'
                for ($i = 0; $i -lt 16 -and $h -eq [IntPtr]::Zero; $i++) { Start-Sleep -Milliseconds 500; $h = [EsShot]::Find() }
            }
            if ($h -eq [IntPtr]::Zero) { Note 'Kein Explorer-Fenster gefunden'; return }
            Start-Sleep -Seconds 2
            Note ('Bild ' + [EsShot]::Take($h, (Join-Path (Split-Path $out) "test-$nr.png")))
            try {
                $names = @([System.Windows.Automation.AutomationElement]::FromHandle($h).FindAll([System.Windows.Automation.TreeScope]::Descendants,
                    [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.TreeItem' } |
                    ForEach-Object { "$($_.Current.Name) [$([int]$_.Current.BoundingRectangle.Y)]" })
                Note ($names -join ' | ')
            } catch { Note "Ablesen: $($_.Exception.Message)" }
            [EsShot]::Close($h)
        } catch { Note "Bild: $($_.Exception.Message)" }
    }

    if (-not (Test-Path $cfgFile)) { Write-Host 'Keine Einstellungen von ExplorerShorts gefunden.' -ForegroundColor Red; return }
    $cfg = Get-Content $cfgFile -Raw -Encoding UTF8 | ConvertFrom-Json
    $clouds = @($cfg.Items | Where-Object { $_.Kind -eq 1 })
    $vfs = $clouds | Where-Object { $_.Proxy } | Select-Object -First 1
    $plain = $clouds | Where-Object { -not $_.Proxy } | Select-Object -First 1
    if (-not $vfs -or -not $plain) { Write-Host 'Unerwartete Einstellungen, Test abgebrochen.' -ForegroundColor Red; return }

    # Vorherige Werte merken
    $before = @{}
    foreach ($id in $vfs.Clsid, $vfs.Proxy, $plain.Clsid) { $before[$id] = $R::GetValue("$cls\$id", $pin, $null) }

    Write-Host 'Der Test dauert ungefaehr drei Minuten. Taskleiste und Explorer verschwinden dabei mehrmals kurz.' -ForegroundColor Cyan
    Write-Host 'Bitte solange nichts anklicken.' -ForegroundColor Cyan
    Get-Process ExplorerShorts -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Stop-Process -Force
    Start-Process $exe '--stop' -Wait
    try {
        $v = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
        Note "Windows $($v.DisplayVersion) $($v.CurrentBuild).$($v.UBR)"
        foreach ($k in Get-ChildItem 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace') {
            $id = $k.PSChildName
            Note ("{0} '{1}' App={2} pin={3} sort={4} pfad={5}" -f $id, $k.GetValue(''), $k.GetValue('ApplicationName'), $R::GetValue("$cls\$id", $pin, $null),
                $R::GetValue("$cls\$id", 'SortOrderIndex', $null), $R::GetValue("$cls\$id\Instance\InitPropertyBag", 'TargetFolderPath', $null))
        }
        foreach ($k in Get-ChildItem 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SyncRootManager' -ErrorAction SilentlyContinue) {
            Note ("SyncRoot {0} '{1}' CLSID={2}" -f ($k.PSChildName -split '!')[0], $k.GetValue('DisplayNameResource'), $k.GetValue('NamespaceCLSID'))
        }
        $p = $env:PUBLIC

        Round '0 Ist-Zustand'
        SetPin $vfs.Clsid 0; SetPin $vfs.Proxy 0
        Round '1 Abacab und Vertreter aus'
        AddEntry $ids[0] 'ES-Test1' $p 0x3F
        Round '2 normaler Ordner, vor Superserver'
        AddEntry $ids[0] 'ES-Test1' $p 0x41
        Round '3 normaler Ordner, nach Superserver'
        SetPin $plain.Clsid 0
        Round '4 normaler Ordner allein'
        AddEntry $ids[1] 'ES-Test2' $env:ProgramData 0x42
        Round '5 zwei normale Ordner, Superserver aus'
        DropEntries
        AddEntry $ids[0] 'ES-Test1' $vfs.Path 0x3F
        Round '6 Abacab-Pfad allein'
        New-Item -ItemType Junction -Path $link -Target $vfs.Path | Out-Null
        AddEntry $ids[0] 'ES-Test1' $link 0x3F
        Round '7 Verknuepfung auf Abacab allein'
        SetPin $plain.Clsid 1
        Round '8 Verknuepfung auf Abacab, vor Superserver'
        AddEntry $ids[0] 'ES-Test1' $link 0x41
        Round '9 Verknuepfung auf Abacab, nach Superserver'
    }
    catch { Note "FEHLER: $($_.Exception.Message) (Zeile $($_.InvocationInfo.ScriptLineNumber))" }
    finally {
        Write-Host ''
        Write-Host 'Raeume auf ...'
        DropEntries
        # Loescht nur die Verknuepfung, nie den Inhalt des Ordners dahinter.
        if (Test-Path -LiteralPath $link) { [System.IO.Directory]::Delete($link, $false) }
        foreach ($id in $before.Keys) { if ($null -ne $before[$id]) { SetPin $id $before[$id] } }
        [System.IO.File]::WriteAllLines($out, [string[]]$script:lines)
        Start-Process $exe '--agent'
        RestartShell
        Write-Host 'Fertig. Alles ist wieder wie vorher.' -ForegroundColor Green
        Write-Host "Ergebnis: $out"
    }
}
