# Dialoge und Meldungen

Alle Dialoge der App verwenden das gemeinsame Design (`DialogStyle`, `DialogParts` in `ManagementWindows.xaml.cs` bzw. `FachDialogs.cs`). Standard-Windows-`MessageBox`-Fenster werden nicht verwendet.

## Meldungsdialog (`MessageDialog`)

Datei: `MessageDialog.cs`

- Ersatz für `MessageBox.Show` mit gleicher Signatur und gleichen Rückgabewerten (`MessageBoxResult`).
- `MessageBoxButton`, `MessageBoxImage` und `MessageBoxResult` bleiben die Parameter-/Rückgabetypen.
- Per `global using MessageBox = Dienstplan.App.MessageDialog;` lösen bestehende Aufrufe `MessageBox.Show(...)` auf `MessageDialog.Show(...)` auf. Neue Aufrufe können direkt `MessageDialog.Show(...)` verwenden.

Verhalten:

- Buttons sind deutsch beschriftet (Ja, Nein, Abbrechen, OK); der Standard-Button ist hervorgehoben und fokussiert.
- Esc und Schließen des Fensters liefern „Abbrechen“; ohne diesen Button „Nein“, bei reinem OK „OK“.
- Ohne Owner wird das sichtbare Hauptfenster verwendet, sonst erscheint der Dialog mittig auf dem Bildschirm.
- Lange Texte werden umgebrochen und ab 640 px Höhe gescrollt.
- Die Kopfzeile zeigt je nach `MessageBoxImage` „Fehler“, „Warnung“, „Rückfrage“ oder „Hinweis“.

## Speichern-Abfrage (`SaveChangesWindow`)

Datei: `FachDialogs.cs`

- Erscheint beim Wechsel der Ansicht (Schicht-/Matrixansicht) bei ungespeicherten Änderungen.
- Buttons: „Speichern“ (Standard), „Verwerfen“, „Abbrechen“. Das Ergebnis steht in `Result` (`Yes` = speichern, `No` = verwerfen, `Cancel` = Ansicht beibehalten).
- Schließen des Fensters entspricht „Abbrechen“.

## Neuen Dialog anlegen

1. Von `Window` ableiten, `DialogStyle.Apply(this)` aufrufen.
2. Layout über `DialogParts.Layout(DialogStyle.Header(...), inhalt, DialogParts.ButtonRow(...))` aufbauen.
3. Primäre Aktion mit `DialogParts.Accent(...)` darstellen; Abbrechen-Button mit `IsCancel = true`.
