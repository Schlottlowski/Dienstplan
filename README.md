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

Die Dienstplanansicht startet standardmäßig als Mitarbeitenden-Matrix: Tage stehen
in den Zeilen, Mitarbeitende in den Spalten. Pro Zelle kann Schicht 1, Schicht 2,
Urlaub oder Krankheit ausgewählt werden; freie Zellen bleiben leer. Über
„Zur Schichtansicht“ lässt sich zur bisherigen Ansicht wechseln. Die Auswahl der
Ansicht bleibt gespeichert.

Lokale Datenbanken und Build-Artefakte werden nicht versioniert.

Die priorisierten weiteren Arbeiten sind in
[NÄCHSTE_SCHRITTE.md](./NÄCHSTE_SCHRITTE.md) dokumentiert.
