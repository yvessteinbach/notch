# Notch

Eine kleine «Dynamic Island» für Windows 11, inspiriert von Droppy. Nur für den persönlichen Gebrauch.

- **Leiste**: Datum, Uhrzeit und Akku (grün, orange im Stromsparmodus, rot unter 10 %, Blitz am Netz)
- **Start**: laufende Musik steuern (Spotify, Browser usw.), sechs Widgets im 2x3-Raster
  - Freier Platz: Klick auf «+» öffnet die Auswahl mit Widgets und allen installierten Apps
  - Lange drücken oder Rechtsklick auf ein Widget startet das Bearbeiten: Erst dann erscheinen Kreuz und Griff. «Fertig», nochmals Rechtsklick oder Schliessen beendet es
  - Ziehen verschiebt ein Widget und tauscht es mit dem, was dort liegt. Das kleine Kreuz entfernt es
  - Am Bogen in der Ecke (oder an einer Kante) ziehen vergrössert ein Widget, bis zu 3x2 Kacheln. Grössere zeigen mehr, das Datum zum Beispiel einen Monatskalender. Die anderen rücken nach; ist das Raster voll, geht es nicht
- **Claude und ChatGPT**: Klick auf das Widget öffnet einen Chat mit der installierten Claude- oder Codex-CLI. Beide Gespräche laufen unabhängig voneinander
  - Der Ring zeigt, wie viel vom 5-Stunden-Limit verbraucht ist, ab zwei Kacheln stehen 5 Stunden und Woche da. Orange ab 75 %, rot ab 90 %
  - Punkt: grün heisst, eine Session arbeitet, orange heisst, sie wartet oder es gibt eine neue Antwort. Wird eine längere Arbeit fertig, meldet sich die Notch
- **Lautstärke**: Klick schaltet stumm, Mausrad ändert die Lautstärke
- **System-Anzeigen**: Lautstärke, Helligkeit, Akku, Feststelltaste und Wechsel des Audiogeräts erscheinen kurz in der Notch (abschaltbar über das Taskleisten-Symbol)
- **Ablage**: Dateien hineinziehen, später anderswo herausziehen, als ZIP packen
- **Kopiert**: die letzten 50 kopierten Texte, Bilder und Dateien (Strg+Alt+V)
- **Fokus**: Timer, eingeklappt sichtbar

Bedienung: Maus an den oberen Bildschirmrand in die Mitte. Einstellungen und Beenden über das Symbol in der Taskleiste.

## Bauen

    dotnet publish -c Release -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o dist

## Prüfen

    dist\Notch.exe --selftest ORDNER

Mit `--ton` am Ende wird stattdessen nur die Welle mit dem echten Pegel gezeichnet (Musik muss laufen).

Schreibt `result.txt` und ein Bild von jedem Zustand in den Ordner. Mit `--claude` oder `--chatgpt` am Ende wird zusätzlich ein echtes Gespräch mit der CLI geführt. Nicht mehrere gleichzeitig starten, sonst scheitern Prüfungen an den Wartezeiten.

## Gut zu wissen

- Die Ablage speichert nur Verweise. Originale werden nie verschoben oder gelöscht.
- Der Zwischenablage-Verlauf bleibt im Arbeitsspeicher und ist nach dem Beenden weg. Inhalte, die Passwortmanager als privat markieren, werden übersprungen.
- Claude läuft mit deinem Login und deinen CLI-Einstellungen. Nachfragen für Freigaben gibt es im Popup nicht: Was nicht schon erlaubt ist, wird abgelehnt. «Im Terminal öffnen» führt dasselbe Gespräch in der vollen CLI weiter.
- ChatGPT läuft über «codex app-server» mit dem Konto aus `codex login`. Im Benutzerordner darf es nur lesen, in einem gewählten Ordner gilt die Einstellung der Codex-CLI. Nachfragen werden auch hier abgelehnt.
- Limits und Status kommen aus den CLIs und verbrauchen nichts: bei Claude über `get_usage` im Steuerprotokoll und `~/.claude/sessions`, bei ChatGPT über `account/rateLimits/read` und die Protokolle in `~/.codex/sessions`. Ob Codex auf eine Freigabe wartet, steht dort nicht, es gilt dann als arbeitend.
- Notch fängt die Lautstärketasten ab, damit Windows nicht zusätzlich seine eigene Anzeige zeigt. Im Vollbild gehören sie wieder Windows. Die Anzeige von Windows für die Helligkeit lässt sich nicht unterdrücken.
- Einstellungen und Protokoll liegen in `%USERPROFILE%\.notch`.
