# snppr für Windows – Projektstand

Stand: 28.12.2026, Version 1.0.0

Eigenständiges Programm für Windows 10 und 11, unabhängig von der Browsererweiterung. Maßstab ist Screenpresso, das Hans-Peter bisher nutzt; Auslöser war, dass dort bei Videos der Anfang fehlt.

## Aufbau

C# mit .NET Framework 4.7.2 und Windows Forms, keine Fremdbibliotheken, eine einzelne `snppr.exe`. Das Framework gehört zu Windows 10 (ab Version 1803) und 11, deshalb ist nichts zu installieren.

| Datei in `quelle/` | Aufgabe |
|---|---|
| `Program.cs` | Start, Symbol neben der Uhr, Ablauf der Aufnahmen |
| `Settings.cs` | Einstellungen, Befehle, systemweite Tastenkürzel, Verlauf (letzte 10) |
| `Overlay.cs` | Eingefrorener Bildschirm zum Auswählen |
| `Uia.cs` | Findet Fensterteile über die Windows-Bedienungshilfen |
| `ScrollCapture.cs`, `Stitcher.cs` | Lange Aufnahme: scrollen und zusammensetzen |
| `Recorder.cs`, `MediaFoundation.cs` | Video und Ton als MP4 (H.264, AAC) |
| `RecorderBar.cs` | Steuerleiste, Rahmen, Abschlussfenster |
| `Preview.cs` | Vorschau mit Zeichenwerkzeugen |
| `Pdf.cs` | JPG- und PDF-Ausgabe |
| `Forms.cs`, `Theme.cs` | Hauptfenster, Einstellungen, Verlauf, Aussehen |

Bauen: `dotnet build windows/quelle/snppr.csproj -c Release -o bau` (auch unter Linux). Tests: `windows/test`, laufen bei jedem Push auf den Zweig `windows-app` auf GitHub unter Windows Server 2022 und 2025, je mit 100 % und 150 % Skalierung.

## Entscheidungen und ihre Gründe

- **Video in zwei Schritten.** `Prepare()` öffnet Datei, Kodierer und Ton, erst `Start()` nimmt auf. „Läuft“ zeigt die Leiste erst nach dem ersten geschriebenen Bild.
- **Software-Kodierer.** Anlaufzeit und Treiber der Grafikkarte spielen so keine Rolle. Preis: mehr Prozessorlast.
- **Eigene Farbumrechnung.** Der Wandler von Windows rechnete nach BT.601, schrieb aber BT.709 in die Datei; Rot wurde orange.
- **Kürzel mit der Druck-Taste.** Alt+Umschalt+F/S/E/V gehören der Browsererweiterung; systemweit vergeben würden sie dort nicht mehr ankommen. Strg+Alt scheidet aus, weil es auf deutschen Tastaturen AltGr ist.
- **Lange Aufnahme per Mausrad und Bildvergleich.** Funktioniert in fast jedem Programm. Feste Kopf- und Fußleisten werden erkannt, der Rollbalken bleibt beim Vergleich außen vor, leere Flächen werden mit der erwarteten Scrollstrecke überbrückt.
- **Schwärzen ist deckend.** Weichzeichnen ließe sich teilweise zurückrechnen.
- **Keine Signatur.** Azure Artifact Signing gibt es für Privatpersonen nur in USA und Kanada (Microsoft, Stand 12/2026). Der kostenlose Weg ohne Warnung ist der Microsoft Store.

