# Lokaler Versions-Launcher

`Start-iPhoneMirror.cmd` installiert den Launcher und die Desktop-Verknüpfung.
`Starten` verwendet die bereits gebaute Version. `Update` baut geänderte
GitHub-Stände; `Neu bauen` baut den ausgewählten Branch erneut.

Der lokale Build verwendet `build.ps1 -LauncherBuild`: Die USB-Bridge wird
bei unveränderten Quellen, Build-Rezepten, nativen USB-Bibliotheken,
Python-Interpreter und Paketmetadaten wiederverwendet. Vor der Wiederverwendung
werden sämtliche Dateien gegen das gespeicherte Hash-Manifest geprüft und
`iUsbBridge.exe --check-runtime` ausgeführt. Ein fehlender oder ungültiger Cache
führt zum vollständigen Bridge-Build. Der erste Build braucht daher länger.

Dieser Modus veröffentlicht nur die startbare portable App samt Treiberverwaltung,
ohne das zusätzliche Installer-Paket und ohne EXE-Kompression. Die lokalen EXEs
sind dadurch größer. Bei `-SkipTests` entfallen außerdem die nativen Testprogramme.
Inhaltlich unveränderte erzeugte PID-Dateien behalten ihren Zeitstempel, damit
sie keine erneute C++- und C#-Kompilierung auslösen.
Normale Release-Builds behalten ihre bisherigen Einstellungen.

Bei der Installation wird eine Kopie des Build-Skripts neben dem Launcher
gespeichert. Ältere Branches verwenden diese Kopie mit `-SourceRoot`, sofern
ihr Build-Skript exakt dem bei der Installation bekannten Ausgangsstand entspricht.
Branches mit abweichenden Skripten verwenden ihr eigenes Build-Verfahren.
Die Worktree-Quellen werden dabei nicht verändert.

Installation ohne Öffnen des Fensters:

```powershell
./tools/version-launcher/iPhoneMirrorLauncher.ps1 -RepoPath D:\Projekte\iPhoneMirror -InstallOnly
```

Gezielte Prüfungen:

```powershell
./scripts/test_launcher_build.ps1
./scripts/test_usb_bridge_build_source.ps1
```
