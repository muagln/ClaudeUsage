# Claude Usage – Statusleiste

Android-App (ab Android 8), die die Claude-Nutzungslimits dauerhaft oben in der Statusleiste neben der Uhr anzeigt.
Die Zahl ist ein selbst gezeichnetes Benachrichtigungs-Icon, z. B. `42` für 42 % des 5-Stunden-Limits.
In der aufgeklappten Benachrichtigung stehen Session-, Wochen- und gegebenenfalls Opus-Limit mit Reset-Zeit, außerdem ein Button „Aktualisieren“.

## Bauen
- **GitHub:** Ordner in ein Repo pushen. Der Workflow `.github/workflows/build.yml` baut das APK und lädt es als Artefakt `ClaudeUsageBar-debug-apk` hoch.
- **Android Studio:** Ordner öffnen und *Run* drücken, oder `./gradlew assembleDebug` ausführen (→ `app/build/outputs/apk/debug/app-debug.apk`).

## Zugangsschlüssel
Die App braucht **einen** dieser beiden Schlüssel:
1. **claude.ai-Cookie `sessionKey`** (`sk-ant-sid…`): Am PC auf claude.ai einloggen, dann DevTools → Application → Cookies → `sessionKey` kopieren.
2. **Claude-Code-OAuth-Token** (`sk-ant-oat…`): Steht in `~/.claude/.credentials.json` (`accessToken`), auf macOS im Schlüsselbund. Dieser Token läuft nach einigen Stunden ab.

Die App fragt dieselben internen Endpunkte ab wie claude.ai (Einstellungen → Nutzung) bzw. Claude Code (`/usage`).
Diese Endpunkte sind nicht offiziell dokumentiert und können sich ändern.
Der Schlüssel liegt unverschlüsselt in den privaten App-Einstellungen und wird nur an claude.ai bzw. api.anthropic.com gesendet.

## Tipps
- Den Button „Akku-Optimierung abschalten“ drücken, sonst bremsen manche Hersteller die Aktualisierung aus.
- Das Icon zeigt `!` bei einem Fehler (Details in der App) und `…` während des ersten Abrufs.

---

# Windows 11 – Anzeige neben der Uhr

Im Ordner `windows/ClaudeUsageTray` liegt ein kleines Windows-Programm in C# mit .NET 8 und WinForms.
Es zeigt **zwei Zahlen im Infobereich neben der Uhr**:

| Icon | Bedeutung |
|------|-----------|
| linke Zahl | 5-Stunden-Limit in % |
| rechte Zahl | Wochen-Limit in % |

- Unter jeder Zahl ist ein kleiner Balken. Ab 70 % wird die Zahl gelb, ab 90 % rot.
- **Maus darüber:** Prozent und Reset-Zeit. **Linksklick:** Übersicht mit allen Limits, inklusive Opus/Woche. **Doppelklick:** sofort aktualisieren.
- **Rechtsklick:** Aktualisieren, claude.ai-Nutzungsseite öffnen, Zugangsschlüssel, *Mit Windows starten*, Beenden.
- Aktualisiert sich alle 5 Minuten und nach dem Aufwachen aus dem Standby.

## Zugangsschlüssel
- **Standard:** Ist Claude Code auf dem PC eingeloggt, liest das Programm den Token automatisch aus
  `%USERPROFILE%\.claude\.credentials.json`. Dazu muss nichts eingetragen werden.
  Diesen Token erneuert Claude Code selbst. Läuft er ab, während Claude Code länger nicht benutzt wurde, zeigt das Icon `!`.
- **Alternativ:** Unter *Rechtsklick → Zugangsschlüssel …* den claude.ai-Cookie `sessionKey` (`sk-ant-sid…`) eintragen.
  Er hält deutlich länger. Gespeichert wird er unverschlüsselt in `%APPDATA%\ClaudeUsageTray\config.json`.

## Icons dauerhaft neben der Uhr anzeigen
Windows 11 versteckt neue Tray-Icons zunächst im Überlauf (`^`). So holt man sie heraus:
**Einstellungen → Personalisierung → Taskleiste → Andere Symbole der Taskleiste → „ClaudeUsageTray“ einschalten** (beide Einträge).
Alternativ die Icons aus dem `^`-Menü auf die Taskleiste ziehen.

## Bauen
- **GitHub:** Der Workflow `.github/workflows/windows.yml` baut eine eigenständige `ClaudeUsageTray.exe`, für die kein .NET installiert sein muss.
  Sie liegt danach als Artefakt `ClaudeUsageTray-win-x64` bereit.
- **Lokal** (.NET 8 SDK):
  ```
  dotnet publish windows/ClaudeUsageTray -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o out
  ```
