# Codex Community Connector für Visual Studio

Diese VSIX verbindet den lokal installierten Codex CLI mit Visual Studio 2022 und 2026. Chat, Projektkontext und Dateivergleiche sind direkt in der IDE verfügbar. Dieses Repository ist ein eigenständiger Community-Fork des [Originalprojekts](https://github.com/rodrigojager/codex-visual-studio-extension).

**Author:** [Rodrigo Jager](https://rodrigojager.com/)

**Copyright © 2026 Rodrigo Jager** · [MIT-Lizenz](LICENSE)

## Was sich im Fork geändert hat

- **Nativer Inline-Diff.** Gelöschte Zeilen erscheinen rot und hinzugefügte grün. Bei Shell-Änderungen in einem Git-Worktree vergleicht der Host den Dateistand vor und nach dem Codex-Turn. **Keep** behält den aktuellen Stand. **Undo** nimmt den gezeigten Patch der gewählten Datei zurück. **Redo** wendet ihn in derselben Ansicht erneut an. Vorhandene lokale Änderungen sind Teil des Ausgangsstands.
- **Separater .NET-11-Prozess.** Der mitgelieferte Worker startet und überwacht den lokalen Codex App Server, leitet dessen JSON-RPC-Daten und Fehlermeldungen über lokale Standardstreams weiter und beendet bei geschlossenem Host-Eingang den Prozessbaum. Ein eigener Aufruf desselben Workers erstellt die Git-Snapshots mit temporärem Index und Objektspeicher.
- **Weniger Arbeit bei großen Änderungen.** Der Vergleich lädt den gewählten Dateiausschnitt bei Bedarf und bündelt Live-Aktualisierungen. Die Git-Review-Suche verarbeitet Mehrdateien-Diffs in einem Sammelaufruf. Die `@`-Suche hält beim Scan nur die besten 30 Treffer vor.
- **Flüssigerer Chat.** Lokaler Verlauf wird gestaffelt geladen. Identische WebView-Einstellungen lösen keine Dateiersetzung aus. Der klassische Bildpicker bereitet Anhänge im Hintergrund vor und verwendet unveränderte Bilddaten beim Versand wieder.

Messergebnisse, Prüfschritte und der Stand des manuellen Tests in der regulären Visual-Studio-Instanz stehen im [Code-Review](CODE-REVIEW.md) und im [Architekturplan](PLAN.md). Die Versionshistorie steht im [Changelog](CHANGELOG.md).

## Architektur

```mermaid
flowchart LR
    Host["Visual Studio · VSSDK-Host · .NET Framework 4.7.2"]
    ServerWorker[".NET-11-Worker · App-Server-Betrieb"]
    Server["Lokaler Codex CLI · app-server"]
    GitWorker[".NET-11-Worker · Git-Snapshots"]
    Git["Git-Worktree"]
    Host <-->|JSON-RPC| ServerWorker
    ServerWorker <-->|Standardstreams| Server
    Host -->|Vorher-Nachher-Vergleich| GitWorker
    GitWorker --> Git
```

Der VSSDK-Host verwaltet WebView, Editor-Kontext, native Vergleichsansicht und Bestätigungsdialoge. Der Worker wird self-contained für Windows x64 in die VSIX gepackt. Er bringt seine .NET-11-Runtime mit. Die Versionswahl, Anmeldung und Provider-Konfiguration kommen aus dem lokalen Codex CLI. [Microsoft Learn zum Visual-Studio-Erweiterungsmodell](https://learn.microsoft.com/en-us/visualstudio/extensibility/visualstudio-extensibility/how-it-works/models/extensibility-models?view=visualstudio)

## Installieren und verwenden

1. Visual Studio 2022 oder 2026 für x64 mit Core Editor verwenden. Der klassische Erweiterungshost benötigt .NET Framework 4.7.2 oder neuer.
2. Codex CLI lokal installieren und mit `codex --version` prüfen. Anschließend `codex login` verwenden oder den gewünschten Provider in der lokalen Codex-Konfiguration einrichten. Für den Shell-Diff muss `git` verfügbar sein.
3. Die `.vsix` unter [GitHub Releases](https://github.com/ElDuderinoBerlin/CodexForVisualStudio/releases) herunterladen und installieren. Die [Veröffentlichungsanleitung](VEROEFFENTLICHUNG.md) beschreibt auch den direkten Start des VSIX-Installers, falls beim Öffnen eine Konsole erscheint.
4. In Visual Studio **View → Codex Community Connector** öffnen. Über den Projektmappen-Explorer lässt sich eine Datei als Kontext hinzufügen. Die `@`-Suche fügt Dateireferenzen ein. Bilder können über den Dateipicker oder die Zwischenablage angehängt werden.

Die Erweiterung verwendet die Anmeldung und Provider-Konfiguration des aktuellen Windows-Benutzers. Ihre Einstellungen liegen unter `%LOCALAPPDATA%\CodexVsix`, die Codex-Sitzungen im Codex-Benutzerverzeichnis. Optionale Diagnoseprotokolle sind standardmäßig deaktiviert.

## Bauen und veröffentlichen

Vorausgesetzt sind Visual Studio MSBuild mit VSSDK, Node.js und das in [global.json](global.json) festgelegte .NET SDK. Die Befehle laufen in einer Visual-Studio-Entwickler-PowerShell im Repository.

```powershell
dotnet restore CodexVs2026Extension.sln --locked-mode
dotnet test CodexVs2026Extension.sln -c Release --no-restore -p:BuildVsixPackage=false
node --test scripts/tests/webview-compatibility.test.mjs
node scripts/Test-WebViewHistoryGuard.cjs
msbuild CodexVsix/CodexVsix.csproj /t:Rebuild /m:1 /p:Configuration=Release /p:BuildVsixPackage=true
./scripts/Test-VsixPackage.ps1 -VsixPath CodexVsix/CodexVsix.vsix -TestGitWorker -TestAppServerWorker
```

Der [Push-Workflow](.github/workflows/vsix-push-release.yml) baut und prüft die VSIX und hängt sie als Vorabrelease an den jeweiligen Branch-Push. Versionierung, Signierung und Marketplace-Upload sind in der [Veröffentlichungscheckliste](VEROEFFENTLICHUNG.md) beschrieben.

## Herkunft und Lizenz

Der Originalcode stammt von [Rodrigo Jager](https://rodrigojager.com/) und steht unter der [MIT-Lizenz](LICENSE). Die [Mitwirkenden](CONTRIBUTORS.md), die Herkunft der [eingebetteten WebView](CodexVsix/UI/CodexWebview/SOURCE.md) und die [Drittanbieterhinweise](THIRD-PARTY-NOTICES.md) sind separat dokumentiert. Die Lizenz und Hinweise der .NET-Runtime liegen beim Worker in der VSIX.
