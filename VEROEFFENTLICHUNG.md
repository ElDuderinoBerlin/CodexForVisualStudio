# Codex Community Connector veröffentlichen

## 1. Version und Kompatibilität prüfen

- [ ] Eine freie Versionsnummer wählen. Für ein Update im Marketplace muss sie zur vorhandenen Erweiterung passen und höher sein als die dort veröffentlichte Version. Die VSIX-ID für Updates beibehalten. [Microsoft Learn zur Veröffentlichung und zu Updates](https://learn.microsoft.com/en-us/visualstudio/extensibility/visualstudio-extensibility/ship/publish-to-marketplace?view=visualstudio)
- [ ] Die Version mit `./scripts/Set-VsixVersion.ps1 -Version 1.3.10` setzen. `1.3.10` ist ein Beispiel. Die Änderungen an `Directory.Build.props` und `CodexVsix/source.extension.vsixmanifest` sowie den neuen Eintrag in `CHANGELOG.md` prüfen.
- [ ] Anzeigename, Herausgeber, Links und Beschreibung im [VSIX-Manifest](CodexVsix/source.extension.vsixmanifest) und in der [Marketplace-Beschreibung](marketplace/overview.md) prüfen. Das Manifest trägt derzeit den Herausgebernamen Rodrigo Jager. Für ein Update den bestehenden Marketplace-Eintrag verwenden. Bei einer eigenständigen Veröffentlichung die eigene Publisher-ID und die Identität des neuen Eintrags vor dem ersten Upload festlegen.
- [ ] Vor öffentlicher Verteilung die Freigabe für die mitgelieferten Bestandteile prüfen, insbesondere für die eingebettete Codex-WebView, Übersetzungen, Bilder und Logos. Die Herkunft der Bestandteile steht in den [Drittanbieterhinweisen](THIRD-PARTY-NOTICES.md).

## 2. Bauen und prüfen

In einer Visual-Studio-Entwickler-PowerShell im Repository ausführen. Für die Verpackung das vollständige Visual Studio `MSBuild.exe` und das in [global.json](global.json) festgelegte .NET-11-SDK verwenden. Der Git-Hilfsprozess wird als Self-contained-Paket für Windows x64 in die VSIX gepackt. `$version` wird aus dem Quellstand gelesen.

```powershell
[xml]$props = Get-Content Directory.Build.props -Raw
$version = [string]$props.Project.PropertyGroup.Version

dotnet restore CodexVs2026Extension.sln --locked-mode
if ($LASTEXITCODE -ne 0) { throw 'Restore fehlgeschlagen.' }
dotnet test CodexVs2026Extension.sln -c Release --no-restore -p:BuildVsixPackage=false
if ($LASTEXITCODE -ne 0) { throw 'Release-Tests fehlgeschlagen.' }
node --test scripts/tests/webview-compatibility.test.mjs
if ($LASTEXITCODE -ne 0) { throw 'WebView-Kompatibilitätstest fehlgeschlagen.' }
node scripts/Test-WebViewHistoryGuard.cjs
if ($LASTEXITCODE -ne 0) { throw 'WebView-Verlaufstest fehlgeschlagen.' }

msbuild CodexVsix/CodexVsix.csproj /t:Rebuild /m:1 /nr:false `
  /p:Configuration=Release /p:RestoreLockedMode=true /p:BuildVsixPackage=true
if ($LASTEXITCODE -ne 0) { throw 'VSIX-Build fehlgeschlagen.' }
./scripts/Test-VsixPackage.ps1 -VsixPath CodexVsix/CodexVsix.vsix -ExpectedVersion $version -TestGitWorker -TestAppServerWorker
```

- [ ] Die erzeugte `CodexVsix/CodexVsix.vsix` in einer regulären Visual-Studio-Instanz installieren. In einem Git-Testprojekt einen Codex-Turn mit Shell-Änderungen auslösen. Gelöschte Zeilen müssen rot und hinzugefügte grün erscheinen. **Keep** muss den aktuellen Dateiinhalt erhalten, **Undo** den vorherigen Inhalt wiederherstellen und **Redo** die angezeigte Änderung erneut anwenden.
- [ ] Die für das Release vorgesehenen Visual-Studio-Versionen prüfen. Das Paket ist für x64 ausgelegt. Der aktuelle Stand und die Ergebnisse der regulären Installation stehen im [Code-Review](CODE-REVIEW.md#prüfung-der-regulären-visual-studio-installation).

Falls beim Doppelklick auf die `.vsix` ein Konsolenfenster erscheint, `VSIXInstaller.exe` aus `Common7/IDE` der Visual-Studio-Installation direkt mit dem Pfad zur VSIX starten. Auf diesem Rechner gibt es dafür die Verknüpfung `artifacts/CodexVsix installieren.lnk`. Der normale Installationsdialog bleibt verfügbar. [Microsoft Learn zum VSIX-Installer](https://learn.microsoft.com/en-us/archive/msdn-magazine/2017/august/visual-studio-creating-extensions-for-multiple-visual-studio-versions)

## 3. VSIX über GitHub bereitstellen

- [ ] Den geprüften Stand committen und nach der vereinbarten Fünferregel pushen. Sobald der [Push-Workflow](.github/workflows/vsix-push-release.yml) im gepushten Branch enthalten ist, baut und prüft GitHub Actions die VSIX bei jedem Branch-Push. Im Repository müssen Actions aktiviert sein und das Workflow-Token muss Releases anlegen dürfen.
- [ ] Nach erfolgreichem Workflow unter [GitHub Releases](https://github.com/ElDuderinoBerlin/CodexForVisualStudio/releases) den Vorabrelease `vsix-v<VERSION>-<RUN_ID>` öffnen. Unter **Assets** liegt `Codex-Community-Connector-<VERSION>.vsix`. Die Release-Beschreibung enthält Branch, Commit und SHA-256. Der Download ist ein unsignierter Testbuild. [GitHub CLI zum Erstellen eines Releases](https://cli.github.com/manual/gh_release_create)
- [ ] Für eine stabile Freigabe auf dem getesteten Commit `git tag -a "v$version" -m "Codex Community Connector $version"` ausführen und den Tag mit `git push origin "refs/tags/v$version"` veröffentlichen. Falls GitHub für diesen Tag keinen Release anlegt, unter **Releases → Draft a new release** den vorhandenen Tag auswählen, die Versionshinweise eintragen und die geprüfte VSIX hochladen. Im stabilen Release die VSIX unter **Assets** kontrollieren. [GitHub-Dokumentation zu Releases](https://docs.github.com/en/repositories/releasing-projects-on-github/managing-releases-in-a-repository)

## 4. Im Visual Studio Marketplace veröffentlichen

- [ ] Mit einem Microsoft-Konto im [Marketplace-Publisherportal](https://marketplace.visualstudio.com/manage) anmelden. Den Herausgeber des bestehenden Eintrags auswählen oder einen Publisher für einen eigenen Eintrag anlegen. [Microsoft Learn zur Publisher-Verwaltung](https://learn.microsoft.com/en-us/visualstudio/extensibility/visualstudio-extensibility/ship/publish-to-marketplace?view=visualstudio)
- [ ] Beim ersten Upload im Publisherportal eine **Visual Studio**-Erweiterung anlegen. Bei einem vorhandenen Eintrag unter **Manage → Add version** die neue Version hinzufügen. Die geprüfte `.vsix` hochladen und die erkannte Version, VSIX-ID, Zielversionen und Architektur prüfen. Beschreibung, Symbol und Links im Eintrag kontrollieren. [Microsoft Learn zum Upload](https://learn.microsoft.com/en-us/visualstudio/extensibility/visualstudio-extensibility/ship/publish-to-marketplace?view=visualstudio)
- [ ] Nach erfolgreicher Validierung den ersten Eintrag öffentlich machen oder das Update veröffentlichen. Danach in Visual Studio unter **Extensions → Manage Extensions** nach dem Eintrag suchen und eine Neuinstallation oder ein Update verifizieren. [Microsoft Learn zur Installation](https://learn.microsoft.com/en-us/visualstudio/extensibility/visualstudio-extensibility/ship/publish-to-marketplace?view=visualstudio)

## Signierung

Für den Marketplace-Upload ist eine eigene VSIX-Signatur optional. Microsoft signiert Erweiterungen bei der Veröffentlichung über den Marketplace. Bei einer signierten VSIX für den Direktdownload aus GitHub bleibt die eigene Signatur am Paket. Für eine eigene Signatur ein Codesignaturzertifikat einer öffentlichen Zertifizierungsstelle und Microsoft Sign CLI verwenden. Der Marketplace akzeptiert keine mit selbst ausgestellten Zertifikaten signierten VSIX-Dateien. Nach einer eigenen Signierung die Paketprüfung mit `-RequireSignature` ausführen. [Microsoft Learn zur VSIX-Signierung](https://learn.microsoft.com/en-us/visualstudio/extensibility/visualstudio-extensibility/ship/sign-vsix-packages?view=visualstudio) · [Microsoft Learn zur Marketplace-Sicherheitsprüfung](https://learn.microsoft.com/en-us/visualstudio/ide/finding-and-using-visual-studio-extensions?view=visualstudio)

Für die manuelle Veröffentlichung per Kommandozeile gibt es [Publish-Marketplace.ps1](scripts/Publish-Marketplace.ps1). Das Skript nimmt die Publisher-ID, den internen Namen und die VSIX-Datei entgegen. Die Authentifizierung hängt von der installierten `VsixPublisher.exe` ab. Microsoft dokumentiert Browseranmeldung ab Visual Studio 18.13 und Trusted Publishing für eine spätere Marketplace-Automatisierung. [Microsoft Learn zur Marketplace-CLI](https://learn.microsoft.com/en-us/visualstudio/extensibility/walkthrough-publishing-a-visual-studio-extension-via-command-line?view=visualstudio)
