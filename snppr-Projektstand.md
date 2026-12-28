# snppr – Projektstand

Stand: 28.12.2026, Version 1.5.1

snppr ist eine selbst gebaute Erweiterung für Chrome und Brave (Manifest V3). Sie ersetzt die Aufnahmefunktion von FuseBase: Screenshots von ganzen Seiten, Bereichen und einzelnen Elementen sowie Videoaufnahmen. Sie wird als entpackte Erweiterung geladen, nicht über den Web Store.

Der Name „snppr“ (klein geschrieben) hat Hans-Peter am 28.12.2026 festgelegt; bis Version 1.4 hieß das Projekt „Seitenfang“. Eine Websuche fand keine Software dieses Namens; gesprochen klingt er wie „Snapper“, eine bestehende Screenshot-Erweiterung im Chrome Web Store. Markenregister und Domains sind nicht geprüft.

## Funktionen

| Funktion | Kürzel | Verhalten |
|---|---|---|
| Ganze Seite | Alt+Umschalt+F | Scrollt die Seite ab und setzt die Abschnitte zusammen. Liegt ein Overlay mit eigenem Scrollbereich darüber, wird dieses komplett aufgenommen. |
| Bereich auswählen | Alt+Umschalt+S | Rechteck aufziehen; am Fensterrand scrollt die Seite mit. |
| Seitenelement auswählen | Alt+Umschalt+E | Element anklicken. Pfeil hoch wählt das umgebende Element, Pfeil runter geht zurück. Ein Fenster mit Scrollbereich wird samt komplettem Inhalt aufgenommen; Umschalt+Klick nimmt es nur so auf, wie es zu sehen ist. |
| Sichtbarer Bereich | nicht vorbelegt | Nur der aktuelle Ausschnitt. |
| Video starten/beenden | Alt+Umschalt+V | Öffnet den Aufnahme-Tab (dort Enter zum Starten) bzw. beendet die laufende Aufnahme. |
| Video Pause/Weiter | nicht vorbelegt | |

Nach einem Screenshot öffnet sich ein Tab mit Vorschau und den Ausgaben PNG, JPG, PDF als eine lange Seite, PDF auf A4-Seiten und Zwischenablage. Aufbewahrt werden die letzten 10 Aufnahmen, lokal im Browser.

Video: Tab, Fenster oder ganzer Bildschirm, wahlweise mit Ton und Mikrofon, als MP4 (H.264) oder WebM, Qualität in drei Stufen. Auf Wunsch ein schwebendes Steuerfenster mit Zeit, Pause und Beenden.

## Dateien

| Datei | Aufgabe |
|---|---|
| `manifest.json` | Berechtigungen `activeTab`, `scripting`, `unlimitedStorage`; Tastenkürzel |
| `background.js` | Service Worker: Auslöser, Bildschirmaufnahmen, Zusammensetzen der Streifen, Ablage, Öffnen des Aufnahme-Tabs |
| `engine.js` | Läuft in der Seite: Scrollbereich finden, Seite vorbereiten, schrittweise scrollen, wiederherstellen |
| `picker.js` | Läuft in der Seite: Auswahl-Overlay für Bereich und Element |
| `popup.html`, `popup.js` | Menü hinter dem Symbol |
| `result.html`, `result.js` | Vorschau, Speichern, PDF-Erzeugung ohne Fremdbibliothek |
| `recorder.html`, `recorder.js` | Videoaufnahme und schwebende Steuerung |
| `db.js` | IndexedDB-Ablage der Screenshots |
| `icons/` | Symbol „Schnapper“ in 16, 32, 48 und 128 px |
| `LIESMICH.txt` | Installation und Bedienung |

## Wie die Screenshot-Aufnahme arbeitet

1. `engine.js` bestimmt den Scrollbereich: die Seite selbst oder ein Element mit eigenem Scrollen.
2. Mitlaufende (sticky) Elemente werden für die Dauer der Aufnahme auf ihren normalen Platz gesetzt, damit sie nicht in jedem Abschnitt erneut erscheinen.
3. Fixierte Elemente werden eingeteilt: obere sind nur im ersten Abschnitt sichtbar, untere nur im letzten.
4. Der Bereich wird einmal durchgescrollt, damit nachladende Inhalte erscheinen.
5. Schrittweise scrollen; nach jedem Schritt nimmt `background.js` das Fenster mit `chrome.tabs.captureVisibleTab` auf und übernimmt den passenden Streifen.
6. Am Ende werden alle Änderungen an der Seite und die Scrollposition zurückgesetzt.

Sonderfälle:

- **Ausschnitt liegt ganz im Fenster:** eine Aufnahme, zuschneiden; die Seite wird nicht angefasst.
- **Overlay mit eigenem Scrollen** (Erkennung in `findMain`): Scrollbereich in der Fenstermitte, der mindestens 40 % des Fensters bedeckt und in einem fixierten Element liegt, oder die Seite selbst scrollt nicht. Der Seitenkopf darüber kommt mit aufs Bild.
- **Fenster im Fenster:** Enthält das gewählte Element einen Scrollbereich (`innerScroller`, der größte mit mindestens halber Elementbreite), wird der Rahmen oberhalb und unterhalb des Scrollbereichs mit aufgenommen und der Inhalt dazwischen ausgerollt.
- **Shadow-DOM:** Elementsuche und Elternkette gehen durch offene Shadow-Roots.

## Entscheidungen und ihre Gründe

- **Kein Debugger-Verfahren.** Version 1.0 nahm über `chrome.debugger` mit `captureBeyondViewport` in Kacheln auf. Gemessen: Chrome stellt das Fenster dabei ab der zweiten Kachel kurz auf 1×1 Pixel. Seiten mit JavaScript-Layout ordnen sich dann falsch an. Außerdem wurden Overlays mit eigenem Scrollen nicht erfasst. Seit 1.1 deshalb Scrollen und Zusammensetzen; die Debugger-Berechtigung ist entfallen.
- **Tempo.** Der Browser erlaubt zwei Bildschirmaufnahmen pro Sekunde; daher 550 ms Abstand je Abschnitt.
- **Große Aufnahmen.** Über 65.000 px Kantenlänge oder 240 Mio. Bildpunkte wird verkleinert, mit Hinweis in der Vorschau.
- **MP4 direkt.** Der Browser schreibt MP4 selbst, ein Konverter ist nicht nötig. Angeboten wird nur, was `MediaRecorder` unterstützt.
- **Bitrate nach Bildgröße.** Fest 5 Mbit/s ergaben sichtbare Blockartefakte. Jetzt Bildpunkte × 30 × Faktor (0,1 / 0,2 / 0,35), begrenzt auf 4 bis 60 Mbit/s; bei Full HD und „Hoch“ 12,4 Mbit/s.
- **Schwebende Steuerung** über Document Picture-in-Picture. Freigabe und Steuerfenster müssen im selben Klick angestoßen werden, erst die Freigabe, dann das Fenster.
- **Video-Start braucht eine Eingabe im Aufnahme-Tab.** Deshalb öffnet das Kürzel nur den Tab; Enter startet.
- **Symbol „Schnapper“.** Fisch, der ein Stück Bildschirm schnappt; Motiv und Farbe Petrol hat Hans-Peter am 28.12.2026 gewählt. 16 und 32 px sind eigens vereinfacht gezeichnet und dürfen nicht aus der großen Fassung verkleinert werden. In der Leiste ohne Kachel (#0E9AA0), bei 128 px mit Kachel (#0B7F86, Fisch #FFF3DC, Happen #FFB52E).
- **Tastenkürzel.** Chrome lässt höchstens vier vorbelegte zu. Im Test wurden Alt+Umschalt+R und Alt+Umschalt+A nicht vergeben, Alt+Umschalt+V schon.

## Getestet und nicht getestet

Getestet wird in der Arbeitsumgebung mit Chrome for Testing 159 und Playwright an nachgebauten Seiten mit Overlays, inneren Scrollbereichen und Shadow-DOM.

- **Bestätigt durch Hans-Peter am echten Rechner:** Screenshots einschließlich Fenster im Fenster (Version 1.2); Videoaufnahme grundsätzlich (Version 1.3); Version 1.4 geprüft, „alles ok“ (28.12.2026, ohne Aufschlüsselung nach Einzelfunktionen).
- **Im Testbrowser geprüft:** ganze Seite mit sticky Kopf und fixierter Fußleiste, Overlay im Shadow-DOM, Fenster mit innerem Scrollbereich, Element- und Bereichsauswahl, PNG-Download, beide PDF-Varianten (mit Version 1.0), Videokette mit Ersatzquelle, schwebende Steuerung, Pause, Beenden über das Symbol.
- **Im Testbrowser geprüft (Version 1.5.1):** Erweiterung lädt, Symbol erscheint in der Leiste, auf der Erweiterungsseite und in den Tabs von Vorschau und Video. Aufnahmefunktionen wurden nicht erneut geprüft, ihr Code ist unverändert.
- **Im Testbrowser nicht prüfbar bzw. nicht einzeln bestätigt:** Zwischenablage, JPG-Export, PDF-Export seit 1.1, Ton und Mikrofon, Pause per Tastenkürzel.

Grenzen der Testumgebung, die man kennen muss:

- `activeTab` lässt sich ohne echten Klick nicht erteilen. Für Tests gibt es eine Kopie der Erweiterung mit `host_permissions: ["<all_urls>"]`; ausgeliefert wird ohne.
- Die Bildschirmfreigabe startet dort nicht. Die Videokette wird mit einer Canvas-Quelle anstelle von `getDisplayMedia` geprüft.
- Das Steuerfenster braucht einen Browser mit Oberfläche (`xvfb-run`), nicht den Headless-Modus.

## Bekannte Grenzen

- Aufgenommen wird nur die sichtbare Breite.
- Der Tab muss während einer langen Aufnahme im Vordergrund bleiben; die Seite scrollt sichtbar durch.
- Seiten, die beim Scrollen selbst etwas verändern, können Nähte zeigen.
- Ein Fenster im Fenster muss ganz im Browserfenster liegen. Bei mehreren Scrollbereichen wird nur der größte ausgerollt.
- Die A4-Aufteilung im PDF schneidet nach Seitenhöhe, auch durch Textzeilen.
- Interne Browser-Seiten, der Web Store und der PDF-Viewer lassen sich nicht aufnehmen.
- Video: Der Aufnahme-Tab muss offen bleiben, die Aufnahme liegt bis zum Speichern im Arbeitsspeicher. Die schwebende Steuerung ist bei Aufnahme des ganzen Bildschirms im Film. Kürzel wirken nur, solange der Browser den Fokus hat.

## Offene Punkte

- Nicht gebaut: Pfeile, Text und Schwärzen im Bild; Schneiden von Videos; Hervorhebung von Mausklicks; GIF-Export; Aufnahme mit seitlichem Scrollen.

## Versionen

| Version | Inhalt |
|---|---|
| 1.0 | Erste Fassung mit Debugger-Verfahren; PNG, JPG, Zwischenablage, PDF |
| 1.1 | Neues Aufnahmeverfahren (Scrollen und Zusammensetzen), Overlay-Erkennung, Debugger entfernt |
| 1.2 | Fenster im Fenster samt komplettem Inhalt, Umschalt+Klick |
| 1.3 | Videoaufnahme als MP4 oder WebM |
| 1.4 | Schwebende Steuerung, Qualitätsstufen, Video-Kürzel |
| 1.5 | Umbenannt von Seitenfang in snppr (Anzeige, interne Bezeichner, Datenbankname); keine Funktionsänderung |
| 1.5.1 | Neues Symbol „Schnapper“; Hinweis zum Aktualisieren in der LIESMICH; keine Funktionsänderung |
