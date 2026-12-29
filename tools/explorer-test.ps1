# Probiert aus, wo der Explorer verschiedene Eintraege in der Seitenleiste anzeigt.
# Legt dafuer kurz Testeintraege an, startet den Explorer mehrmals neu und raeumt danach wieder auf.
# Ergebnis: %APPDATA%\ExplorerShorts\test.txt (bleibt auf dem PC, wird nirgends hochgeladen)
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

    $A = [System.Windows.Automation.AutomationElement]
    $T = [System.Windows.Automation.TreeScope]
    function Cond($prop, $val) { New-Object System.Windows.Automation.PropertyCondition($prop, $val) }

    function ReadPane {
        Start-Process explorer.exe 'shell:MyComputerFolder'
        $win = $null; $items = $null; $last = -1
        for ($i = 0; $i -lt 30; $i++) {
            Start-Sleep -Milliseconds 500
            try {
                $win = $A::RootElement.FindFirst($T::Children, (Cond $A::ClassNameProperty 'CabinetWClass'))
                if (-not $win) { continue }
                $tree = $win.FindFirst($T::Descendants, (Cond $A::ClassNameProperty 'SysTreeView32'))
                if (-not $tree) { continue }
                $items = $tree.FindAll($T::Descendants, (Cond $A::ControlTypeProperty ([System.Windows.Automation.ControlType]::TreeItem)))
                if ($items.Count -gt 5 -and $items.Count -eq $last) { break }
                $last = $items.Count
            } catch { }
        }
        $rows = @()
        if ($items) {
            foreach ($e in $items) {
                try {
                    $b = $e.Current.BoundingRectangle
                    if (-not $b.IsEmpty) { $rows += New-Object PSObject -Property @{ Name = $e.Current.Name; Y = [int]$b.Y; H = [int]$b.Height } }
                } catch { }
            }
        }
        if ($win) { try { $win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch { } }
        return ($rows | Sort-Object Y)
    }

    function Round($title) {
        RestartShell
        $rows = @(ReadPane)
        Note ''
        Note "== $title"
        Note (($rows | ForEach-Object { "$($_.Name) [$($_.Y)/$($_.H)]" }) -join ' | ')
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

    Write-Host 'Der Test dauert ungefaehr zwei Minuten. Taskleiste und Explorer verschwinden dabei mehrmals kurz.' -ForegroundColor Cyan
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
