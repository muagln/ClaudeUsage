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
