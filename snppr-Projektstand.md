# snppr – Projektstand

Stand: 30.12.2026, Version 1.20.0

snppr ist eine selbst gebaute Erweiterung für Chrome, Brave und Firefox (Manifest V3). Sie ersetzt die Aufnahmefunktion von FuseBase: Screenshots von ganzen Seiten, Bereichen und einzelnen Elementen sowie Videoaufnahmen. Sie wird als entpackte Erweiterung geladen, nicht über den Web Store.

Der Name „snppr“ (klein geschrieben) hat Hans-Peter am 28.12.2026 festgelegt; bis Version 1.4 hieß das Projekt „Seitenfang“. Eine Websuche fand keine Software dieses Namens; gesprochen klingt er wie „Snapper“, eine bestehende Screenshot-Erweiterung im Chrome Web Store. Markenregister und Domains sind nicht geprüft.

## Funktionen

| Funktion | Kürzel | Verhalten |
|---|---|---|
| Ganze Seite | Alt+Umschalt+F | Scrollt die Seite ab und setzt die Abschnitte zusammen. Liegt ein Overlay mit eigenem Scrollbereich darüber, wird dieses komplett aufgenommen. |
| Bereich auswählen | Alt+Umschalt+S | Rechteck aufziehen; am Fensterrand scrollt die Seite mit. Danach lässt sich der Rahmen an Seiten und Ecken anpassen; „Aufnehmen“ oder Eingabetaste schließt ab, Umschalt beim Loslassen nimmt sofort auf. Alt halten: Rahmen rastet auf die nächste Standardgröße ein. Feste Größe aus dem Menü oder als getipptes Maß. |
| Letzten Bereich wiederholen | nicht vorbelegt | Nimmt dieselbe Stelle der Seite in derselben Größe noch einmal auf. |
| Seitenelement auswählen | Alt+Umschalt+E | Element anklicken. Pfeil hoch wählt das Elternelement, Pfeil runter das zuvor gewählte oder sonst das erste sichtbare Kindelement, Pfeil links/rechts das Nachbarelement. Ein Fenster mit Scrollbereich wird samt komplettem Inhalt aufgenommen; Umschalt+Klick nimmt es nur so auf, wie es zu sehen ist. |
| Sichtbarer Bereich | nicht vorbelegt | Nur der aktuelle Ausschnitt. |
| Video starten/beenden | Alt+Umschalt+V | Öffnet den Aufnahme-Tab (dort Enter zum Starten) bzw. beendet die laufende Aufnahme. |
| Video Pause/Weiter | nicht vorbelegt | |

Nach einem Screenshot öffnet sich ein Tab mit Vorschau und den Ausgaben PNG, JPG, PDF als eine lange Seite, PDF auf A4-Seiten und Zwischenablage. In der Vorschau lassen sich Pfeil, Linie, Freihandlinie, Rahmen, Text, Nummern oder Buchstaben, Symbole sowie Vielecke mit Kontur und Fläche (farbig, schwarz, verwischt oder verpixelt) einzeichnen und nachträglich ändern. „Text kopieren“ erkennt den Text im Bild, kopiert ihn und zeigt ihn in einem bearbeitbaren Feld. Aufbewahrt werden die letzten 10 Aufnahmen, lokal im Browser.

Video: Tab, Fenster oder ganzer Bildschirm, wahlweise mit Ton und Mikrofon, als MP4 (H.264) oder WebM, Qualität in drei Stufen. Auf Wunsch ein schwebendes Steuerfenster mit Zeit, Pause und Beenden.

Das Menü hinter dem Symbol zeigt die Funktionen mit den aktuell gültigen Kürzeln, öffnet die Kürzel-Einstellungen des Browsers und verlinkt https://snppr.de/. Es folgt dem hellen oder dunklen Design des Systems.

## Dateien

| Datei | Aufgabe |
|---|---|
| `manifest.json` | Berechtigungen `activeTab`, `downloads`, `scripting`, `unlimitedStorage`; Tastenkürzel |
| `background.js` | Service Worker: Auslöser, Bildschirmaufnahmen, Zusammensetzen der Streifen, Ablage, Öffnen des Aufnahme-Tabs |
| `engine.js` | Läuft in der Seite: Scrollbereich finden, Seite vorbereiten, schrittweise scrollen, wiederherstellen |
| `picker.js` | Läuft in der Seite: Auswahl-Overlay für Bereich und Element |
| `popup.html`, `popup.js` | Menü hinter dem Symbol |
| `result.html`, `result.js` | Vorschau, Speichern, PDF-Erzeugung ohne Fremdbibliothek |
| `edit.js` | Einzeichnen in der Vorschau: Objekte als SVG über dem Bild, beim Ausgeben eingerechnet |
| `ocr.js` | Texterkennung: lädt Tesseract beim ersten Klick, teilt lange Bilder in Abschnitte |
| `ocr/` | Unveränderte Fremddateien (tesseract.js 7.0.0, deutsches Sprachmodell), Herkunft in `HERKUNFT.txt` |
| `recorder.html`, `recorder.js` | Videoaufnahme und schwebende Steuerung |
| `db.js` | IndexedDB-Ablage der Screenshots |
| `paketieren.py` | Baut aus `snppr/` die Pakete für Chrome/Brave und Firefox und leitet das Firefox-Manifest ab |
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
- **Einrasten mit Alt** (`snap`, `showRoll` in `picker.js`): Gewählt wird immer eine Größe der Liste `FORMATS`, und zwar die, deren Ecke dem Mauszeiger am nächsten liegt; Maße in Bildpunkten des fertigen Bildes. Größen, die von der Startecke aus nicht auf die Seite passen, scheiden aus. Die rollende Liste zeigt je zwei Nachbarn nach Fläche sortiert. Bis 1.13.0 galt zwischen den Größen nur das Seitenverhältnis, das wirkte unsauber (734 × 1305). Alt aus dem Startkürzel zählt nicht mit. Formatliste in allen snppr-Varianten gleich halten.
- **Zwischenschritt** (`edit`, `grab` in `picker.js`): Der stehende Rahmen liegt in Seitenkoordinaten. Ecken setzen das Aufziehen von der gegenüberliegenden Ecke fort, deshalb wirkt dort auch Alt; Seiten und Verschieben laufen über `grab`. Eine getippte oder gewählte Größe ändert den stehenden Rahmen. Feste Größe ohne Rahmen und „Letzten wiederholen“ nehmen weiter ohne Zwischenschritt auf.
- **Letzter Bereich:** Lage auf der Seite und Größe in Bildpunkten liegen als Datensatz `last-region` in der IndexedDB der Erweiterung (keine neue Berechtigung), überschrieben bei jeder Bereichsauswahl. `sfPrune` lässt ihn stehen.
- **Feste Größe** (`setSize`, `fixed` in `picker.js`): Maße in Bildpunkten des fertigen Bildes. Die Tasten werden ohne Textfeld ausgewertet, weil manche Seiten den Fokus zurückholen. Braucht eine Größe die volle Fensterbreite, wird die Bildlaufleiste bis nach der Aufnahme ausgeblendet (`__snpprBars`). `out` übergibt die angezeigte Größe, damit das Bild sie auch bei Zoom genau trifft (`exactSize` in `background.js`).
- **Fenster im Fenster:** Enthält das gewählte Element einen Scrollbereich (`innerScroller`, der größte mit mindestens halber Elementbreite), wird der Rahmen oberhalb und unterhalb des Scrollbereichs mit aufgenommen und der Inhalt dazwischen ausgerollt.
- **Shadow-DOM:** Elementsuche und Elternkette gehen durch offene Shadow-Roots.

## Entscheidungen und ihre Gründe

- **Kein Debugger-Verfahren.** Version 1.0 nahm über `chrome.debugger` mit `captureBeyondViewport` in Kacheln auf. Gemessen: Chrome stellt das Fenster dabei ab der zweiten Kachel kurz auf 1×1 Pixel. Seiten mit JavaScript-Layout ordnen sich dann falsch an. Außerdem wurden Overlays mit eigenem Scrollen nicht erfasst. Seit 1.1 deshalb Scrollen und Zusammensetzen; die Debugger-Berechtigung ist entfallen.
- **Tempo.** Der Browser erlaubt zwei Bildschirmaufnahmen pro Sekunde; daher 550 ms Abstand je Abschnitt.
- **Große Aufnahmen.** Über 65.000 px Kantenlänge oder 240 Mio. Bildpunkte wird verkleinert, mit Hinweis in der Vorschau.
- **MP4 direkt.** Der Browser schreibt MP4 selbst, ein Konverter ist nicht nötig. Angeboten wird nur, was `MediaRecorder` unterstützt.
- **Bitrate nach Bildgröße.** Fest 5 Mbit/s ergaben sichtbare Blockartefakte. Jetzt Bildpunkte × 30 × Faktor (0,1 / 0,2 / 0,35), begrenzt auf 4 bis 60 Mbit/s; bei Full HD und „Hoch“ 12,4 Mbit/s.
- **Schwebende Steuerung** über Document Picture-in-Picture. Das Fenster öffnet sich erst nach der Quellenwahl. Wird es im selben Klick wie die Freigabe angestoßen (so bis 1.10.2), bricht es den Auswahldialog ab. Frühere Tests bemerkten das nicht, weil sie die Auswahl automatisch übersprangen.
- **Video speichern** über `chrome.downloads` mit `saveAs`, weil `showSaveFilePicker` in Brave ab Werk abgeschaltet ist und in Firefox fehlt. Als gesichert gilt das Video erst, wenn der Browser den Download als vollständig meldet. Name: `snppr-video_<Datum>_<Uhrzeit>`. Hört eine andere Erweiterung über `onDeterminingFilename` mit, verwirft Chrome den Namen und nimmt den letzten Teil der Adresse (so bei Hans-Peter in Brave). Ein eigener Listener hilft nur, wenn snppr zuletzt installiert wurde. Deshalb liegt das Video beim Speichern kurz als benannte Datei im temporären Dateisystem des Browsers (`webkitRequestFileSystem`, veraltet, aber vorhanden) und wird danach gelöscht; klappt das nicht, wird die Blob-Adresse benutzt.
- **Video-Start braucht eine Eingabe im Aufnahme-Tab.** Deshalb öffnet das Kürzel nur den Tab; Enter startet.
- **Symbol „Schnapper“.** Fisch, der ein Stück Bildschirm schnappt; Motiv und Farbe Petrol hat Hans-Peter am 28.12.2026 gewählt. 16 und 32 px sind eigens vereinfacht gezeichnet und dürfen nicht aus der großen Fassung verkleinert werden. In der Leiste ohne Kachel (#0E9AA0), bei 128 px mit Kachel (#0B7F86, Fisch #FFF3DC, Happen #FFB52E).
- **Ein Code, zwei Pakete.** `snppr/` ist die gemeinsame Quelle und zugleich die Chrome-Fassung. Unterschiede stehen im Manifest (`paketieren.py`) oder hinter `IS_FIREFOX`. Firefox nutzt eine Hintergrundseite statt eines Service Workers.
- **Firefox-Kennung `snppr@hpbanitz`.** Darf sich nicht mehr ändern, sonst gilt snppr dort als neue Erweiterung.
- **Firefox-Grenzen.** Kantenlänge höchstens 32.000 px; Video nur WebM, ohne Tab- und Systemton, keine Tab-Auswahl. Dauerhafte Installation nur mit Signatur von Mozilla.
- **Vieleck statt Rahmen, Marker und Schwärzen.** Hans-Peters Wunsch vom 30.12.2026. Alte Objekte stellt `editUpgrade` beim Öffnen um. Schwarz setzt die Deckkraft immer auf 100 %, der Knopf „Fläche“ beginnt mit Schwarz. „Unkenntlich“ speichert nur Mittelwerte eines groben Rasters (12 bis 44 CSS-Pixel) und zeichnet sie weich oder als Kästchen (seit 1.20.0); das ist schwerer zurückzurechnen als ein gewöhnlicher Weichzeichner, aber nicht so sicher wie Schwarz, darauf weist die Erklärung am Knopf hin.
- **Bearbeiten.** Objekte liegen als Daten bei der Aufnahme (`marks`), das Original bleibt lokal unverändert; geschwärzt ist nur die Ausgabe (PNG, JPG, PDF, Zwischenablage, Texterkennung). Eingerechnet wird in Streifen von 4.000 px, weil Browser sehr hohe SVG-Bilder nicht zeichnen. Firefox lehnt ein gelesenes Bild beim zweiten Zurückschreiben ab, deshalb liest `sfMarks` den Datensatz jedes Mal frisch.
- **Texterkennung im Paket statt nachgeladen.** Der Chrome Web Store verbietet nachgeladenen Programmcode, auch WebAssembly. Mit Programm und deutschem Modell wächst das Paket von 40 KB auf 2,8 MB, dafür bleibt snppr ohne Serververbindung. Das Manifest erlaubt dafür `wasm-unsafe-eval`. Bilder werden bei normaler Bildschirmauflösung doppelt vergrößert erkannt, Schnitte liegen auf einfarbigen Zeilen.
- **Mozilla-Einreichung ab 1.9.0:** In den Anmerkungen für Überprüfer die Fremddateien aus `ocr/HERKUNFT.txt` mit Links nennen; sie sind verkleinert. Der Prüfer von Mozilla meldet dort drei Warnungen „DANGEROUS_EVAL“ (0 Fehler).
- **Tastenkürzel.** Chrome lässt höchstens vier vorbelegte zu. Im Test wurden Alt+Umschalt+R und Alt+Umschalt+A nicht vergeben, Alt+Umschalt+V schon. Ändern lassen sie sich nur auf der Einstellungsseite des Browsers, weil Chrome Erweiterungen das Setzen nicht erlaubt; das Menü öffnet diese Seite.

## Getestet und nicht getestet

Getestet wird in der Arbeitsumgebung mit Chrome for Testing 159 und Playwright an nachgebauten Seiten mit Overlays, inneren Scrollbereichen und Shadow-DOM.

- **Im Testbrowser geprüft (Version 1.20.0):** Verpixeln und Verwischen in Ansicht und Ausgabe, Wechsel zwischen beiden, Stärke, Neuladen, in Chrome 159 bei 100 und 200 %; Verpixeln in Ansicht und eingerechnetem Bild in Firefox 162.
- **Im Testbrowser geprüft (Version 1.19.0):** Chrome 159: Ecken ziehen, mit Umschalt, hinzufügen, löschen, Fläche und Kontur mit Deckkraft, Regler als ein Schritt für Rückgängig, Schwarz Bildpunkt für Bildpunkt, Unkenntlich in der Ausgabe, Umstellen alter Objekte, Neuladen (Vielecke bei 100 und 200 %). Firefox 162: Vieleck, Schwarz und Unkenntlich in Ansicht und eingerechnetem Bild. Nicht geprüft: Brave, Windows, macOS.
- **Im Testbrowser geprüft (Version 1.18.1):** Leiste nur mit Bildern, Namen beim Überfahren und mit der Tabulatortaste, schmales Fenster, Zeichnen und Bearbeiten in Chrome 159; Zeichnen, breiter Textmarker und Namen in Firefox 162.
- **Im Testbrowser geprüft (Version 1.18.0):** Menüs für Form, Farbe und Strich, breite Striche und Textmarker in Chrome 159 bei 100 und 200 %, Zeichnen und Einrechnen in Firefox 162 (ohne breite Striche).
- **Im Testbrowser geprüft (Version 1.17.0):** Linie, Pfeil, Freihand und Rahmen in allen vier Stricharten, Nummern, Buchstaben, Symbole, Ändern, Neuladen, PNG und PDF in Chrome 159 bei 100 und 200 %; Zeichnen und Einrechnen in Firefox 162 bei 100 %. Aufnahme mit 9000 px Höhe ohne sichtbare Naht zwischen den Streifen. Raue Striche entstehen mit SVG-Filtern (Rauschen); ihre Körnung sieht in Chrome und Firefox ähnlich, aber nicht gleich aus.
- **Im Testbrowser geprüft (Version 1.16.0):** Vorschau in Chrome 159 bei 100, 110, 125, 150, 175 und 200 %: Originalgröße stimmt auf den Bildpunkt; bei 100, 125, 150 und 200 % Regler, Stufen, Einpassen, Klick ins Bild, Strg und Mausrad. Firefox 162 bei 100 %: Originalgröße, Regler, Stufe, Klick. Einzeichnen bei 100 und 200 %. Echte Trackpad-Geste nicht geprüft.
- **Im Testbrowser geprüft (Version 1.15.1):** Taste W in Chrome 159 und Firefox 162.
- **Im Testbrowser geprüft (Version 1.15.0):** Chrome 159 bei 100 und 125 %: Ecken, Seiten, Verschieben, Knopf, Eingabetaste, Alt an der Ecke, getippte Größe im stehenden Rahmen; bei 100 % dazu Überkreuzziehen, Seitenrand, neuer Rahmen daneben, Umschalt beim Loslassen, Rahmen höher als das Fenster. Firefox 162: Bereich, Alt, Wiederholen, feste Größen. Aufnahmetests in Chrome erneut bestanden. Nicht geprüft: Brave, Windows, macOS, Bedienung per Finger.
- **Im Testbrowser geprüft (Version 1.14.0):** Chrome 159: Einrasten quer, hochkant, rückwärts und am Seitenrand bei 100, 125 und 200 % (rückwärts nur 100 und 125 %); letzten Bereich wiederholen mit Eingabetaste bei gescrollter Seite und direkt, bei 100 und 125 %. Bei 125 % kann die Wiederholung nach dem Scrollen um einen Bildpunkt versetzt sein. Firefox 162: Einrasten, feste Größen, Wiederholung Bildpunkt für Bildpunkt gleich. Mit 1.14.1 zusätzlich: Untereintrag im echten Menü angeklickt (Chrome). Aufnahmetests in Chrome erneut bestanden. Nicht geprüft: Brave, Windows, macOS.
- **Im Testbrowser geprüft (Version 1.13.0):** Chrome 159 bei 100, 110, 125, 150 und 200 %: getippte Maße, volle Fensterbreite, höher als das Fenster, freies Aufziehen; Bildgröße jeweils genau wie eingegeben. Bei 100 % dazu Menü, Tauschen, Pfeiltasten, zu breite Eingabe, Abbruch, Alt-Einrasten (auch 125 %). Firefox 162: getippte Maße, Alt, Bereich. Aufnahmetests in Chrome erneut bestanden. Nicht geprüft: Brave, Windows, macOS.
- **Im Testbrowser geprüft (Version 1.12.0):** Einrasten mit Alt in Chrome 159 bei 100, 150 und 200 %: Querformat, rückwärts gezogen, Alt vor dem Loslassen freigegeben, noch gehaltenes Alt aus dem Startkürzel, mit Mitscrollen; Hochformat und übliche Größe 800 × 600 (diese bei 100 und 150 %). Firefox 162: Einrasten, Menüleiste bleibt dabei zu. Aufnahmetests in Chrome, Bereich und Element in Firefox erneut bestanden. Nicht geprüft: Brave, Windows, macOS.
- **Im Testbrowser geprüft (Version 1.11.0):** Chrome 159 mit echter Quellenauswahl: Tab, ganzer Bildschirm, ohne schwebende Steuerung, Auswahl abbrechen, Steuerung schließen und neu öffnen; Speichern-Dialog abbrechen und bestätigen, Dateigröße verglichen. Mit 1.11.1 zusätzlich neben einer fremden Erweiterung, die bei Downloads mithört. Firefox 162: Video aufnehmen, Speichern abbrechen und bestätigen. Aufnahmetests in Chrome erneut bestanden. Nicht geprüft: Brave, Windows, „Im Ordner zeigen“, einzelnes Fenster als Quelle.
- **Im Testbrowser geprüft (Version 1.10.0):** alle fünf Werkzeuge in Chrome 159 (auch bei doppelter Auflösung und 20.000 px Höhe), Verschieben, Griffe, Farbe, Text ändern, Löschen, Rückgängig, Neuladen; geschwärzte Fläche in Zwischenablage, JPG und PDF Bildpunkt für Bildpunkt geprüft. In Firefox 162 dasselbe ohne Marker, Griffe, Farbe und Löschen, geprüft am PNG. Frühere Aufnahme- und Exporttests erneut bestanden. Mit 1.10.1 wiederholt: Aufnahmetests in beiden Browsern, dazu Start einer Aufnahme bei offener Auswahl; Bearbeiten und Export sind unverändert. Nicht geprüft: Brave, Windows, Bedienung per Finger oder Stift.
- **Im Testbrowser geprüft (Version 1.9.1):** Menü in Chrome 159, hell und dunkel; Menü und ganze Seite in Firefox 162.
- **Im Testbrowser geprüft (Version 1.9.0):** Texterkennung in Chrome 159 an vier selbst gebauten Textseiten (hell, dunkel, 11 px, Serifen): 0,4 bis 0,9 % falsche Zeichen, 1.846 px Höhe in 8 s, keine Netzwerkzugriffe, Bild ohne Text ergibt „Kein Text gefunden“. In Firefox 162 eine Seite samt Kopieren. Alle übrigen Aufnahme- und Exporttests in Chrome und Firefox bestanden. Nicht geprüft: Fotos, Scans, Tabellen, mehrspaltige Seiten, sehr lange Seiten, Brave, Windows.
- **Im Testbrowser geprüft (Version 1.8.0), Firefox 162 und Chrome for Testing 159:** neues Menü, beide Fußzeilen-Knöpfe öffnen die richtige Adresse; hell und dunkel in Chrome; in Firefox zusätzlich ganze Seite über das Menü, Fehlermeldung, Video starten und beenden. Der Zustand „Aufnahme beenden“ wurde nur nachgestellt angesehen. Nicht geprüft: Brave, Windows, das Umstellen eines Kürzels selbst.
- **Im Testbrowser geprüft (Version 1.7.0), Firefox 162 und Chrome for Testing 159:** neun Tastenfolgen der Elementauswahl, auch mit Shadow-DOM, Hüllen ohne eigene Fläche und Elementen außerhalb des Fensters; dazu ganze Seite und Bereich in Chrome, Fenster mit Scrollbereich in Firefox.
- **Bestätigt durch Hans-Peter am echten Rechner:** Version 1.6.0 („funktioniert“, 28.12.2026, ohne Aufschlüsselung); Screenshots einschließlich Fenster im Fenster (Version 1.2); Videoaufnahme grundsätzlich (Version 1.3); Version 1.4 geprüft, „alles ok“ (28.12.2026, ohne Aufschlüsselung nach Einzelfunktionen).
- **Im Testbrowser geprüft:** ganze Seite mit sticky Kopf und fixierter Fußleiste, Overlay im Shadow-DOM, Fenster mit innerem Scrollbereich, Element- und Bereichsauswahl, PNG-Download, beide PDF-Varianten (mit Version 1.0), Videokette mit Ersatzquelle, schwebende Steuerung, Pause, Beenden über das Symbol.
- **Im Testbrowser geprüft (Version 1.5.1):** Erweiterung lädt, Symbol erscheint in der Leiste, auf der Erweiterungsseite und in den Tabs von Vorschau und Video. Aufnahmefunktionen wurden nicht erneut geprüft, ihr Code ist unverändert.
- **Im Testbrowser geprüft (Version 1.6.0), mit echten Tastendrücken und ohne Zusatzrechte:**
  - Firefox 162 und Firefox ESR 153.9 (Linux, englisch): ganze Seite mit sticky Kopf und fixierter Fußleiste, Overlay im Shadow-DOM, Fenster mit innerem Scrollbereich, Bereichsauswahl, PNG, JPG, beide PDF, Zwischenablage, Bildschirmaufnahme als WebM starten und per Kürzel beenden. Nur in 162: Menü, Seite mit 42.000 px, vorzeitig beendete Hintergrundseite. Bildinhalte per Farbvergleich geprüft. Die Kürzel gingen nur bei abgeschalteter Alt-Taste für die Menüleiste, siehe LIESMICH.
  - Chrome for Testing 159: ganze Seite, Overlay im Shadow-DOM, Bereichsauswahl, Videoseite öffnet mit MP4 und WebM.
- **Nicht geprüft (Version 1.6.0):** Firefox unter Windows und mit deutscher Oberfläche, Mikrofon und schwebende Steuerung in Firefox, Brave.
- **Im Testbrowser nicht prüfbar bzw. nicht einzeln bestätigt:** Zwischenablage, JPG-Export, PDF-Export seit 1.1, Ton und Mikrofon, Pause per Tastenkürzel.

Grenzen der Testumgebung, die man kennen muss:

- `activeTab` braucht einen echten Klick oder Tastendruck. Unter `xvfb-run` lassen sie sich über XTest erzeugen; eine Kopie mit erweiterten Rechten ist dann nicht nötig.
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

- Neue Fassungen für Firefox jeweils bei Mozilla hochladen (seit 31.12.2026 öffentlich, https://addons.mozilla.org/addon/snppr/, Stand 1.20.0).
- Chrome Web Store: Eintrag ist vorbereitet (`store/Store-Eintrag.html`, Bilder, Paket mit `manifest.json` auf der obersten Ebene). Zuerst nur auf Deutsch und mit dem Zusatz „Screenshot“ im Namen (Entscheidung vom 29.12.2026 nach der Namensrecherche). Konto, Gebühr und Einreichen macht Hans-Peter. Datenschutzseite: https://snppr.de/datenschutz
- Nicht gebaut: Zuschneiden im Bild (kann die Windows-App); Schneiden von Videos; Hervorhebung von Mausklicks; GIF-Export; Aufnahme mit seitlichem Scrollen.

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
| 1.6.0 | Fassung für Firefox; Pakete nach Browser benannt; klarere Fehlermeldung bei internen Browser-Seiten |
| 1.7.0 | Elementauswahl: Eltern-, Kind- und Nachbarelemente mit den Pfeiltasten |
| 1.8.0 | Menü neu gestaltet, hell und dunkel; „Tastenkürzel ändern“ und Link zu snppr.de im Menü |
| 1.9.0 | „Text kopieren“: Text im Bild erkennen, lokal mit Tesseract |
| 1.9.1 | Menüsymbole beim Überfahren invertiert; entpackter Ordner heißt wie das Archiv |
| 1.10.0 | Pfeil, Rahmen, Text, Marker und Schwärzen in der Vorschau |
| 1.10.1 | Fehler behoben: Startete bei offener Auswahl eine andere Aufnahme per Tastenkürzel, war die Abdunklung mit im Bild; eigenes Paket für den Chrome Web Store |
| 1.10.2 | Voller Name „snppr: Screenshot und Bildschirmvideo“ für die Stores, Kurzname bleibt snppr; keine Funktionsänderung |
| 1.11.0 | Video: Speichern-Dialog mit Rückmeldung und „Im Ordner zeigen“, Dateiname `snppr-video_…`; Fehler behoben: „Schwebende Steuerung“ brach die Quellenauswahl ab; neue Berechtigung `downloads` |
| 1.11.1 | Fehler behoben: Mit bestimmten anderen Erweiterungen im Browser ging der Dateiname des Videos verloren |
| 1.12.0 | Bereich auswählen: Alt halten rastet auf Bildschirmformate und übliche Größen ein; Größenanzeige in Bildpunkten des fertigen Bildes |
| 1.13.0 | Bereich auswählen: feste Größe aus dem Menü oder per Tastatur; Fehler behoben: bei Zoomstufen wie 125 % konnte in langen Aufnahmen je Abschnitt eine durchsichtige Zeile entstehen |
| 1.14.0 | Alt rastet immer auf eine Standardgröße ein, mit rollender Anzeige der Nachbargrößen; kleinere Größen ergänzt; letzten Bereich wiederholen |
| 1.14.1 | Menü: „Letzten wiederholen“ als Untereintrag von „Bereich auswählen“, erst sichtbar, wenn es einen letzten Bereich gibt |
| 1.15.0 | Bereich auswählen: Rahmen bleibt nach dem Aufziehen stehen und lässt sich anpassen, Knopf „Aufnehmen“ |
| 1.15.1 | Taste W wiederholt in der Bereichsauswahl den letzten Bereich (vorher Eingabetaste), wie in den Apps |
| 1.16.0 | Vorschau in Originalgröße (ein Bildpunkt der Aufnahme = ein Punkt des Bildschirms, auch auf Retina), Ansicht per Schieberegler skalierbar |
| 1.17.0 | Bearbeiten: gerade Linie, Freihandlinie, vier Stricharten bis zur Kreide, Nummern und Buchstaben, 16 Symbole |
| 1.17.1 | Farben zum Einzeichnen aus der snppr-Palette: Koralle, Bernstein, Seegras, Petrol, Lagune, Tiefsee, Creme |
| 1.18.0 | Bearbeiten: Form, Farbe und Strich in Menüs; zwei breitere Stufen (16 und 28 px) und durchscheinender Textmarker-Strich |
| 1.18.1 | Bearbeiten: Leiste nur mit Bildern, Name und Erklärung beim Überfahren; Strich und Farbe direkt neben den Formen; neue Bilder für Strich, Symbol, Marker und Schwärzen |
| 1.19.0 | Bearbeiten: Rahmen wird zum Vieleck mit freien Ecken, Farbe und Deckkraft für Kontur und Fläche, Fläche unkenntlich; ersetzt Marker und Schwärzen |
| 1.20.0 | Bearbeiten: Fläche verpixeln als zweite Art neben dem Verwischen |
