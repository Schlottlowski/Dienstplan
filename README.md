# Dienstplan-App

Die bestehende Excel/VBA-Loesung wird schrittweise durch eine portable Windows-Desktop-App ersetzt.

## Entwicklung

Voraussetzungen:

- .NET 9 SDK
- Windows 10
- Microsoft Outlook fuer die spaetere E-Mail-Erstellung

Tests ausfuehren:

```powershell
dotnet test .\Dienstplan.sln
```

Die Desktop-Anwendung starten:

```powershell
dotnet run --project .\Dienstplan.App\Dienstplan.App.csproj
```

Über „Excel-Erstübernahme“ kann die bestehende Arbeitsmappe einmalig eingelesen werden.
Mitarbeitende, Ferien, Schulkinowochen und Einstellungen werden übernommen;
bereits eingetragene Schichten werden nicht importiert.

Die Dienstplanansicht startet standardmäßig in der Schichtansicht. Über
„Zur Mitarbeitenden-Matrix“ lässt sich zur Matrix wechseln; die Auswahl der
Ansicht bleibt gespeichert.

Lokale Datenbanken und Build-Artefakte werden nicht versioniert.

Die priorisierten weiteren Arbeiten sind in
[NÄCHSTE_SCHRITTE.md](./NÄCHSTE_SCHRITTE.md) dokumentiert.

## Implementierte Funktionen

### Warnungen (Popup Window)
Schichtbezogene Warnungen und Alerte werden nun in einem Popup-Fenster angezeigt, aufgerufen über den "Warnungen"-Button in der Navigationsleiste. 

Die Warnungen sind nicht mehr dauerhaft sichtbar, sondern können bei Bedarf durch Klicken auf die Navigations-Schaltfläche aufgerufen werden. Dies ersetzt die vorherige kollabierbare Warnungs-Spalte.
