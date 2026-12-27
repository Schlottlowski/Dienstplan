# Naechste Schritte

Stand: 06.12.2026

Die fachlichen Anforderungen sind in
[Dienstplan_Anforderungen.md](./Dienstplan_Anforderungen.md) festgelegt.
Die technische Umsetzung erfolgt schrittweise in priorisierter Reihenfolge.

## 1. Sonderveranstaltungen importieren

Stand 27.12.2026: Import, Parser, Quellpfad, Auto-Import beim Start, Konflikt-Sammeldialog
und Lesen bei geöffneter Excel sind umgesetzt. Offen: Dialog für fehlende/unklare
Uhrzeiten und Datumskorrekturen, Vorbereitungshinweise in leeren Zellen,
Beenden-Warnung mit „Trotzdem beenden“.

- Excel-Datei mit ClosedXML direkt einlesen; Excel nicht automatisieren.
- Spalten A bis I und den Quellpfad verwalten.
- Datumsausdruecke, Zeilenumbrueche, Wochentagskuerzel und Datumsbereiche verarbeiten.
- Startzeiten und eine zweite Vorstellung pro Eventtag uebernehmen.
- Manuelle Importkorrekturen dauerhaft erhalten.
- Bei geaenderter Quelldatei Importwert und manuellen Wert vergleichbar anzeigen.
- Fehlende oder unklare Uhrzeiten in einem Eingabe-/Konfliktdialog erfassen.
- Veranstaltungsschichten, Uebergabe-UEberlappungen und Vorbereitungsschichten berechnen.
- Hinweise auch in leeren Schichtzellen erhalten.
- Ereignisse ausserhalb der regulaeren Schichtzeiten beim Beenden beruecksichtigen.

## 2. Excel-Export vervollstaendigen

- Bestehende Monatsdarstellung moeglichst originalgetreu erzeugen.
- Standard fuer aktuellen Monat plus Folgemonat verwenden.
- Auswahl eines frei waehlbaren Exportzeitraums ermoeglichen.
- Ganzjaehrigen Export ermoeglichen.
- Tagesgesamtstunden, Monatssumme je Mitarbeiter und Gesamtmonatssumme ausgeben.
- Tatsächlich gearbeitete Stunden getrennt von Urlaub und Krankheit ausweisen.
- Urlaub und Krankheit jeweils mit 8 Stunden in den Gesamtsummen beruecksichtigen.
- Sonderveranstaltungen und Hinweise in den Export uebernehmen.
- PDF als optionales Folgeformat pruefen.

## 3. Outlook-Entwurf erstellen

- Klassisches Outlook auf dem Ziel-PC ueber COM ansprechen.
- Die exportierte Excel-Datei als Anhang fuer einen Entwurf verwenden.
- Aktive Mitarbeitende in „An“ setzen.
- HR-Adresse und weitere Standardempfaenger in „Cc“ setzen.
- Standardbetreff „Dienstplan “ plus aktuelles Datum verwenden.
- Liste der Sonderveranstaltungen in den exportierten Zeitraum aufnehmen.
- Entwurf niemals automatisch versenden.

## 4. Fehlende Fachdialoge ergaenzen

- Einstellungen fuer Schichtzeiten und Gutschriften bearbeiten.
- Manuelle Start- und Endzeiten pro Schicht verwalten.
- Dauerhafte Manuellkennzeichen vor automatischen Neuberechnungen schuetzen.
- Ferien manuell erfassen und aenderbare Internetdaten bestaetigen.
- Schulkinowochen als Zeitraeume verwalten.
- Fehlende Mitarbeiterzuordnung, unvollstaendige Besetzung und Konflikte bestaetigen.

## 5. Portable Bereitstellung vorbereiten

- Desktop-Anwendung als portable, selbststaendige Windows-EXE veroeffentlichen.
- Keine Installation und keine Administratorrechte voraussetzen.
- Datenordner beim ersten Start beziehungsweise bei der Auswahl pruefen.
- Schreibzugriff und SQLite-WAL-Dateien auf dem Ziel-PC testen.
- Outlook-Anhangserstellung auf Office Professional Plus 2016 pruefen.
- Import der echten Dienstplan- und Veranstaltungs-Arbeitsmappen vergleichen.
- IT-Freigabe, Start und SmartScreen-Verhalten auf dem Ziel-PC dokumentieren.

## Empfohlener naechster Schwerpunkt

Als naechsten Arbeitsschritt den **Sonderveranstaltungsimport** umsetzen.
Diese Funktion ist fachlich am umfangreichsten und legt die Datenstruktur fuer
Hinweise, Besetzungswarnungen, Excel-Export und Outlook-Nachricht fest.
