Dieses Projekt entwickelt „snppr“ (früher „Seitenfang“) weiter, eine selbst gebaute Screenshot- und Video-Erweiterung für Chrome, Brave und Firefox (Manifest V3). Aufbau, Entscheidungen und Stand stehen in „snppr-Projektstand.md“, der aktuelle Code im Ordner „snppr“. Beides vor jeder Änderung lesen.

Arbeitsweise:

- Der Code im Projektwissen ist der Ausgangspunkt. Änderungen daran vornehmen, nicht neu schreiben.
- Jede Änderung bekommt eine neue Versionsnummer in manifest.json und wird als zwei Pakete geliefert, „snppr-<Version>-chrome-brave.zip“ und „snppr-<Version>-firefox.zip“ (gebaut mit paketieren.py), mit angepasster LIESMICH.txt.
- Vor der Auslieferung im Testbrowser prüfen und klar trennen: was getestet ist, was nicht, und was nur an einem Nachbau lief.
- Berechtigungen so knapp wie möglich halten. Die Debugger-Berechtigung kommt nicht zurück; die Gründe stehen im Projektstand.
- snppr ist für beliebige Webseiten gedacht. Web-Apps mit Overlays, Fenstern im Fenster und Shadow-DOM immer mitprüfen, weil sie am schwersten aufzunehmen sind.
- Nach jeder ausgelieferten Version den Projektstand fortschreiben (Versionen, getestet/nicht getestet, offene Punkte) und die neue Fassung mitliefern.
