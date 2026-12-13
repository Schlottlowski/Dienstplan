# Dienstplan – Projektempfehlung: Von Excel/VBA zur Desktop-App

Stand: 05.12.2026
Grundlage: Analyse der Arbeitsmappe „Dienstplan_Template_Makros_Repariert“ (12 Monatsblätter, Einstellungen, VBA-Module). Der Code wurde gelesen, aber nicht ausgeführt.

---

## 1. Kurzfazit

- Die eigentliche Dienstplan-Logik ist klein (ca. 120 Zeilen: Gegenschicht, Endzeiten, Stunden).
- Rund 90 % des VBA-Codes (ca. 1.280 Zeilen insgesamt) sind Excel-Mechanik: Spalten verschieben, Schutz setzen, bedingte Formatierungen neu aufbauen, Reserveblöcke verwalten, Layout migrieren.
- Damit ist die Grenze von Excel als Plattform erreicht. Jede weitere Funktion, die am Layout hängt, macht die spätere Migration teurer.
- **Empfehlung:** Eine portable Windows-App (eine EXE, keine Installation, keine Administratorrechte), Daten in einer SQLite-Datei, Excel nur noch für Import und Export.

---

## 2. Rahmenbedingungen (vom Auftraggeber bestätigt)

| Punkt | Stand |
|---|---|
| Betriebssystem | Windows 10 |
| Rechte | Keine Administratorrechte |
| EXE-Dateien | Sollen laut Aussage ausführbar sein (vorab testen, siehe Abschnitt 7) |
| Webserver | Nicht möglich |
| Nutzer | Immer nur eine Person arbeitet am Plan |
| Excel | Lokal installiert |
| Sonderveranstaltungen | Werden aus einer anderen Excel-Datei gelesen und personengebunden angezeigt |

---

## 3. Befunde aus der VBA-Analyse

### 3.1 Aufbau

| Modul | Aufgabe | Bewertung |
|---|---|---|
| `Modul3` | Berechnung (Gegenschicht, Ende, Stunden), Direkteingabe, Aktualisierung | Kernlogik, brauchbar |
| `Modul4` | Mitarbeiterverwaltung, Reserveblöcke, Layoutumstellung, bedingte Formatierung | Größtes Risiko, sehr aufwendig |
| `Modul2` | Button „Tabellen leeren“ | Funktioniert, hat Widersprüche |
| `Modul1` | `FormelnWiederherstellen` | Veraltet, sollte entfernt werden |
| `DieseArbeitsmappe` | Neuberechnung beim Öffnen und bei jeder Änderung | Sinnvoll, aber an Desktop-Excel gebunden |

### 3.2 Fehler und Risiken

1. **`Modul1` ist veraltet und gefährlich.** Es schreibt Formeln auf Basis der alten Spalten V:Y. Nach der Layoutumstellung liegen die Eingaben in AQ:AT, und B:C sowie E:F enthalten Makro-Ergebnisse. Ein versehentlicher Aufruf würde diese überschreiben. Die Meldung behauptet außerdem, der Schreibschutz sei wiederhergestellt, obwohl die Schutzzeilen auskommentiert sind.
2. **Die Regeln stehen doppelt im Code** (als Formeltext in `Modul1` und als VBA in `Modul3`). Eine Regeländerung muss an zwei Stellen erfolgen.
3. **Die Schutzlogik widerspricht sich.** `MakroSchreibzugriff` setzt `UserInterfaceOnly`, damit das Makro trotz Schutz schreiben darf. `TabellenLeeren` und `MitarbeiterAnwenden` brechen aber ab, sobald ein Blatt geschützt ist.
4. **Beschreibungen widersprechen sich.** Der Dialog in `TabellenLeeren` sagt, Notizen blieben erhalten. Auf der Einstellungsseite steht, dass Notizen gelöscht werden.
5. **Umlaute in `Modul4` sind teilweise kaputt** (z. B. „ben?tigt“, „Reservebl?cke“), wahrscheinlich durch die Reparatur der Datei.
6. **`Januar!A1` lautet „Dienstplan Projektion Februar 2027“.** Vermutlich ein Fehler in der Titelformel oder ein kopierter Text.

### 3.3 Fest im Code verdrahtet

- Blattnamen der zwölf Monate.
- Zuordnung MA001 bis MA013 zu Spalten (`FesterMitarbeiterSlot`).
- Zeile 35 als ID-Zeile, Spalten 20 bis 38 als Reserveblöcke. Daraus folgt eine harte **Obergrenze von 13 Mitarbeitern**.
- Fachregeln: Schicht 1 endet um 18:30; Schicht 2 endet freitags und samstags um 01:00, sonst um 00:00; Urlaub und Krank zählen 8 Stunden. Diese Werte stehen nicht in den Einstellungen.
- Nicolai und Lotterschmid (MA001 und MA002) sind als Gegenschicht-Paar fest eingebaut.

### 3.4 Grenzen von Excel

- Die Überschneidungsprüfung (bedingte Formatierung) wächst quadratisch mit der Mitarbeiterzahl. Der Code enthält bereits eine Notbremse bei 7.500 Zeichen.
- Makros laufen nicht in Excel im Browser oder auf dem Handy.
- Parallele Bearbeitung einer `.xlsm` ist praktisch nicht möglich.

---

## 4. Empfehlung: Portable Desktop-App

| Baustein | Entscheidung | Begründung |
|---|---|---|
| Programm | Eine einzelne EXE in C#/.NET, bevorzugt mit WPF, self-contained | Läuft ohne Installation und ohne Administratorrechte; WPF ermöglicht modernere Layouts und bessere Datenbindung als WinForms |
| Daten | Eine SQLite-Datei neben der EXE | Eine Person arbeitet allein; die Datei ist leicht zu sichern |
| Excel einlesen | Direkt aus der `.xlsx` (z. B. ClosedXML) | Funktioniert auch ohne installiertes Excel |
| Excel ausgeben | Plan als `.xlsx`, optional PDF | Der Plan bleibt in gewohnter Form weitergebbar |
| Excel-Automatisierung (COM) | Nicht verwenden | Anfällig bei Versionen und offenen Fenstern |

### Alternativen

- **Python, verpackt zu einer EXE:** Schneller zu schreiben, aber größere Datei, und Virenscanner melden verpackte Python-Programme häufiger.
- **Einzelne HTML-Datei mit JavaScript:** Nur sinnvoll, falls EXE-Dateien doch blockiert werden. Dateizugriff läuft über Dialoge, das Verhalten hängt vom Browser ab und müsste vorab getestet werden.
- **Nicht empfohlen:** Electron (zu schwer), Web-App mit Server (ausgeschlossen), Power Apps/SharePoint (Cloud, Lizenzen und Rechte nötig).

---

## 5. Sonderveranstaltungen: Markierung und Notiz

### 5.1 Anforderung

- Die Veranstaltungen werden aus einer anderen Excel-Datei gelesen.
- Wer in der Schicht arbeitet, in der die Veranstaltung stattfindet, erhält eine **Markierung und eine Notiz**.

### 5.2 Regel

1. Die Quell-Excel wird eingelesen. Jede Veranstaltung hat Datum, Beginn, Ende und Bezeichnung.
2. Für jeden Tag vergleicht die App den Zeitraum der Veranstaltung mit der Schicht jeder Person.
3. Überschneidet sich die Veranstaltung mit der Schicht, bekommt genau diese Person eine Markierung und eine Notiz mit Bezeichnung und Uhrzeit.
4. Liegt die Veranstaltung in beiden Schichten, werden beide Personen markiert.
5. Schichten über Mitternacht (bis 00:00 oder 01:00) werden mitgerechnet.
6. Ändert sich der Plan, wird die Markierung neu berechnet.
7. Eine Veranstaltung ohne Uhrzeit wird nicht geraten: Die App markiert alle, die an dem Tag arbeiten, und zeigt einen Hinweis.

### 5.3 Wichtige Designentscheidung

Die Zuordnung darf **nicht über Namen** laufen. Es gibt bereits „Lotterschmid“ und „Lotterschmid.M“. Die Zuordnung ergibt sich bewusst aus den Zeiten und der Mitarbeiter-ID, nicht aus einem Textvergleich.

---

## 6. Vorgeschlagenes Datenmodell

| Tabelle | Inhalt |
|---|---|
| Mitarbeiter | ID (MA001 …), Name, Aktiv (Ja/Nein), Rolle, Reihenfolge |
| Einstellungen | Jahr, Schicht 1 Beginn, Schicht 2 Beginn, Mindeststunden pro Tag, Überschneidung ab (Std), Ende Schicht 1 (18:30), Ende Schicht 2 an Fr/Sa (01:00) und sonst (00:00), Stunden für Urlaub/Krank (8) |
| Schichten | Datum, Mitarbeiter-ID, Start, Ende, Kennzeichen (X/U/K), manuell oder automatisch |
| Ferien | Bezeichnung, Von, Bis |
| Kinowoche | Bezeichnung, Von, Bis |
| Sonderveranstaltungen | Datum, Beginn, Ende, Bezeichnung, Quelle/Importdatum |
| Hinweise (berechnet) | Datum, Mitarbeiter-ID, Veranstaltung, Notiztext |

---

## 7. Vorgehen

1. **EXE-Test:** Eine kleine „Hallo“-EXE auf dem Zielrechner starten. Prüfen, ob sie durchkommt und ob Windows (SmartScreen) eine Warnung zeigt.
2. **Datenübernahme:** Mitarbeiter, Ferien, Kinowoche und Einstellungen aus dieser Arbeitsmappe übernehmen.
3. **Rechenkern:** Gegenschicht, Endzeiten und Stunden neu schreiben und gegen die Excel prüfen (Testfälle mit erwarteten Ergebnissen).
4. **Monatsansicht und Eingabe**, dazu Export nach Excel.
5. **Import der Sonderveranstaltungen** mit der Markierungsregel aus Abschnitt 5.
6. **Parallelbetrieb:** Ein bis zwei Monate lang läuft die Excel weiter, danach wird abgelöst.

### Zwischenschritte, falls die App noch nicht startet

- `Modul1` aus der Excel entfernen.
- Widersprüche bei Schutz und Notizen bereinigen.
- Fachregeln (18:30, 01:00, 8 Stunden) in die Einstellungen verlegen.
- Keine weiteren VBA-Erweiterungen am Layout.

---

## 8. Offene Fragen

1. Wie sieht die Excel mit den Sonderveranstaltungen aus (Spalten, **Uhrzeit von/bis**, Bezeichnung)? Ohne Uhrzeit kann die Schicht nicht abgeleitet werden.
2. Wer baut und kompiliert die App? Gibt es eine Entwicklungsumgebung (.NET SDK) auf einem anderen Rechner?
3. Soll die Veranstaltung auch in die Arbeitsstunden eingehen, oder nur als Markierung und Notiz erscheinen?
4. Läuft die EXE tatsächlich auf dem Zielrechner (Ergebnis des Tests aus Abschnitt 7)?

---

## 9. Hinweise

- Die Analyse beruht auf dem Lesen des Codes. Es wurde nichts ausgeführt oder getestet.
- Eine EXE kann in dieser Umgebung nicht gebaut oder getestet werden. Code, Datenmodell und Testfälle lassen sich vorbereiten; Bauen und Ausprobieren erfolgt auf einem Rechner mit .NET SDK.
