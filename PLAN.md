# Plan für den nativen Inline-Diff und den Git-Hilfsprozess

## Architektur

- Der VSSDK-Host läuft im Visual-Studio-Prozess auf .NET Framework 4.7.2. Er verwaltet die Verbindung zum Codex-App-Server, den nativen Vergleich und die Aktionen Keep, Undo und Redo. Die Visual-Studio-Editor-APIs bleiben im Host. [Microsoft Learn zum Erweiterungsmodell](https://learn.microsoft.com/en-us/visualstudio/extensibility/visualstudio-extensibility/how-it-works/models/extensibility-models?view=visualstudio)
- `CodexGitWorker` läuft als separater .NET-11-Prozess. Die VSIX enthält ihn self-contained für Windows x64 unter `git-worker/CodexGitWorker.exe`. Das Build-SDK steht in [global.json](global.json). [Microsoft Learn zu Self-contained- und Single-file-Builds](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/)
- Vor einem Codex-Turn hält der Worker den Zustand des Git-Worktrees fest. Nach einem erfolgreich beendeten Turn mit Shell-Befehl vergleicht er diesen Zustand mit dem aktuellen Worktree. Git-Index und neu erzeugte Git-Objekte liegen in einem temporären Verzeichnis. Der Worker übermittelt den Patch lokal an den Host.
- Der Vergleich berücksichtigt vorhandene lokale Änderungen im Ausgangszustand. Er erscheint bei erkannten Textänderungen im Git-Worktree. Ignorierte Dateien, Änderungen außerhalb des Worktrees und überlappende Codex-Turns im selben Worktree sind ausgenommen. Gleichzeitige manuelle Dateispeicherungen können im Vergleich landen, weil der Worker Dateizustände vergleicht. Die rot-grüne Ansicht bleibt bei Undo und Redo geöffnet. Beide Aktionen prüfen vor der Anwendung, ob der gespeicherte Dateistand zum Patch passt. Keep schließt die Ansicht und behält den aktuellen Dateistand.

## Phasen

- [x] ✅ `turn/started`, `item/completed` mit Shell-Befehl und `turn/completed` simuliert. Der Host forderte automatisch genau einen Patch mit den Änderungen seit Turn-Beginn an. Der Patch enthielt die vorhandene lokale Änderung als Ausgangszustand und war für Undo geeignet.
- [x] ✅ .NET-11-Worker als Self-contained-EXE für Windows x64 gebaut und direkt aus VSIX 1.3.10 gegen ein temporäres Git-Repository geprüft. Der Test bestätigt den Patch ab Turn-Beginn und einen unveränderten Git-Index. Die Tests für Undo und Redo mit LF und CRLF sind bestanden. Die VSIX enthält die Lizenzdateien des gebündelten Runtime-Pakets.
- [x] ✅ Geprüfte VSIX 1.3.10 unter `artifacts/CodexVsix.vsix` abgelegt. Die Kopie hat denselben SHA-256-Wert wie das Build-Paket. Der vorbereitete GitHub-Push-Workflow baut und prüft das Paket vor der Veröffentlichung als Vorabrelease.
- [ ] In der regulären Visual-Studio-Instanz einen Codex-Turn mit Shell-Änderungen auslösen. Prüfen, ob der Inline-Diff von selbst erscheint, gelöschte Zeilen rot und hinzugefügte grün zeigt. Keep an einer Beispieldatei prüfen. An der anderen Undo, Redo und erneut Undo ausführen und die Dateistände vergleichen. [Code-Review](CODE-REVIEW.md#prüfung-der-regulären-visual-studio-installation)
