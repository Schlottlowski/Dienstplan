# Grundlage: Windows-Installer

Dieses Dokument beschreibt Anforderungen und Arbeitsschritte für einen Windows-Installer
der Dienstplan-App. Es ist eine Implementierungsgrundlage, noch kein Installer-Script.

## Ziel und Umfang

- Ein einzelner x64-Installer installiert die App unter Windows 10/11.
- Die App bleibt self-contained; auf dem Ziel-PC muss keine .NET-Runtime installiert sein.
- Installation und Start funktionieren ohne Administratorrechte.
- Der Installer legt einen Eintrag im Startmenü an. Eine Desktop-Verknüpfung ist optional.
- Der mitgelieferte Deinstaller entfernt die installierten Programmdateien und Verknüpfungen.
- Die bestehende portable ZIP-Version bleibt weiterhin verfügbar.

Nicht Bestandteil der ersten Version sind automatische Updates, Code-Signing und eine
Installation pro Computer für alle Benutzer.

## Bestand und relevante Dateien

- [`Dienstplan.App/Dienstplan.App.csproj`](./Dienstplan.App/Dienstplan.App.csproj):
  WPF-App für `net9.0-windows`, Runtime `win-x64`; das App-Icon ist eingebunden.
- [`scripts/Publish-Portable.ps1`](./scripts/Publish-Portable.ps1):
  erzeugt den self-contained Publish-Ordner `artifacts/publish-win-x64`.
- [`README.md`](./README.md):
  dokumentiert Zielplattform, portable Nutzung und Datenpfad.
- Der Publish-Ordner enthält neben `Dienstplan.App.exe` weitere Laufzeitdateien und
  `Dienstplan_Template_Makros_Repariert.xlsm`. Der Installer muss den gesamten
  Publish-Ordner übernehmen, nicht nur die EXE.

## Installer-Technik

Empfehlung: **Inno Setup 6** als separates Packaging-Werkzeug. Es erstellt aus dem
vorhandenen Publish-Ordner eine Setup-EXE und benötigt keine Änderung an der
WPF-Anwendungsarchitektur.

Vorgeschlagene neue Dateien:

- `installer/Dienstplan.iss` – Inno Setup Definition
- `scripts/Build-Installer.ps1` – Publish und Installer-Build in einem reproduzierbaren
  Befehl
- `artifacts/Dienstplan-Setup-x64.exe` – generiertes Ergebnis, nicht versionieren

## Installations- und Datenregeln

- **Installationsmodus:** pro Benutzer, ohne Elevation, z. B. unter
  `%LOCALAPPDATA%\Programs\Dienstplan`.
- **Startmenü:** Verknüpfung auf `Dienstplan.App.exe`; optional zusätzlich Desktop-Shortcut.
- **Icon:** das bereits eingebundene App-Icon der EXE verwenden.
- **Office:** Excel und klassisches Outlook werden nicht mitinstalliert. Funktionen, die
  diese Programme verwenden, behalten ihre bisherigen Voraussetzungen.
- **Nutzerdaten:** nicht im Installationsordner speichern oder mit dem Installer löschen.
  Die SQLite-Datenbank liegt standardmäßig unter
  `%LOCALAPPDATA%\Dienstplan\dienstplan.sqlite`; WAL-/SHM-Dateien gehören ebenfalls
  zu den Laufzeitdaten. Der Pfad kann über `DIENSTPLAN_DATA_DIR` geändert werden.
- **Deinstallation:** ausschließlich Programmdateien und vom Installer angelegte
  Verknüpfungen entfernen. Datenbank und Nutzerdaten standardmäßig erhalten lassen.
- **Upgrade:** Vor einem Datei-Upgrade muss die App geschlossen sein. Bestehende
  Nutzerdaten dürfen weder überschrieben noch verschoben werden.
- **Netzlaufwerke:** nicht als Installations- oder Datenziel voraussetzen. SQLite-WAL
  erfordert für die Datenbank ein lokales Dateisystem.

## Umsetzungsschritte

1. **Version festlegen**
   - Eine einzige Produktversion als Quelle der Wahrheit einführen, z. B. in den
     MSBuild-Projektmetadaten.
   - Diese Version im Installer für `AppVersion`, Setup-Dateiname und Upgrade-Erkennung
     verwenden.
   - Upgrade-Code/App-ID dauerhaft stabil halten, damit eine neue Version die vorhandene
     Installation aktualisiert statt eine zweite Installation anzulegen.

2. **Installer-Definition erstellen**
   - `installer/Dienstplan.iss` mit Produktname, Publisher, Version, x64-Architektur,
     App-ID und Installationsverzeichnis anlegen.
   - Als Eingabe alle Dateien unter `artifacts/publish-win-x64` rekursiv übernehmen.
   - `Dienstplan.App/Assets/Dienstplan.ico` als Installer- und Shortcut-Icon setzen.
   - Startmenü-Verknüpfung definieren; Desktop-Verknüpfung als auswählbare Option anbieten.
   - Den Standard-Deinstaller verwenden und keine Datenverzeichnisse in seine Löschregeln
     aufnehmen.
   - Für den ersten Release keine unnötigen Adminrechte oder Registry-Konfiguration
     voraussetzen.

3. **Build-Ablauf automatisieren**
   - `scripts/Build-Installer.ps1` aus dem Repository-Root ausführbar machen.
   - Zuerst `scripts/Publish-Portable.ps1 -NoZip` aufrufen und dessen Exit-Code prüfen.
   - Danach prüfen, dass mindestens EXE, Excel-Vorlage und Publish-Ausgabe vorhanden sind.
   - Inno Setup Compiler (`ISCC.exe`) aufrufen; bei fehlender Installation oder Fehler
     mit einer klaren Meldung abbrechen.
   - Setup nach `artifacts` schreiben. Den bestehenden Portable-Publish-Befehl und
     ZIP-Workflow unverändert nutzbar lassen.

4. **Dokumentation ergänzen**
   - README um Installation, Deinstallation, Upgrade und Download des Installers ergänzen.
   - Voraussetzungen und Verhalten bei nicht signiertem Installer (Windows SmartScreen)
     offen und verständlich nennen.

## Abnahmetests

- [ ] Installer lässt sich auf einem sauberen Windows-10/11-x64-Benutzerkonto ohne
  Administratorrechte ausführen.
- [ ] App startet auf einem System ohne separat installierte .NET-Runtime.
- [ ] Startmenü-Verknüpfung funktioniert; optionaler Desktop-Shortcut wird nur bei Auswahl
  angelegt.
- [ ] App-Icon ist in EXE, Installer und Verknüpfungen sichtbar.
- [ ] Excel-Vorlage ist nach der Installation vorhanden und Excel-Export funktioniert.
- [ ] Datenbank wird unter `%LOCALAPPDATA%\Dienstplan` angelegt und über einen App-Neustart
  hinweg beibehalten.
- [ ] Installation einer neueren Version ersetzt die Programmdateien, erhält aber
  Datenbank und Einstellungen.
- [ ] Deinstallation entfernt Programmdateien und Verknüpfungen, aber nicht die Datenbank
  oder einen benutzerdefinierten `DIENSTPLAN_DATA_DIR`.
- [ ] Portable ZIP-Erstellung funktioniert weiterhin.
- [ ] Build-Abbruch und aussagekräftige Fehlermeldung bei fehlendem Publish-Output oder
  nicht verfügbarem `ISCC.exe`.

## Release-Hinweise

Ein nicht signierter Installer kann SmartScreen-Warnungen auslösen. Für private Nutzung
kann der erste Installer unsigniert verteilt werden; vor breiter externer Verteilung sollte
Code-Signing separat bewertet werden. Signing-Zertifikate oder Passwörter dürfen nicht in
das Repository oder Build-Logs gelangen.

Die Installer-Pipeline sollte zunächst manuell lokal getestet werden. CI-Verteilung,
automatische Updates und Signierung sind separate Folgeentscheidungen und keine
Voraussetzung für einen funktionierenden Erst-Installer.
