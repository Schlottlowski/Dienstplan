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

Lokale Datenbanken und Build-Artefakte werden nicht versioniert.
