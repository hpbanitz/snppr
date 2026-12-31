# snppr für Mac – Projektstand

Stand: 31.12.2026, Version 1.4.0 (Beta). Neu gegenüber 1.3.1, Vorbild Erweiterung 1.20.0: Linie, Freihand, Symbole (`Symbols.swift`, SVG wörtlich aus `snppr/edit.js`), Buchstaben als Nummern, fünf Breiten, raue Striche und Textmarker (`Rough.swift`, rechnet das Rauschen von `feTurbulence` nach, deshalb gleiches Bild wie im Browser), Farben der snppr-Palette, Vorschau in Originalgröße mit Regler, Leiste nur mit Bildern (`Icons.swift`, Zeichnungen aus `snppr/result.html`) und Menüs für Form, Strich, Farbe und Fläche. Rahmen, Marker und Schwärzen sind ein Vieleck (`Note.kind == .frame`, Ecken in `pts`) mit Kontur und Fläche; `Note.upgraded` wandelt alte Objekte beim Öffnen um. Verwischen und Verpixeln in `Hidden.swift`, nur Mittelwerte kommen ins Bild. Die Ellipse ist ein Vieleck, dessen vier Ecken immer ein Rechteck bleiben. Anders als in der Erweiterung: zweite Zeile mit fertigen Varianten, Gestrichelt, Heller Rand, Symbolen und Zählweise; Zuschneiden als eigener Knopf. Prüfungen `werkzeuge` und `vieleck`. Neue Felder in `Note` sind wahlfrei, damit ältere Aufnahmen lesbar bleiben; gemerkte Vorgaben beginnen neu (`Stil2.`), damit die neuen Farben ankommen. Neu in 1.3.1 gegenüber 1.3.0: Der Mauszeiger in der Auswahl folgt sofort der Stelle unter der Maus (ohne `cursorRects`, Prüfung `zeiger`), und die Übersicht erklärt den alten Eintrag in der Bildschirmfreigabe. Windows und Mac tragen dieselbe Versionsnummer, nur die letzte Stelle darf je nach Korrekturstufe abweichen. 0.9.1 ist nie erschienen, ihr Inhalt steckt hier mit drin. Aus der Erweiterung 1.15.0 übernommen: stehender Rahmen mit Anfassern, feste Größe aus Liste oder getippt, letzten Bereich wiederholen (`Overlay.swift`, `SizeBar.swift`; `LastArea` merkt Bildschirm-UUID, Lage in Punkten, Größe in Bildpunkten). Enter nimmt nur ohne Rahmen den ganzen Bildschirm auf, W wiederholt den letzten Bereich. Prüfung `rahmen`. Neu gegenüber 0.9.0: Videos heißen `snppr-video_JJJJ-MM-TT_HH-MM-SS.mp4`, wie in der Browsererweiterung. Mit gehaltener Wahltaste rastet der Rahmen immer auf eine Standardgröße ein, nie dazwischen, und eine rollende Liste zeigt die Nachbargrößen (`Format.swift`, gleiche Liste und Regeln wie `snppr/picker.js`). Nach einem Abbruch steht die Übersicht wieder da, wenn die Aufnahme dort begann. Fremde Fenster behalten ihre Reihenfolge: `NSApp.hide` holte die zuletzt benutzte normale App nach vorn (nachgestellt mit der Prüfung `vorn`), jetzt wird gezielt das Programm aktiviert, dessen Fenster ohnehin oben liegt.

Eigenständiges Programm für macOS 13 und neuer, Intel und Apple Silicon in einer Datei. Gegenstück zur Windows-App. Testgerät von Hans-Peter: MacBook Pro 16 Zoll, 2019, Intel.

## Aufbau

Swift mit AppKit, keine Fremdbibliotheken, kein Xcode-Projekt. `bauen.sh <Ordner>` übersetzt mit `swiftc` auf einem Mac.

| Datei in `quelle/` | Aufgabe |
|---|---|
| `main.swift` | Start, Menüleiste, Ablauf der Aufnahmen |
| `Settings.swift` | Einstellungen, Befehle, systemweite Tastenkürzel |
| `Capture.swift` | Bildschirm, Fenster und Fensterliste aufnehmen |
| `Overlay.swift` | Eingefrorener Bildschirm zum Auswählen |
| `Notes.swift`, `Canvas.swift`, `Preview.swift` | Objekte, Bildfläche, Vorschaufenster |
| `Symbols.swift`, `Rough.swift`, `Hidden.swift`, `Icons.swift` | Symbole, raue Striche, Verwischen und Verpixeln, Bilder der Leiste |
| `History.swift`, `Shelf.swift`, `Drag.swift` | Letzte Aufnahmen und Herausziehen |
| `Recorder.swift`, `RecorderBar.swift` | Video und Ton, Steuerleiste |
| `Ocr.swift` | Texterkennung von macOS (Vision) |
| `ImageOut.swift` | PNG, JPG, PDF, Zwischenablage |
| `Windows.swift`, `Theme.swift` | Hauptfenster, Einstellungen, Aussehen |

Tests: `test/Tests.swift`, laufen bei jedem Push auf den Zweig `mac-app` auf GitHub (Intel mit macOS 15 und 26, Apple Silicon mit macOS 15), mit echten Tasten- und Mausereignissen.

## Entscheidungen und ihre Gründe

- **Neu geschrieben statt übertragen.** Windows Forms gibt es auf dem Mac nicht; Aussehen, Bedienung und Varianten sind übernommen.
- **Ab macOS 13.** Ältere Fassungen können keinen Systemton ohne Zusatztreiber aufnehmen.
- **Video in zwei Schritten.** `prepare()` startet die Aufnahme und wartet auf das erste Bild, `start()` legt den Nullpunkt fest und schreibt dieses Bild sofort. So fehlt der Anfang nicht.
- **Systemton über einen eigenen Strom**, damit auch bei Fensteraufnahmen der ganze Ton des Macs mitkommt. `excludesCurrentProcessAudio` bleibt aus: Eingeschaltet lieferte macOS 15 und 26 nur Stille für alles, was vor der Aufnahme schon spielte (gemessen).
- **Systemton und Mikrofon in einer Spur.** Browser und Chats spielen sonst nur die erste ab.
- **Kürzel Ctrl+Umschalt+Ziffer.** Cmd+Umschalt+3 bis 5 gehören Apple, Alt+Umschalt+Buchstabe der Browsererweiterung. `RegisterEventHotKey` braucht keine Freigabe.
- **Fenster werden einzeln aufgenommen**, auch verdeckt und mit durchsichtigen Ecken. Menüs kommen aus dem eingefrorenen Bild, weil sie beim Auswählen verschwinden.
- **Alles in sRGB**, sonst sähen Bilder vom P3-Bildschirm eines MacBooks anderswo verfälscht aus.
- **Nur ad hoc signiert.** Folgen: Warnung beim ersten Start, und macOS verlangt die Aufnahme-Freigabe nach jeder neuen Fassung neu. Beides löst das Apple-Entwicklerkonto (99 US-Dollar im Jahr).

## Getestet und nicht getestet

Stand 29.12.2026, Version 0.9.0. Alle Prüfungen laufen auf GitHubs Macs mit echten Tastendrücken und Mausbewegungen gegen die fertige App.

**Bestanden** auf macOS 15 (Intel und Apple Silicon) und macOS 26 (Intel): Bereich, Fenster mit durchsichtigen Ecken und ganzer Bildschirm (Größe und Farbe); Pfeil, Text mit Umlauten, Nummern, Schwärzen, Zuschneiden, Rückgängig; Kopieren; Text kopieren; Video mit vollständigem Anfang (erstes Bild höchstens 26 ms neben der Zeitachse), Systemton links und rechts, Mikrofon, Pause; letzte Aufnahmen und Ziehen in ein anderes Fenster; Einstellungen. Der Speichern-Dialog ist nur auf macOS 15 geprüft.

**1.4.0 (31.12.2026):** alle Teile auf macOS 15 und 26 (Intel) bestanden, dazu `normal`, `ton`, `tonverzug`, `rahmen`, `vorn`, `zeiger` auf Apple Silicon; für `raster`, `werkzeuge` und `vieleck` war dort kein Testrechner frei. Ausnahmen: `tonverzug` auf macOS 26 (Systemton, siehe unten) und einmal je Lauf eine Tonlücke von 22 bis 25 ms auf dem Intel mit macOS 15, die es dort auch bei 0.9.0 und 1.3.0 gab. „Text kopieren“ lieferte dort einmal nichts, in der Wiederholung klappte es.

**Ton, zwei Ursachen für stumme Videos, beide behoben:**
- `excludesCurrentProcessAudio` macht alles stumm, was vor der Aufnahme schon spielte. Deshalb nicht verwenden.
- Kommt der Ton mehr als 0,4 Sekunden verspätet, war an der Stelle schon Stille geschrieben. Jetzt wird bis zu 2,5 Sekunden auf den Ton gewartet. Die Prüfung `tonverzug` baut die App mit einer Sekunde Verzug (`SCHALTER="-D TONVERZUG"`).

**Offen, Systemton unter macOS 26:** In 8 von 33 ausgewerteten Tonproben fehlte der Systemton ganz oder teilweise, obwohl er am Tongerät nachweislich lief (die Prüfung hört dort unabhängig mit). Schon macOS lieferte dabei Stille, snppr schrieb sie nur mit. Unter macOS 15 gab es mit der jetzigen Fassung nur einen einzelnen kurzen Einbruch (Apple Silicon). Vermutlich liegt es an der Überlastung der virtuellen Testrechner; klären kann das nur ein echter Mac. Bleibt ein Video ganz stumm, steht im Fenster danach „Vom Mac kam kein Ton.“ Falls es auch auf einem echten Mac auftritt: Ton über Core Audio Process Taps (ab macOS 14.2) statt über ScreenCaptureKit aufnehmen.

**Nicht geprüft**, weil es dort nicht geht: Retina-Bildschirme, mehrere Bildschirme, echte Lautsprecher und Mikrofone, die Freigabe-Fragen von macOS, die Warnung beim ersten Start, „Beim Anmelden starten“, macOS 13 und 14, Speichern-Dialog auf macOS 26 (hängt dort auch in einem leeren Programm). Nicht geprüft, obwohl möglich: Speichern als JPG und PDF, Kürzel von Hand ändern.

Die Testrechner sind sehr langsam und schwanken. Gleich nach dem Programmstart zieht der Test manchmal schon auf, bevor die Auswahl offen ist (zu sehen in den Bildern 02 und 99); dann fehlen Bild oder Video. Einzelne Fehlschläge erst mit den Bildern im Protokoll vergleichen.

## Offene Punkte

- Lange Aufnahme mit Scrollen und Auswahl von Fensterteilen. Beides braucht zusätzlich die Freigabe „Bedienungshilfen“.
- Signatur und Beglaubigung über ein Apple-Entwicklerkonto.
