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

Eine portable x64-Version fuer Windows erzeugen:

```powershell
dotnet publish .\Dienstplan.App\Dienstplan.App.csproj `
  --configuration Release `
  --runtime win-x64 `
  --self-contained true `
  --output .\artifacts\publish-win-x64
```

Die resultierende EXE steht unter
`artifacts\publish-win-x64\Dienstplan.App.exe`. Die SQLite-Datenbank wird unter
`%LOCALAPPDATA%\Dienstplan\dienstplan.sqlite` gespeichert. Die Vorlage
`Dienstplan_Template_Makros_Repariert.xlsm` wird fuer Build und Publish
automatisch mit dem Programm ausgegeben.

Über „Excel-Erstübernahme“ kann die bestehende Arbeitsmappe einmalig eingelesen werden.
Mitarbeitende, Ferien, Schulkinowochen und Einstellungen werden übernommen;
bereits eingetragene Schichten werden nicht importiert.

## Excel-Export

„Excel-Export“ fragt zuerst den Zeitraum ab: Standard (aktueller + Folgemonat),
ganzes Jahr oder benutzerdefiniert (ganze Monate, höchstens 12, da je Monatsname
ein Blatt der Vorlage verwendet wird). Pro Monatsblatt: Tages- und Monatssummen je
Mitarbeitenden (inkl. Urlaub/Krank je 8 h), „Tag gearbeitet“ getrennt von den
Gutschriften, Gesamtsummen, Hinweise je Tag (Sonderveranstaltungen, Übergabe,
Vorbereitung, manuelle Schichtzeiten) und eine Liste der Sonderveranstaltungen.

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
- Raster: Wochenenden und heutiger Tag hervorgehoben, Schicht 1/2, Urlaub und
  Krank farbig, Veranstaltungsmarker (●) mit Tooltip, Warnmarker (⚠).

### Warnungen (Seitenpanel)
Schichtbezogene Warnungen stehen in einem Panel rechts, das über den Menüpunkt
„Warnungen" (mit Anzahl-Badge) ein- und ausgeklappt wird. Ein Klick auf eine
Warnung springt zum betroffenen Tag im Raster. Das frühere Popup-Fenster entfällt.
