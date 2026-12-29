# ExplorerShorts

Passt die linke Seitenleiste des Windows-11-Explorers an: Einträge umbenennen, sortieren, ausblenden, mit eigenem Symbol versehen und eigene Ordner hinzufügen. Gedacht vor allem für mehrere Nextcloud-Konten.

## Installieren oder aktualisieren

In PowerShell, ohne Adminrechte:

```powershell
irm https://raw.githubusercontent.com/super2298/win11-explorershorts/main/install.ps1 | iex
```

Das Skript lädt den Quellcode nach `%LOCALAPPDATA%\ExplorerShorts` und übersetzt ihn mit dem Compiler, der in Windows steckt.

## Bedienung

| Aktion | So geht es |
| --- | --- |
| Sortieren | Zeile ziehen oder `Alt`+`↑`/`↓` |
| Umbenennen | Doppelklick, Stift oder `F2` |
| Ein- und ausblenden | Auge oder Leertaste |
| Symbol ändern, Original wiederherstellen | Rechtsklick |
| „Nextcloud - cloud.example.org - Max“ zu „cloud.example.org“ | „Nur Servernamen zeigen“ |

Nichts wird geändert, bevor du auf „Übernehmen“ klickst.

## Warum ein Hintergrundwächter?

Der Nextcloud-Client schreibt Namen und Position bei jedem Start neu. Mit „Änderungen dauerhaft halten“ läuft `ExplorerShorts.exe --agent` ab der Anmeldung mit. Er wartet auf Änderungen in der Registry und stellt deine Einstellungen wieder her.

## Grenzen

- Nextcloud-Ordner mit virtuellen Dateien meldet der Client als Cloud-Anbieter an. Solche Einträge schiebt der Explorer unter die angehefteten Ordner. Ziehst du sie im Tool nach oben, blendet es den Original-Eintrag aus und legt einen eigenen an. Er führt über eine Verknüpfung (Junction) unter `%LOCALAPPDATA%\ExplorerShorts.Links` in denselben Ordner, weil der Explorer die Cloud sonst am Pfad erkennt. Über diesen Weg fehlen die Nextcloud-Statussymbole. Ohne virtuelle Dateien ist der Umweg nicht nötig, das Tool nimmt dann von selbst den normalen Eintrag.
- „Clouds anheften“ stellt alle in den Block der angehefteten Ordner. Dort haben sie keinen Aufklapp-Pfeil und tragen den Namen des Ordners.
- „Dieser PC“ behält seinen Platz, andere Einträge können davor oder dahinter stehen.
- Der Block mit den angehefteten Ordnern (Desktop, Downloads …) hat einen festen Platz. Einträge können darüber oder darunter stehen. Die Ordner darin sortierst du im Explorer selbst.
- USB-Laufwerke, die Windows zusätzlich unten anzeigt, lassen sich nicht verschieben.
- „Alle Ordner anzeigen“ in den Explorer-Optionen hebelt die Reihenfolge aus. Das Tool bietet an, die Option auszuschalten.
- Von den Windows-Einträgen lässt sich nur „Dieser PC“ umbenennen.

## Entfernen

```powershell
irm https://raw.githubusercontent.com/super2298/win11-explorershorts/main/uninstall.ps1 | iex
```

Damit werden auch alle Änderungen zurückgenommen.

## Technik

Geschrieben wird nur in die Registry: `HKCU\Software\Classes\CLSID`, `HKCU\…\Explorer\Desktop\NameSpace` und die Nextcloud-Einträge unter `HKLM\…\Explorer\SyncRootManager`. Die Einstellungen liegen in `%APPDATA%\ExplorerShorts\config.json`. Einträge werden am Ordnerpfad erkannt, weil Nextcloud die CLSID neu vergeben kann.
