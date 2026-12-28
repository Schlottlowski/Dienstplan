# Dienstplan-App

Die bestehende Excel/VBA-Loesung wird schrittweise durch eine portable Windows-Desktop-App ersetzt.

## Entwicklung

Voraussetzungen:

- .NET 9 SDK
- Windows 10 oder neuer
- Visual Studio 2022 oder VS Code mit C#-Extension
- Microsoft Outlook fuer die spaetere E-Mail-Erstellung

Die verwendete SDK-Version wird durch `global.json` festgelegt.

Erste Einrichtung:

```powershell
dotnet restore .\Dienstplan.sln
dotnet build .\Dienstplan.sln
dotnet test .\Dienstplan.sln
```

In VS Code stehen die Tasks `Dienstplan: Build`, `Dienstplan: Test` und
`Dienstplan: Publish portable` zur Verfügung.

Tests ausfuehren:

```powershell
dotnet test .\Dienstplan.sln
```

Die Desktop-Anwendung starten:

```powershell
dotnet run --project .\Dienstplan.App\Dienstplan.App.csproj
```

Eine portable x64-Version fuer Windows erzeugen (self-contained, .NET-Runtime
enthalten, keine Installation, keine Adminrechte):

```powershell
.\scripts\Publish-Portable.ps1          # Ordner + ZIP unter artifacts\
.\scripts\Publish-Portable.ps1 -NoZip   # nur Ordner
```

Die resultierende EXE steht unter
`artifacts\publish-win-x64\Dienstplan.App.exe`, das ZIP unter
`artifacts\Dienstplan-portable-win-x64.zip` (ca. 65 MB; `artifacts/` ist per
`.gitignore` ausgeschlossen). Die Vorlage
`Dienstplan_Template_Makros_Repariert.xlsm` wird fuer Build und Publish
automatisch mit dem Programm ausgegeben.

## Portable Nutzung und Datenpfad

- ZIP auf dem Ziel-PC in einen beliebigen, beschreibbaren Ordner entpacken und
  `Dienstplan.App.exe` starten.
- Die SQLite-Datenbank (`dienstplan.sqlite`, plus `-wal`/`-shm`) liegt standardmaessig unter
  `%LOCALAPPDATA%\Dienstplan\` (pro Windows-Benutzer, nicht im Programmordner).
- Optional kann ueber die Umgebungsvariable `DIENSTPLAN_DATA_DIR` ein anderer Datenordner
  gesetzt werden (z. B. `set DIENSTPLAN_DATA_DIR=D:\Dienstplan-Daten` vor dem Start).
  Der Ordner wird bei Bedarf angelegt. Eine Auswahl per Dialog beim ersten Start gibt es
  noch nicht (offen). Die Variable kann zudem lokal fuer Tests genutzt werden.
- Die Datenbank bei Umzug auf einen anderen PC manuell mitkopieren (App vorher schliessen).
- SQLite-WAL erfordert ein lokales Dateisystem; Netzlaufwerke als Datenordner vermeiden.

## Ziel-PC-Pruefliste

- [ ] Windows 10/11 x64 (keine .NET-Installation noetig)
- [ ] ZIP entpackt, Start ohne Adminrechte moeglich
- [ ] SmartScreen: Die EXE ist nicht signiert. Bei der Meldung „Der Computer wurde durch
      Windows geschuetzt“ → „Weitere Informationen“ → „Trotzdem ausfuehren“; bei ZIP aus
      dem Internet/Share ggf. vorher Eigenschaften → „Zulassen“ (Mark of the Web) oder
      IT-Freigabe/AppLocker-Ausnahme einholen
- [ ] Schreibrechte: Datenordner (Standard `%LOCALAPPDATA%\Dienstplan`) beschreibbar;
      nach dem Start entsteht `dienstplan.sqlite`, nach Aenderung/Schliessen bleibt Datenstand erhalten
- [ ] Excel 2016 (Office Pro Plus): Excel-Export oeffnet in Excel, Monatsblaetter korrekt
- [ ] Outlook 2016 (klassisch, per COM): „Excel-Export“ → Outlook-Entwurf mit Anhang,
      An/Cc/Betreff/Text korrekt, nichts wird gesendet; Outlook und App mit gleichem Benutzer/gleicher
      Rechteebene (nicht eine erhoeht) starten
- [ ] Excel-Erstuebernahme mit den echten Dienstplan- und Veranstaltungs-Arbeitsmappen:
      Ergebnis mit dem Original vergleichen
- [ ] Ergebnis (Datum, PC, Versionen, Abweichungen) hier bzw. im Issue #5 dokumentieren

Stand: Pruefung auf dem Ziel-PC steht noch aus.

Über „Excel-Erstübernahme“ kann die bestehende Arbeitsmappe einmalig eingelesen werden.
Mitarbeitende, Ferien, Schulkinowochen und Einstellungen werden übernommen;
bereits eingetragene Schichten werden nicht importiert.

## Ferien aus dem Internet

Bayerische Schulferien (Region `DE-BY`) werden über die freie
[OpenHolidays API](https://openholidaysapi.org) (kein API-Key; übertragen werden nur
Region und Zeitraum) abgerufen: automatisch beim Start, wenn für das aktuelle Jahr
(ab November auch das Folgejahr) keine Ferien vorhanden sind, oder über „Ferien" →
„Aus Internet laden" (aktuelles + Folgejahr). Änderungen werden erst nach
Bestätigung übernommen, manuelle Einträge bleiben erhalten. Bei fehlender
Verbindung/Fehler erscheint nur eine Meldung (beim Autostart keine); die manuelle
Erfassung funktioniert weiter. Lizenz der Daten: siehe Hinweise der OpenHolidays API.

In Schicht- und Matrixansicht sind Ferientage dezent gelb hinterlegt; der Tooltip der
Datumszelle nennt den Feriennamen (und ggf. Schulkinowoche). Logik: `HolidayCalendar`.

## Excel-Export

„Excel-Export“ fragt zuerst den Zeitraum ab: Standard (aktueller + Folgemonat),
ganzes Jahr oder benutzerdefiniert (ganze Monate, höchstens 12, da je Monatsname
ein Blatt der Vorlage verwendet wird). Pro Monatsblatt: Tages- und Monatssummen je
Mitarbeitenden (inkl. Urlaub/Krank je 8 h), „Tag gearbeitet“ getrennt von den
Gutschriften, Gesamtsummen, Hinweise je Tag (Sonderveranstaltungen, Übergabe,
Vorbereitung, manuelle Schichtzeiten) und eine Liste der Sonderveranstaltungen.

## Hinweise in der Tageszeile und Änderungsprotokoll

Die Hinweisspalte zeigt getrennte Zustände mit Symbol je Schicht: ● Ereignis,
⇄ Übergabe, ◷ Vorbereitung (auch bei unbesetzter Schicht), ✎ manuelle Zeit,
⚠ Warnung und ⓘ Import-/Korrekturhinweis (importiertes Event mit manuell
korrigierten Feldern). Im Änderungsprotokoll landen zusätzlich Excel-Erstübernahme,
Event-Import (neu/geändert/entfernt, Konfliktauflösung) und die automatische
Zuordnung von Events zu Schichten. Tage mit protokollierter Änderung zeigen ein
✎ (Spalte „Änderung“, in der Matrixansicht neben dem Datum); der Tooltip nennt
die letzte Änderung (Zeitpunkt, alt → neu, Art/Quelle).

## Outlook-Entwurf

Nach dem Excel-Export fragt die App, ob ein Outlook-Entwurf erstellt werden soll
(klassisches Outlook per COM, wird nur angezeigt, nie gesendet). Die Excel-Datei ist
angehängt; „An“ = aktive Mitarbeitende mit gültiger E-Mail-Adresse, „Cc“ = unter
Einstellungen → „Outlook Cc“ hinterlegte Adressen (HR und weitere, mit `;` getrennt).
Betreff: `Dienstplan TT.MM.JJJJ` (heutiges Datum); Text: Begrüßung und Liste der
Sonderveranstaltungen im Exportzeitraum.

Annahmen: HR hat keine eigene Konfiguration, sondern steht in der Cc-Liste.
Mitarbeitende ohne gültige Adresse werden gemeldet und übersprungen; Duplikate
werden entfernt. Ist Outlook nicht installiert, erscheint eine Fehlermeldung
(Export bleibt erhalten). Test auf dem Ziel-PC steht noch aus.

PDF-Export (Prüfung, nicht umgesetzt): Er ist optional. Machbar wäre ein Druck
aus Excel/Outlook-Umfeld (Office „Als PDF speichern“) oder eine eigene
PDF-Bibliothek (Lizenz prüfen, z. B. QuestPDF). Empfehlung: erst nach Abschluss
des Excel-/Outlook-Workflows entscheiden.

Die Dienstplanansicht startet standardmäßig in der Schichtansicht. Über
„Mitarbeitende“ (Seitenleiste) → „Neuer Mitarbeiter“ werden Mitarbeitende angelegt
(Name Pflicht und eindeutig, Rolle Vollzeit/Aushilfe, Reihenfolge, E-Mail); Schichtansicht,
Matrix und Auswahllisten werden danach aktualisiert.
„Zur Mitarbeitenden-Matrix“ lässt sich zur Matrix wechseln; die Auswahl der
Ansicht bleibt gespeichert.

Lokale Datenbanken und Build-Artefakte werden nicht versioniert.

Die priorisierten weiteren Arbeiten sind in
[NÄCHSTE_SCHRITTE.md](./NÄCHSTE_SCHRITTE.md) dokumentiert.

## Implementierte Funktionen

### Oberfläche
- Einheitliches Design-System (Farben und Control-Styles) in `Dienstplan.App/App.xaml`.
- Sidebar mit Navigation, Topbar mit Monatswechsel, „Heute", Umschalter
  Schichten/Matrix, „Mehr"-Menü (Import, Veranstaltungen), Export und Speichern
  inklusive „Ungespeichert"-Anzeige.
- Raster: Wochenenden und heutiger Tag hervorgehoben, Schicht 1/2 farbig, Veranstaltungsmarker (●, blau)
  mit Tooltip, Infomarker (ⓘ, blau), Warnmarker (⚠, orange). Die Schichtansicht zeigt je Schicht nur Mitarbeitende und Zeit; Urlaub,
  Krank und Blocker werden ausschließlich in der Matrixansicht gesetzt (farbig) und belegen
  in der Schichtansicht keine Schicht. Bestehende Einträge bleiben beim Bearbeiten erhalten.
- Gegenschicht: Nach dem Setzen einer Arbeitsschicht (Früh/Spät, jeder Wochentag) erscheint
  eine Auswahl freier Vollzeitkräfte; ein Klick weist die Gegenschicht zu, „Keine“ bricht ab.
  Nicht angeboten bei belegter Gegenschicht, Urlaub/Krank, Löschen oder bereits am Tag eingetragenen Personen.
  Gibt es genau eine freie Vollzeitkraft, wird die Gegenschicht ohne Dialog automatisch zugewiesen.
  Nur in der Schichten-Ansicht und nur an Samstag/Sonntag wird zusätzlich der Mitarbeiter der
  ersten Schicht angeboten („Name (Beide Schichten)“); die Auswahl setzt ihn auf „Beide“.
- „Beide“: Übernimmt eine Person Schicht 1 und 2 am selben Tag, wählt man in der Matrix „Beide“
  (in der Schichtansicht entspricht dieselbe Person in beiden Schichten „Beide“). Die Person gilt für
  beide Schichten (keine Besetzungswarnung, keine Gegenschicht-Abfrage); Stunden und Excel-Zeiten
  umfassen den Beginn von Schicht 1 bis zum Ende von Schicht 2.
- Fußzeile: Monatssumme (gutgeschrieben inkl. Urlaub/Krank je 8 h, davon gearbeitet).

### Warnungen (Seitenpanel)
Schichtbezogene Warnungen stehen in einem Panel rechts, das über den Menüpunkt
„Warnungen" (mit Anzahl-Badge) ein- und ausgeklappt wird. Ein Klick auf eine
Warnung springt zum betroffenen Tag im Raster. Das frühere Popup-Fenster entfällt.
Doppelt vergebene Schichten (zwei Mitarbeitende mit derselben Schicht an einem Tag) werden
gemeldet; „Beide" zählt für Schicht 1 und 2, derselbe Mitarbeiter mit „Beide" löst keine Warnung
aus. Urlaub, Krank und Blocker zählen nicht als Besetzung; Wochenende und Events sind keine Ausnahme.

**Info vs. Warnung (Severity):** Einträge haben eine Schwere (`RuleSeverity`).
- **Warnung** (orange ⚠): echte Planungsprobleme, z. B. Unterbesetzung, fehlende
  Mitarbeiterzuordnung, fehlende Event-Uhrzeit, Event außerhalb der Schichten. Neue
  Regeln sind standardmäßig Warnungen.
- **Info** (blau ⓘ): zur Kenntnis, z. B. Schichtzeit-Änderungen (manuelle Abweichung
  über der Warngrenze); Sonderveranstaltungen (●) und Import-/Zeithinweise sind
  ebenfalls Infos und blau bzw. neutral dargestellt.

Das Panel listet Warnungen vor Infos; das Badge im Menü zählt nur Warnungen. Tage
zeigen ⚠ und/oder ⓘ, die Fußzeile fasst beides getrennt zusammen.
