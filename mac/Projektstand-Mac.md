# snppr für Mac – Projektstand

Stand: 29.12.2026, Version 0.9.0 (Vorabfassung)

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

ERGEBNIS

## Offene Punkte

- Lange Aufnahme mit Scrollen und Auswahl von Fensterteilen. Beides braucht zusätzlich die Freigabe „Bedienungshilfen“.
- Signatur und Beglaubigung über ein Apple-Entwicklerkonto.
