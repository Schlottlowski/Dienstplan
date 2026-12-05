# Dienstplan-App – abgestimmte Anforderungen

Stand: 05.12.2026  
Grundlage: [Projektempfehlung](./Dienstplan_Projektempfehlung.md) und anschließende Klärung mit dem Auftraggeber.

## 1. Ziel und Rahmenbedingungen

Die bestehende Excel/VBA-Lösung soll schrittweise durch eine einfach bedienbare Dienstplan-App ersetzt werden. Die App soll die bisherige Dienstplanlogik übernehmen und Sonderveranstaltungen berücksichtigen.

| Bereich | Vereinbarung |
|---|---|
| Zielsystem | Windows 10 |
| Nutzer | Eine Person bearbeitet den Plan gleichzeitig |
| Webserver | Nicht möglich |
| Rechte | Keine Administratorrechte voraussetzen |
| Excel | Lokal installiert; Import und Export müssen möglich sein |
| Programmform | Gewählt: eine portable, selbstständige Windows-EXE ohne Installation; IT-Freigabe und Praxistest stehen noch aus |
| Datenspeicherung | Lokal; Speicherort darf beim ersten Start gewählt werden. Ein beschreibbarer Ordner im Benutzerprofil ist akzeptabel |
| Technische Umsetzung | Vorschläge sind willkommen; die Einschränkungen des Ziel-PCs sind zu berücksichtigen |

Die bisherige Empfehlung nennt C#/.NET, WinForms, SQLite und ClosedXML als mögliche technische Basis. Die portable EXE ist als Bereitstellungsform festgelegt; die konkrete technische Umsetzung wird unter Berücksichtigung der Ziel-PC-Einschränkungen gewählt.

## 2. Mitarbeitende und Dienstplan

- Die Anzahl der Mitarbeitenden ist frei wählbar; die bisherige Obergrenze von 13 Personen soll nicht übernommen werden.
- Das bisherige Gegenschicht-Paar Nicolai/Lotterschmid soll als Standard erhalten bleiben. Mitarbeitende und Zuordnungen sollen in der App verwaltbar sein.
- Mitarbeiterdaten sollen mindestens ID, Name, Aktiv-Status, Rolle und Reihenfolge enthalten. E-Mail-Adressen werden für den Outlook-Entwurf benötigt.
- Die bestehende Dienstplanlogik (Gegenschicht, Endzeiten und Stundenberechnung) soll grundsätzlich erhalten bleiben.
- Die Erstübernahme aus der bestehenden Arbeitsmappe ist einmalig und umfasst Mitarbeitende, Ferien, Schulkinowoche und Einstellungen. Bereits eingetragene Schichten werden bei dieser Übernahme nicht benötigt.
- Ein Klick auf eine andere Person soll bei einer Wochenendschicht die komplementäre Schicht am selben Datum ergänzen, aber nur, wenn diese noch leer ist. Bestehende Einträge dürfen nicht überschrieben werden.

### Schichtzeiten

| Einstellung | Standard |
|---|---|
| Schicht 1 Beginn | 13:00 |
| Schicht 1 Ende | 18:30 |
| Schicht 2 Beginn | 30 Minuten vor dem Ende von Schicht 1, standardmäßig 18:00 |
| Schicht 2 Ende | 00:00; freitags und samstags 01:00 |
| Schicht 1 Beginn während der Schulkinowoche | 08:00; übrige Regeln bleiben gleich |

- Beginn und Ende jeder Schicht können für einzelne Tage manuell geändert werden.
- Eine manuelle Zeitänderung darf durch automatische Neuberechnung nicht überschrieben werden.
- Wird das Ende von Schicht 1 geändert, wird der Beginn von Schicht 2 automatisch auf 30 Minuten davor gesetzt, sofern der Beginn von Schicht 2 nicht manuell geändert wurde.
- Zeiten und Regeln, einschließlich der Schulkinowochen-Zeit, sollen in den Einstellungen änderbar sein.
- Die reguläre Überlappung von Schicht 1 und 2 ist beabsichtigt. Ein Eventstart in dieser Überlappung markiert beide Schichten.

## 3. Stunden und HR-Anforderungen

Der Excel-Export muss folgende Summen ausweisen:

1. Tagesgesamtstunden.
2. Monatssumme je Mitarbeiter.
3. Monatssumme aller Mitarbeitenden.
4. Tatsächlich gearbeitete Stunden, getrennt von Urlaubs- und Krankheitsstunden.

Urlaub und Krankheit zählen in den Dienstplan-Gesamtsummen jeweils mit 8 Stunden und sollen zusätzlich separat ausgewiesen werden. Die Tages- und Monatssummen enthalten diese Gutschriften. Die tatsächlich gearbeiteten Stunden enthalten ausschließlich Arbeitsstunden und keine Urlaubs- oder Krankheitsgutschriften.

Beispiel zur Abgrenzung: 5 gearbeitete Stunden, ein Urlaubstag und ein Krankheitstag ergeben 21 Stunden in den gutgeschriebenen Summen (5 + 8 + 8) und 5 tatsächlich gearbeitete Stunden.

## 4. Ferien und Schulkinowoche

- Schulferien für Bayern sind die offiziellen bayerischen Schulferien.
- Die App soll Ferien beim Jahreswechsel oder dann aus dem Internet laden, wenn für das laufende Jahr noch keine Ferien hinterlegt sind.
- Manuelle Einträge dürfen durch abgerufene Daten nicht überschrieben werden.
- Abgerufene Änderungen werden in einem Dialog angezeigt und erst nach Bestätigung („Änderungen übernehmen“) angewendet.
- Falls kein Internet verfügbar ist, müssen Ferien manuell eingetragen werden können.
- Die Schulkinowoche wird als Zeitraum verwaltet. Währenddessen beginnt Schicht 1 standardmäßig um 08:00; die übrigen Schichtregeln bleiben gültig.

## 5. Sonderveranstaltungen

### Quelle und Aktualisierung

- Sonderveranstaltungen stammen aus einer Excel-Datei mit den Spalten:
  - A: Datum
  - B: Uhrzeit
  - C: Art der Veranstaltung
  - D: Kino
  - E: 35millimeter
  - F: Preis
  - G: Anzahl der Besucher
  - H: Ansprechpartner
  - I: Bemerkungen
- Der Dateipfad ist innerhalb eines Jahres gleich und ändert sich üblicherweise mit der neuen Jahresdatei. Bei fehlender Quelldatei fragt die App nach dem neuen Pfad und speichert ihn.
- Die Quelle wird beim Programmstart und auf ausdrücklichen Klick auf „Import aktualisieren“ erneut eingelesen.
- Vor dem Einlesen soll die App bitten, die Quelldatei in Excel zu schließen. Der Nutzer kann stattdessen „Trotzdem fortfahren“ wählen.
- Der Import erfolgt direkt aus der Excel-Datei und soll Excel nicht automatisieren. Die Excel-Meldung zum unbekannten Dateiersteller ist daher beim Direktimport normalerweise nicht relevant.
- Änderungen an Quelldaten sollen nach erneutem Import in den Dienstplan übernommen werden.

### Datum, Uhrzeit und Korrekturen

- Ein Datum kann als Wochentagskürzel, Zeilenumbruch und Datum (`DD.MM.` oder `DD.MM.YYYY`) vorliegen oder als Datumsbereich mit „bis“ zwischen Start- und Enddatum.
- Ein Datumsbereich gilt einschließlich Start- und Enddatum für jeden Tag. Uhrzeiten gelten für die jeweiligen Eventtage; wo sie fehlen oder manuell angepasst werden müssen, soll die App zur Eingabe auffordern.
- Die Einträge sind zeitlich sortiert. Bei fehlender Jahreszahl soll das Jahr anhand der chronologischen Reihenfolge und der datierten Nachbareinträge ergänzt werden. Unklare oder ungültige Datumsangaben müssen korrigiert oder ignoriert werden können.
- Wenn sich ein manuell korrigierter Importwert später nicht geändert hat, bleibt die Korrektur bestehen. Hat sich der Quelldatensatz geändert, fragt die App, ob der Importwert übernommen oder der manuelle Wert beibehalten werden soll. Das gilt für alle importierten Felder.
- In der Uhrzeitspalte kann eine Startzeit oder eine zweite, separate Vorstellung stehen. Beide Vorstellungen werden unabhängig behandelt. Eine Dauer oder Endzeit wird nicht benötigt.
- Wenn für einen einzelnen Eventtag keine Uhrzeit vorhanden ist, markiert die App alle an diesem Tag arbeitenden Personen und zeigt einen Hinweis.

### Zuordnung und Hinweise

- Maßgeblich sind Datum, Uhrzeit, Schicht und Mitarbeiter-ID, nicht ein Namensvergleich.
- Die Schicht, in der eine Vorstellung startet, wird markiert und erhält eine Notiz mit Art, Kino und Uhrzeit.
- Eine Vorstellung in beiden Schichten (einschließlich der Übergabe-Überlappung) markiert beide Schichten.
- Zusätzlich erhält die unmittelbar vorhergehende Schicht in chronologischer Reihenfolge einen Vorbereitungs-Hinweis. Das kann die Schicht am Vortag sein. Beispiel: Ein Event am Dienstag um 10:00 betrifft Schicht 1 am Dienstag; der Vorbereitungshinweis gehört zur vorhergehenden Schicht am Montagabend.
- Ist die Vorbereitungs-Schicht noch unbesetzt, erscheint der Hinweis in der leeren Schichtzelle und bleibt dort nach dem Eintragen einer Person erhalten.
- Events außerhalb der regulären Schichtzeiten werden wie unvollständig besetzte Schichten behandelt. Beim Beenden soll die App warnen und das Beenden verhindern, bis der Nutzer die Schicht bearbeitet oder ausdrücklich „Trotzdem beenden“ wählt.

## 6. Excel-Export und E-Mail

### Excel

- Der Excel-Export ist zwingend und soll die bestehende Arbeitsmappe möglichst originalgetreu nachbilden.
- Der Standardzeitraum umfasst den aktuellen Monat und den Folgemonat.
- Zusätzlich muss „Export Zeitraum ändern“ sowie ein ganzjähriger Export auswählbar sein.
- Die in Abschnitt 3 genannten HR-Stundensummen sind Pflichtbestandteile.
- PDF-Export ist optional.

### Outlook

- Auf dem Ziel-PC ist klassisches Outlook (Office Professional Plus 2016) vorgesehen.
- Die App soll einen Outlook-Entwurf mit der exportierten Excel-Datei als Anhang erstellen, niemals automatisch senden.
- Alle aktiven Mitarbeitenden kommen in „An“, HR in „Cc“. Weitere Standardempfänger sollen konfigurierbar sein.
- E-Mail-Adressen der Mitarbeitenden werden in der App hinterlegt.
- Standardbetreff: `Dienstplan ` gefolgt vom aktuellen Datum.
- Der Nachrichtentext soll freundlich und übersichtlich sein, beispielsweise mit einer kurzen Begrüßung und einer Liste aller Sonderveranstaltungen im exportierten Zeitraum.
- Ein gewöhnlicher `mailto:`-Link unterstützt Anhänge nicht zuverlässig; die Umsetzung soll daher das verfügbare Outlook auf dem Ziel-PC berücksichtigen.

## 7. Prüfung und offene Deployment-Punkte

Vor dem produktiven Einsatz sind auf dem Ziel-PC zu prüfen:

- IT-Freigabe und tatsächlicher Start der EXE.
- Schreibzugriff auf den ausgewählten Datenbank-/Sicherungsordner.
- Erstellung eines Outlook-Entwurfs einschließlich Excel-Anhang.
- Import und korrekte Interpretation anhand der tatsächlichen Quell- und Dienstplan-Arbeitsmappen.

Diese Punkte sind technische Freigaben bzw. Tests und keine noch offenen fachlichen Anforderungen.
