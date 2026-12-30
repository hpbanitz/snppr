# snppr für Windows – Projektstand

Stand: 30.12.2026, Version 1.4.0

Eigenständiges Programm für Windows 10 und 11, unabhängig von der Browsererweiterung. Maßstab ist Screenpresso, das Hans-Peter bisher nutzt; Auslöser war, dass dort bei Videos der Anfang fehlt.

## Aufbau

C# mit .NET Framework 4.7.2 und Windows Forms, keine Fremdbibliotheken, eine einzelne `snppr.exe`. Das Framework gehört zu Windows 10 (ab Version 1803) und 11, deshalb ist nichts zu installieren.

| Datei in `quelle/` | Aufgabe |
|---|---|
| `Program.cs` | Start, Symbol neben der Uhr, Ablauf der Aufnahmen |
| `Settings.cs` | Einstellungen, Befehle, systemweite Tastenkürzel |
| `History.cs` | Letzte 30 Aufnahmen: fertiges Bild, Original (`.urbild`), Objekte (`.notizen`), Vorschaubild |
| `Shelf.cs` | Fenster „Letzte Aufnahmen“, Ziehen in andere Programme |
| `Overlay.cs` | Eingefrorener Bildschirm zum Auswählen |
| `Sizes.cs` | Standardgrößen, Einrasten, letzter Bereich, Größenleiste der Auswahl |
| `Shadow.cs` | Schneidet bei Browsermenüs den Schattenrand vom Fenster ab |
| `Uia.cs` | Findet Fensterteile über die Windows-Bedienungshilfen |
| `ScrollCapture.cs`, `Stitcher.cs` | Lange Aufnahme: scrollen und zusammensetzen |
| `Recorder.cs`, `MediaFoundation.cs` | Video und Ton als MP4 (H.264, AAC) |
| `RecorderBar.cs` | Steuerleiste, Rahmen, Abschlussfenster |
| `Notes.cs` | Pfeil, Linie, Freihand, Rahmen, Text usw.: Zeichnen, Speichern, Farben, vorgefertigte Varianten, Zählweise |
| `Rough.cs` | Raue Striche und durchscheinende Objekte |
| `Veil.cs` | Flächen verwischen und verpixeln |
| `Symbols.cs` | 16 Symbole, Pfade aus der Erweiterung |
| `Canvas.cs` | Bildfläche: auswählen, verschieben, ändern, rückgängig |
| `Preview.cs` | Vorschaufenster mit Werkzeug- und Optionsleiste |
| `Ocr.cs` | „Text kopieren“: Texterkennung von Windows, Ergebnisfenster |
| `Pdf.cs` | JPG- und PDF-Ausgabe |
| `Forms.cs`, `Theme.cs` | Hauptfenster, Einstellungen, Aussehen |

Bauen: `dotnet build windows/quelle/snppr.csproj -c Release -o bau` (auch unter Linux). Tests: `windows/test`, laufen bei jedem Push auf den Zweig `windows-app` auf GitHub unter Windows Server 2022 und 2025, je mit 100 % und 150 % Skalierung.

## Entscheidungen und ihre Gründe

- **Video in zwei Schritten.** `Prepare()` öffnet Datei, Kodierer und Ton, erst `Start()` nimmt auf. „Läuft“ zeigt die Leiste erst nach dem ersten geschriebenen Bild.
- **Software-Kodierer.** Anlaufzeit und Treiber der Grafikkarte spielen so keine Rolle. Preis: mehr Prozessorlast.
- **Eigene Farbumrechnung.** Der Wandler von Windows rechnete nach BT.601, schrieb aber BT.709 in die Datei; Rot wurde orange.
- **Kürzel mit der Druck-Taste.** Alt+Umschalt+F/S/E/V gehören der Browsererweiterung; systemweit vergeben würden sie dort nicht mehr ankommen. Strg+Alt scheidet aus, weil es auf deutschen Tastaturen AltGr ist.
- **Lange Aufnahme per Mausrad und Bildvergleich.** Funktioniert in fast jedem Programm. Feste Kopf- und Fußleisten werden erkannt, der Rollbalken bleibt beim Vergleich außen vor, leere Flächen werden mit der erwarteten Scrollstrecke überbrückt.
- **Vieleck statt Rahmen, Marker und Schwärzen** (Wunsch von Hans-Peter, Vorgabe `erweiterung/Vorgaben-Bearbeiten.md` in den Projektdateien). Objekte aus 1.3 werden beim Laden umgestellt, runde Ecken werden dabei eckig. Schwarz setzt die Deckkraft immer auf 100 %.
- **Verwischen und Verpixeln zeigen nur Mittelwerte** eines Rasters von 12 bis 44 Bildpunkten mal Skalierung. Das ist schwerer zurückzurechnen als ein gewöhnlicher Weichzeichner, aber nicht so sicher wie Schwarz; der Hinweis steht an beiden Knöpfen. Grundlage ist die Aufnahme ohne Objekte.
- **Objekte werden nie verändert, sondern ersetzt.** Dadurch ist Rückgängig eine Liste alter Stände.
- **Original bleibt neben dem fertigen Bild.** Nur so sind Pfeile und Texte später änderbar. Folge: Geschwärztes ist auf dem eigenen Rechner noch vorhanden, in weitergegebenen Bildern nicht.
- **Ziehen gibt Dateien weiter, immer als Kopie.** So nehmen Ordner, Chats und Webformulare sie an, und die Aufnahme bleibt in der Liste.
- **Schattenrand von Browsermenüs.** Chromium zeichnet ihn in einen durchsichtigen Rand, der für Windows zum Fenster gehört. snppr lässt das Fenster sich allein zeichnen und vergleicht: Wo der Bildschirm abweicht, scheint der Hintergrund durch. So sind keine festen Pixelwerte nötig. In den runden Ecken bleibt ein Rest Hintergrund.
- **Systemton ab Werk an, Mikrofon aus.** Bis 1.2.0 war beides aus und die Knöpfe zeigten das nicht deutlich; Hans-Peters erstes Video war deshalb stumm. Jetzt steht „an“ oder „aus“ auf den Knöpfen, und bleibt ein Video ohne Ton, nennt das Fenster nach der Aufnahme den Grund.
- **Rahmen, feste Größen, Einrasten wie in der Erweiterung 1.15.0** (Vorbild `snppr/picker.js`, Größenliste in `Sizes.cs`; Änderungen bitte in allen Varianten nachziehen). Unterschiede: Enter ohne Rahmen nimmt weiter den ganzen Bildschirm, deshalb wiederholt W den letzten Bereich (von Hans-Peter bestätigt). Bei „Text kopieren“ und „Lange Aufnahme“ gibt es den Zwischenschritt nicht, dort zählt Tempo, und Umschalt ist bei der langen Aufnahme belegt.
- **Leiste und Zeichenwerkzeuge wie in der Erweiterung 1.20.0** (Vorbild `snppr/edit.js` und `snppr/result.html`; Änderungen bitte überall nachziehen). Zusätzlich hat die App Varianten, Ellipse, Strichelung, Außenrand, Schriftarten und Zuschneiden. „Text kopieren“ steht rechts bei Kopieren und Speichern. Farbe und Strich aus der Leiste gelten für alle passenden Werkzeuge, eine Variante nur für ihr eigenes. Beim Auswählen lässt sich ein leerer Rahmen auch innen anklicken, beim Zeichnen nur an der Kontur. Gemerkte Farben bis 1.3 werden auf die neue Palette umgestellt, gespeicherte Aufnahmen behalten ihre.
- **Raue Striche werden selbst gerechnet**, in Kacheln von 128 Bildpunkten und in Bildkoordinaten. So sind Anzeige und Datei gleich, und auch ein Rahmen um eine sehr lange Aufnahme braucht wenig Speicher. Die Körnung hängt am ersten Punkt und wandert beim Verschieben mit.
- **Vorschau startet in Originalgröße** (Wunsch von Hans-Peter, zur Erweiterung geäußert). Bis 1.3 wurden große Bilder zuerst eingepasst.
- **Texterkennung von Windows statt Tesseract.** Microsoft unterstützt sie offiziell nur für Programme mit Paketidentität; auf Server 2022 und 2025 läuft sie auch aus der einfachen EXE. Vorteil: nichts wird mitgeliefert, nichts verlässt den Rechner. Fehlt sie, sagt snppr, wie man sie installiert. Geschwärztes, Verwischtes und Verpixeltes liest sie nicht.
- **Ordner im ZIP heißt wie das Archiv** (Wunsch von Hans-Peter). Eine neue Fassung aus einem anderen Ordner bietet an, die laufende alte zu beenden, und stellt den Autostart um. Einstellungen und Aufnahmen liegen im Benutzerprofil und bleiben.
- **Keine Signatur.** Azure Artifact Signing gibt es für Privatpersonen nur in USA und Kanada (Microsoft, Stand 12/2026). Der kostenlose Weg ohne Warnung ist der Microsoft Store.

## Getestet und nicht getestet

- **Auf echtem Windows bei GitHub geprüft** (Server 2022 und 2025, gleiche Basis wie Windows 10 und 11, mit echten Tasten- und Mausereignissen, 100 % und 150 % Skalierung): Start, Auswahl von Bereich, Fenster und Element, Pfeiltasten, Zeichenwerkzeuge, Zuschneiden, Zwischenablage, PNG speichern, PDF und JPG schreiben, lange Aufnahme in Edge (feste Kopf- und Fußzeile, 900 px leere Fläche, 150 Zeilen) und Notepad, Video samt Pause, Einstellungen, Bild mit 60.000 Zeilen.
- **Neu in 1.1.0 geprüft:** Objekte umfärben, verschieben, vergrößern, Text neu schreiben, rückgängig und wiederholen, Varianten, automatisches Sichern, Wiederöffnen mit änderbaren Objekten, Ziehen aus der Liste (eine und zwei Aufnahmen) und aus dem Editor in ein fremdes Fenster, in ein Dateifeld und auf eine Ablagefläche in Edge. WhatsApp selbst ist nicht geprüft.
- **Neu in 1.2.0 geprüft:** Text kopieren per Kürzel (Umlaute, ß, Datum, Beträge), hohes Bild mit 300 Zeilen, Menüs und Sprechblasen von Edge und Chrome ohne Schattenrand, Ablösen einer laufenden Fassung, Autostart zeigt auf den neuen Ordner.
- **Videoanfang gemessen:** Ein Testfenster zeigte die Uhrzeit als Bildmuster. Das erste Bild der Datei lag 0 bis 50 ms nach dem Startbefehl, das letzte am Stoppbefehl.
- **Neu in 1.2.1 geprüft:** echter Systemton und echtes Mikrofon über ein virtuelles Tongerät (VB-CABLE, wird nur auf dem Testrechner eingerichtet): Tonhöhe, Lautstärke, linke und rechte Seite stimmen, keine Lücken über 10 ms. Nicht geprüft: echte Soundkarten, Bluetooth-Kopfhörer, Gerätewechsel während der Aufnahme.
- **Neu in 1.3.0 geprüft:** stehender Rahmen mit Anfassern und Verschieben, Einrasten mit Alt, feste Größe aus Menü und getippt, Tauschen, Pfeiltasten, zu große Maße, Taste W, Link im Hauptfenster, Video mit fester Größe und neuem Namen. Jede Aufnahme hatte auf den Bildpunkt genau das gewählte Maß, bei 100 % und 150 %.
- **Neu in 1.4.0 geprüft:** Linie, Pfeil, Freihand und Rahmen in allen fünf Stricharten, Buchstaben, Symbole, Ansicht mit Regler, Ecken ziehen, mit Umschalt, hinzufügen und löschen, Kontur ein und aus, Deckkraft und Stärke als ein Schritt für Rückgängig. Schwarz deckte auf den Bildpunkt, die Kästchen beim Verpixeln enthielten nur den Mittelwert, Anzeige und gespeicherte Datei stimmten überein, Objekte aus 1.3 wurden richtig umgestellt.
- **Nicht geprüft:** Windows 10 und 11 als Heimversion, deutsche Tastatur, mehrere Bildschirme, HDR, 4K-Video, Windows 7 und 8, Umstellen der Kürzel von Hand, Autostart.

## Offene Punkte

- **Ungeklärter Absturz:** In einem von acht vollen Testläufen am 28.12.2026 (Server 2025, 150 %) war snppr beim Speichern-Dialog plötzlich beendet. 200 Runden Zuschneiden und Speichern bei 100 % sowie je 96 Runden mit frischem Start, Text, Ziehen, Zuschneiden und Speichern bei 100 % und bei 150 % liefen danach ohne Absturz. Seitdem protokolliert snppr auch Fehler aus Hintergrundfäden in `%APPDATA%\snppr\fehler.txt`, und der Testlauf gibt bei Fehlern das Windows-Ereignisprotokoll aus.
- Prüfung durch Hans-Peter: Ton in 1.2.1 und mehrere Bildschirme.
- Signatur bzw. Microsoft Store.
- Nicht gebaut: Schneiden von Videos, GIF, Webcam, Hervorheben von Mausklicks, Hochladen.
