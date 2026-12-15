# Code-Review der Visual-Studio-Solution

Stand 15. Dezember 2026 · Version 1.3.8

Geprüft wurden beide Projekte aus [CodexVs2026Extension.sln](CodexVs2026Extension.sln). Für `CodexVsix` lag der Schwerpunkt auf dem Lebenszyklus des App-Servers, den WPF- und WebView2-Integrationen, der Git-/GitHub-Anbindung sowie Einstellungen und Dateisuche. Für `CodexVsix.Tests` habe ich die bestehende Abdeckung gegen die Befunde geprüft. Die drei projektspezifischen WebView-Skripte gehören zum Review. Das unverändert eingebundene OpenAI-WebView-Bundle wurde auf Paketebene geprüft. [Projekt](CodexVsix/CodexVsix.csproj) · [Testprojekt](CodexVsix.Tests/CodexVsix.Tests.csproj) · [Herkunft des Bundles](THIRD-PARTY-NOTICES.md)

**Zuerst den Turn-Abbruch korrigieren.** Die klassische Oberfläche kann einen abgebrochenen Turn bereits lokal abschließen, während der Server ihn noch ausführt. Zwei weitere Befunde sind praktisch nachvollzogen. Ein Git-Dateidiff stellt eine Umbenennung als neue Datei dar, und die WebView zeigt das Ergebnis einer Kontextkomprimierung im falschen Gespräch an.

## Phase 0 · Ausgangsstand sichern

- [x] ✅ Beide Projekte im Release-Testlauf kompiliert. 191 Tests bestanden, 0 fehlgeschlagen, 0 übersprungen.
- [x] ✅ JavaScript-Syntax aller drei projektspezifischen WebView-Skripte mit `node --check` geprüft.
- [x] ✅ Das vorhandene unsignierte Release-VSIX 1.3.8 mit dem Paketprüfskript verifiziert. [Paketprüfskript](scripts/Test-VsixPackage.ps1)
- [x] ✅ Den Git-Umbenennungsfall in einem isolierten temporären Repository und den Gesprächswechsel im JavaScript mit simulierten Host-Nachrichten geprüft.

P1 steht für einen Fehler im Kernablauf, P2 für eine konkrete Fehlfunktion oder ein Risiko für gespeicherten Zustand und P3 für eine Lücke in der Testabsicherung. Die Fundstellen beziehen sich auf den jeweiligen Befund im Ausgangsstand. Die Häkchen dokumentieren die anschließende Umsetzung und Prüfung.

## Phase 1 · Abbruch und Beenden des App-Servers

### R01 · P1 · Der Abbruch kann einen weiterlaufenden Turn als beendet behandeln

`CancelAsync` löst zuerst den CancellationToken aus und ruft danach `CancelActiveTurnAsync` auf. Die Token-Registrierung stößt ihren eigenen `turn/interrupt` an. Sobald dieser Pfad `InterruptRequested` setzt, wertet der zweite Aufruf das Flag als erfolgreichen Interrupt und schließt den lokalen Turn ab. Die Serverantwort kann zu diesem Zeitpunkt noch ausstehen. Wenn der Server den Interrupt ablehnt oder hängen bleibt, greift der Neustart-Fallback im zweiten Aufruf nicht. Die Oberfläche kann wieder Eingaben annehmen, während der vorherige Turn auf dem Server weiterläuft. [WPF-Abbruch, Zeile 1901](CodexVsix/ViewModels/CodexToolWindowViewModel.cs#L1901) · [Token-Registrierung, Zeile 180](CodexVsix/Services/CodexProcessService.cs#L180) · [Abbruch-Fallback, Zeile 245](CodexVsix/Services/CodexProcessService.cs#L245) · [Interrupt, Zeile 1947](CodexVsix/Services/CodexProcessService.cs#L1947)

- [x] ✅ Pro Turn einen gemeinsamen Abbruchvorgang mit begrenzter Wartezeit verwenden. Das Ergebnis des tatsächlichen Interrupts steuert den Fallback. Protokolltests prüfen Bestätigung, Ablehnung, ausbleibende Antwort und einen weiterhin laufenden Turn.
- [x] ✅ Mit einem simulierten JSON-RPC-App-Server geprüft. Bei verzögerter Beendigung blieb der Turn bis zum Abschluss aktiv. Bei Ablehnung oder ausbleibender Antwort wurde der Server ersetzt. Pro Turn ging genau ein Interrupt ab.

### R02 · P2 · Laufende Vorgänge können beim Beenden auf freigegebene Semaphore zugreifen

Beim Beenden schließt `Dispose` den aktiven Turn ab, setzt den Server zurück und gibt beide Semaphore sofort frei. `ExecuteAsync` und `EnsureServerReadyAsync` geben ihre Semaphore jeweils im `finally` zurück. Läuft eine dieser Fortsetzungen erst nach `Dispose`, kann `Release` eine `ObjectDisposedException` auslösen. Wartende und laufende Vorgänge brauchen einen koordinierten Abbau. [Ausführung und Dispose, Zeile 195](CodexVsix/Services/CodexProcessService.cs#L195) · [Serverinitialisierung, Zeile 912](CodexVsix/Services/CodexProcessService.cs#L912) · [Beenden des ViewModels, Zeile 233](CodexVsix/ViewModels/CodexToolWindowViewModel.cs#L233)

- [x] ✅ Neue Vorgänge beim Beenden ablehnen und aktive sowie wartende Vorgänge kontrolliert abschließen, bevor die Semaphore freigegeben werden. Initialisierung und wartende Ausführung sind automatisiert geprüft.
- [x] ✅ Das Beenden während der Initialisierung, eines laufenden Turns und eines wartenden Aufrufs geprüft. Der simulierte Prozess endete und die laufenden sowie wartenden Aufrufe wurden abgebrochen.

## Phase 2 · WebView-Verhalten und gespeicherter Zustand

### R03 · P2 · Chat und Einstellungen können dieselbe automatische Komprimierung anfordern

Das Chatfenster und das Einstellungsfenster erstellen eigene WebView-Bridges zum gemeinsam genutzten Prozessdienst. Jede Bridge legt einen eigenen `CodexWebViewAutoCompactionCoordinator` an und liefert ihm dieselben Servermeldungen. Beide Koordinatoren können für denselben Turn jeweils einen `thread/compact/start` senden. Die Sperre und die Wartefrist gelten nur innerhalb des einzelnen Koordinators. [Chatfenster, Zeile 83](CodexVsix/CodexToolWindow.cs#L83) · [Einstellungsfenster, Zeile 95](CodexVsix/CodexSettingsToolWindow.cs#L95) · [Erzeugung und Registrierung, Zeile 86](CodexVsix/Services/CodexOfficialWebViewBridge.cs#L86) · [Benachrichtigung, Zeile 1776](CodexVsix/Services/CodexOfficialWebViewBridge.cs#L1776)

- [x] ✅ Die Entscheidung über automatische Komprimierung am gemeinsamen Prozessdienst oder einem gemeinsam genutzten Koordinator bündeln. Der Test bestätigt dieselbe Instanz für beide Aufrufe.
- [x] ✅ Im experimentellen Visual Studio 2026 waren Chat und Einstellungen gleichzeitig geladen. Bei einem simulierten Turn mit 95 % Kontextnutzung erhielt der App-Server genau einen Aufruf an `thread/compact/start`.

### R04 · P2 · Komprimierungsstatus eines Gesprächs erscheint in einem anderen Gespräch

Der Host sendet die Gesprächs-ID mit jeder Statusmeldung. Das Verlaufsskript speichert den letzten Komprimierungsstatus global und prüft beim Anzeigen nicht, zu welchem Gespräch er gehört. Im JavaScript-Test mit simulierten Host-Nachrichten war die Schaltfläche für Gespräch B durch die laufende Komprimierung von A deaktiviert. Anschließend erschien in B die Erfolgsmeldung für A. [Statusmeldung des Hosts, Zeile 1081](CodexVsix/Services/CodexOfficialWebViewBridge.cs#L1081) · [Anzeige und Nachrichtenverarbeitung, Zeile 225](CodexVsix/UI/CodexWebview/codex-visual-studio-history-guard.js#L225)

- [x] ✅ Den Status pro Gespräch speichern und beim Anzeigen ausschließlich den Status der angezeigten Gesprächs-ID verwenden.
- [x] ✅ Einen Gesprächswechsel während einer laufenden Komprimierung und eine verspätete Erfolgsmeldung als Regressionstest abdecken.

### R05 · P2 · Mehrere Visual-Studio-Instanzen können WebView-Einstellungen überschreiben

Der Store liest den Benutzerzustand einmal pro Prozess ein und schreibt bei jeder Änderung das vollständige zwischengespeicherte JSON zurück. Zwei Instanzen mit demselben Ausgangsstand können dadurch auch Änderungen an unterschiedlichen Schlüsseln überschreiben, etwa angeheftete Gespräche und das bevorzugte Öffnungsziel. Beide Instanzen verwenden zudem denselben temporären Dateinamen. Das prozesslokale `lock` koordiniert diese Schreibvorgänge nicht. [Laden und Schreiben, Zeile 43](CodexVsix/Services/CodexWebViewStateStore.cs#L43) · [Beispiel angeheftete Gespräche, Zeile 523](CodexVsix/Services/CodexOfficialWebViewBridge.cs#L523)

- [x] ✅ Änderungen prozessübergreifend koordinieren. Unter derselben Sperre den aktuellen Stand laden, die jeweilige Änderung anwenden und die Datei atomar ersetzen.
- [x] ✅ Prüfen, dass unabhängige Änderungen aus zwei Instanzen erhalten bleiben und ein fehlgeschlagener Schreibversuch den zuletzt gültigen Zustand lesbar lässt. Geprüft mit zwei Store-Instanzen und einer für den Austausch gesperrten Datei.

## Phase 3 · Git-Review und Dateisuche

### R06 · P2 · Der Einzeldiff einer Umbenennung zeigt die Datei als neu an

Die Review-Übersicht erkennt Umbenennungen und liefert `previousPath`. Für den Einzeldiff verwendet der Dienst nur den neuen `path`. Damit ist der alte Pfad vor der Rename-Erkennung aus dem Diff ausgeschlossen. In einem temporären Repository lieferte Git für denselben unveränderten Inhalt `R100` in der Übersicht, `new file mode` mit nur dem neuen Pfad und `rename from` sowie `rename to` mit beiden Pfaden. [Pfadauswahl, Zeile 569](CodexVsix/Services/CodexGitService.cs#L569) · [Einzeldiff, Zeile 773](CodexVsix/Services/CodexGitService.cs#L773) · [Rename-Metadaten, Zeile 864](CodexVsix/Services/CodexGitService.cs#L864)

- [x] ✅ Für Einzeldiffs bei Umbenennungen beide Pfade verwenden und das Ergebnis weiterhin dem aktuellen Pfad zuordnen.
- [x] ✅ Eine reine Umbenennung und eine Umbenennung mit Inhaltsänderung durch die Review-Übersicht und den Einzeldiff testen.

### R07 · P2 · Überlappende Dateisuchen können Treffer aus dem vorherigen Arbeitsordner liefern

Wenn ein neuer Index startet, setzt der Dienst `_fileIndexRoot` sofort auf den neuen Ordner. Der bisherige Index und sein Zeitstempel bleiben bis zum Abschluss erhalten. Eine zweite Suche nach dem neuen Ordner kann deshalb den alten Index als frisch zurückerhalten. Das klassische Einstellungsfeld schreibt direkt in `Settings.WorkingDirectory` und umgeht dabei die Invalidierung in `ApplyWorkingDirectory`. Die Dateivorschläge können nach dieser Eingabe Pfade aus dem vorigen Ordner zeigen. [Indexaufbau, Zeile 412](CodexVsix/Services/SolutionContextService.cs#L412) · [Direkte WPF-Bindung, Zeile 1092](CodexVsix/CodexToolWindowControl.xaml#L1092) · [Invalidierung im ViewModel, Zeile 2061](CodexVsix/ViewModels/CodexToolWindowViewModel.cs#L2061)

- [x] ✅ Den veröffentlichten Index immer zusammen mit seinem Ordner speichern und den Zielordner eines laufenden Aufbaus separat führen.
- [x] ✅ Mit zwei temporären Ordnern den ersten Index vorwärmen und zwei parallele Anfragen für den zweiten Ordner prüfen, während dessen Index noch aufgebaut wird.

## Phase 4 · Testlücken schließen und Freigabe prüfen

### R08 · P3 · Quelltextprüfungen decken den UI-Lebenszyklus nur teilweise ab

Mehrere Tests für Renderer-Wechsel, Docking und Wiederherstellung suchen nach Textfragmenten in Implementierungsdateien. Ein passender Aufruf kann im Quelltext stehen, auch wenn ihn der aktuelle Kontrollfluss nicht erreicht. Die Tests hängen zudem davon ab, dass sich die Quelldateien oberhalb des Testausgabeverzeichnisses finden lassen. Strukturprüfungen wie die XAML-Prüfung auf explizite `OneWay`-Bindings haben ein direkt überprüfbares Ziel. Für Renderer-Wechsel und Host-Verhalten fehlt in diesen Tests eine vergleichbare Verhaltensprüfung. [Renderer-Wechsel, Zeile 73](CodexVsix.Tests/CodexToolWindowXamlTests.cs#L73) · [Quelltextsuche, Zeile 238](CodexVsix.Tests/CodexToolWindowXamlTests.cs#L238) · [Bridge-Tests, Zeile 125](CodexVsix.Tests/CodexOfficialWebViewBridgeTests.cs#L125)

- [x] ✅ Für Wechsel, Fallback und Wiederherstellung jeweils beobachtbare Zustandsübergänge und Ereignisse prüfen. Die bestehende Strukturprüfung für XAML-Bindings als solche beibehalten.
- [x] ✅ Die automatisierten Regressionstests aus den Phasen 1 bis 3 zusammen mit der vollständigen Release-Testsuite ausgeführt. 204 Tests bestanden. Das WebView-Skript wurde zusätzlich mit Node.js geprüft.
- [x] ✅ Das Release-VSIX 1.3.8 neu erstellt und die Paketprüfung erfolgreich wiederholt.
- [x] ✅ Im experimentellen Visual Studio 2026 geprüft. Ein laufender Turn blieb bis zur Abbruchbestätigung des simulierten Servers aktiv. Ein simulierter WebView-Ausfall schaltete beide Fenster auf WPF um. Beim Gesprächswechsel blieb der Komprimierungsstatus im tatsächlichen WebView dem richtigen Gespräch zugeordnet.

## Phase 5 · Ergänzungen für Visual Studio und Codex

- [x] ✅ Modellkatalog ergänzt. Der lokale Codex-App-Server lieferte `gpt-6.3-astra`, `gpt-6.2-sol`, `gpt-6.2-astra` und `gpt-6.1-terra` über `model/list`. Bei einer Live-Abfrage gelten die jeweils gemeldeten Modelle und Reasoning-Optionen. [Codex App Server](https://learn.chatgpt.com/docs/app-server#list-models-modellist)
- [x] ✅ Unified Diffs pro Datei in den nativen Visual-Studio-Inline-Vergleich leiten. Geprüft sind die Erzeugung der beiden Ansichten, hinzugefügte und gelöschte Dateien sowie Aktualisierungen ohne Fokuswechsel am Controller. Die Ansicht zeigt die im Patch enthaltenen Codeausschnitte.
- [x] ✅ Rot-grünen Inline-Vergleich mit **Keep** und **Undo** im experimentellen Visual Studio 2026 gesichtet. Die Test-VSIX leitete einen synthetischen Unified Diff durch die reguläre WebView-Bridge. Keep ließ die Beispieldatei unverändert. Undo nahm die gezeigte Änderung zurück. Für bestehende lokale Dateien ist Undo verfügbar, wenn die Datei gespeichert ist und der Rückwärts-Patch noch passt. Hinzugefügte, gelöschte oder umbenannte Dateien lassen sich in der Ansicht prüfen.

**Abschlussprüfung für 1.3.9** · 210 Release-Tests bestanden. Der Node.js-Verlaufstest und die VSIX-Paketprüfung waren erfolgreich. Die bereitgestellte Release-VSIX enthält das reguläre Produkt ohne den temporären Host-Testaufbau.
