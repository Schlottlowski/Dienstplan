Attribute VB_Name = "Modul4"
Option Explicit

Private Const IDZEILE As Long = 35
Private Const ERSTE_NEUE_SPALTE As Long = 20

Private Function MitarbeiterTabelle() As ListObject
    Set MitarbeiterTabelle = _
        ThisWorkbook.Worksheets("Einstellungen").ListObjects("tblMitarbeiter")
End Function

Private Function Spaltenbuchstabe(ByVal ws As Worksheet, _
                                  ByVal Spalte As Long) As String
    Spaltenbuchstabe = Split(ws.Cells(1, Spalte).Address, "$")(1)
End Function

Private Function MitarbeiterSpalten(ByVal ws As Worksheet) As Collection
    Dim Ergebnis As New Collection
    Dim c As Long, Letzte As Long

    Letzte = ws.Cells(IDZEILE, ws.Columns.Count).End(xlToLeft).Column

    For c = 2 To Letzte
        If Left$(CStr(ws.Cells(IDZEILE, c).Value2), 3) = "MA|" Then
            Ergebnis.Add c
        End If
    Next c

    Set MitarbeiterSpalten = Ergebnis
End Function

Private Function FindeMitarbeiter(ByVal ws As Worksheet, _
                                 ByVal ID As String) As Long
    Dim c As Variant

    For Each c In MitarbeiterSpalten(ws)
        If StrComp(Trim$(CStr(ws.Cells(IDZEILE, CLng(c)).Value2)), _
                   "MA|" & Trim$(ID), vbTextCompare) = 0 Then
            FindeMitarbeiter = CLng(c)
            Exit Function
        End If
    Next c
End Function

Private Function FesterMitarbeiterSlot(ByVal ID As String) As Long
    Select Case UCase$(Trim$(ID))
        Case "MA001": FesterMitarbeiterSlot = 2
        Case "MA002": FesterMitarbeiterSlot = 5
        Case "MA003": FesterMitarbeiterSlot = 8
        Case "MA004": FesterMitarbeiterSlot = 11
        Case "MA005": FesterMitarbeiterSlot = 14
        Case "MA006": FesterMitarbeiterSlot = 17
        Case "MA007": FesterMitarbeiterSlot = 20
        Case "MA008": FesterMitarbeiterSlot = 23
        Case "MA009": FesterMitarbeiterSlot = 26
        Case "MA010": FesterMitarbeiterSlot = 29
        Case "MA011": FesterMitarbeiterSlot = 32
        Case "MA012": FesterMitarbeiterSlot = 35
        Case "MA013": FesterMitarbeiterSlot = 38
    End Select
End Function

Private Sub PruefeMitarbeiterliste()
    Dim t As ListObject, Zeile As ListRow
    Dim IDs As Object
    Dim ID As String, Name As String, Aktiv As String
    Dim Zeichen As Long, Buchstabe As String

    Set t = MitarbeiterTabelle()
    Set IDs = CreateObject("Scripting.Dictionary")
    IDs.CompareMode = vbTextCompare

    If t.DataBodyRange Is Nothing Then
        Err.Raise vbObjectError + 300, , "Die Mitarbeiterliste ist leer."
    End If

    For Each Zeile In t.ListRows
        ID = Trim$(CStr(Zeile.Range.Cells(1, 1).Value2))
        Name = Trim$(CStr(Zeile.Range.Cells(1, 2).Value2))
        Aktiv = Trim$(CStr(Zeile.Range.Cells(1, 3).Value2))

        If Len(ID) = 0 Or Len(Name) = 0 Then
            Err.Raise vbObjectError + 301, , _
                "Jede Mitarbeiterzeile ben�tigt eine ID und einen Namen."
        End If

        For Zeichen = 1 To Len(ID)
            Buchstabe = Mid$(UCase$(ID), Zeichen, 1)
            If InStr(1, "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_", _
                     Buchstabe, vbBinaryCompare) = 0 Then
                Err.Raise vbObjectError + 302, , _
                    "IDs d�rfen nur Buchstaben, Zahlen und Unterstriche enthalten."
            End If
        Next Zeichen

        If IDs.Exists(ID) Then
            Err.Raise vbObjectError + 303, , _
                "Doppelte Mitarbeiter-ID: " & ID
        End If
        IDs.Add ID, True

        If StrComp(Aktiv, "Ja", vbTextCompare) <> 0 And _
           StrComp(Aktiv, "Nein", vbTextCompare) <> 0 Then
            Err.Raise vbObjectError + 304, , _
                "Aktiv muss f�r " & Name & " entweder Ja oder Nein sein."
        End If
    Next Zeile

    ' Die beiden festen Gegenschicht-Pl�tze bleiben vorhanden.
    If Not IDs.Exists("MA001") Or Not IDs.Exists("MA002") Then
        Err.Raise vbObjectError + 305, , _
            "MA001 und MA002 m�ssen in der Liste bleiben." & vbCrLf & _
            "Zum Ausblenden bitte Aktiv = Nein verwenden."
    End If
End Sub

Private Sub RegistriereBestand(ByVal ws As Worksheet)
    Dim i As Long, c As Long, ID As String
    Dim Vorhanden As String

    For i = 1 To 6
        c = 2 + (i - 1) * 3
        ID = "MA|" & "MA" & Format$(i, "000")
        Vorhanden = CStr(ws.Cells(IDZEILE, c).Value2)

        If Len(Vorhanden) = 0 Then
            ws.Cells(IDZEILE, c).Value2 = ID
        ElseIf Vorhanden <> ID Then
            Err.Raise vbObjectError + 306, , _
                "Die interne Zuordnung in " & ws.Name & _
                " ist nicht eindeutig. Einrichtung abgebrochen."
        End If
    Next i

    ws.Rows(IDZEILE).Hidden = True
End Sub

Private Sub BereinigeDoppelteMitarbeiter(ByVal ws As Worksheet)
    Dim IDs As Object
    Dim c As Variant, ID As String
    Dim Kopfzelle As Range

    Set IDs = CreateObject("Scripting.Dictionary")
    IDs.CompareMode = vbTextCompare

    For Each c In MitarbeiterSpalten(ws)
        ID = Trim$(CStr(ws.Cells(IDZEILE, CLng(c)).Value2))

        If IDs.Exists(ID) Then
            If HatMitarbeitereingaben(ws, CLng(c)) Then
                Err.Raise vbObjectError + 503, , _
                    "Die Mitarbeiter-ID " & Mid$(ID, 4) & _
                    " ist in " & ws.Name & " mehrfach zugeordnet und " & _
                    "der doppelte Block " & Spaltenbuchstabe(ws, CLng(c)) & _
                    " enth�lt Eingaben. Bitte diese Eingaben zuerst sichern."
            End If

            Set Kopfzelle = ws.Cells(2, CLng(c))
            If Kopfzelle.MergeCells Then
                Kopfzelle.MergeArea.ClearContents
            Else
                Kopfzelle.ClearContents
            End If
            ws.Cells(IDZEILE, CLng(c)).ClearContents
            ws.Range(ws.Columns(CLng(c)), _
                     ws.Columns(CLng(c) + 2)).Hidden = True
        Else
            IDs.Add ID, CLng(c)
        End If
    Next c
End Sub

Private Function HatMitarbeitereingaben(ByVal ws As Worksheet, _
                                        ByVal ErsteSpalte As Long) As Boolean
    Dim Zelle As Range, Wert As Variant
    Dim Eingaben As Range

    Set Eingaben = ws.Range(ws.Cells(3, ErsteSpalte), _
                            ws.Cells(33, ErsteSpalte + 1))

    For Each Zelle In Eingaben.Cells
        If Not Zelle.HasFormula Then
            Wert = Zelle.Value2
            If IsError(Wert) Then
                HatMitarbeitereingaben = True
                Exit Function
            ElseIf Len(Trim$(CStr(Wert))) > 0 Then
                HatMitarbeitereingaben = True
                Exit Function
            End If
        End If
    Next Zelle
End Function

Private Function NeuerMitarbeiter(ByVal ws As Worksheet, _
                                  ByVal ID As String) As Long
    Dim c As Long
    Dim Frei As Long
    Dim Bereich As Range

    ' Einmal vergebene IDs bleiben ihrem Block zugeordnet.
    For c = 20 To 38 Step 3
        If Len(CStr(ws.Cells(IDZEILE, c).Value2)) = 0 Then
            If Not HatMitarbeitereingaben(ws, c) Then
                Set Bereich = ws.Range(ws.Cells(2, c), _
                                       ws.Cells(IDZEILE, c + 2))
                Bereich.FormatConditions.Delete
                Frei = c
                Exit For
            End If
        End If
    Next c

    If Frei = 0 Then
        Err.Raise vbObjectError + 502, , _
            "Die sieben Reservebl�cke sind vergeben." & vbCrLf & _
            "Auch deaktivierte Mitarbeiter behalten ihren Block."
    End If

    c = Frei

    ws.Range("H2:J34").Copy Destination:=ws.Cells(2, c)
    Application.CutCopyMode = False

    ws.Range(ws.Cells(3, c), ws.Cells(33, c)).ClearContents
    ws.Cells(IDZEILE, c).Value2 = "MA|" & ID

    ws.Columns(c).ColumnWidth = ws.Columns("H").ColumnWidth
    ws.Columns(c + 1).ColumnWidth = ws.Columns("I").ColumnWidth
    ws.Columns(c + 2).ColumnWidth = ws.Columns("J").ColumnWidth

    Set Bereich = ws.Range(ws.Cells(2, c), ws.Cells(34, c + 2))
    Bereich.FormatConditions.Delete

    ws.Range(ws.Cells(3, c), ws.Cells(33, c + 1)).Locked = False
    ws.Range(ws.Cells(3, c + 2), ws.Cells(33, c + 2)).Locked = True

    NeuerMitarbeiter = c
End Function

Private Function SchichtendeAusdruck(ByVal Start As String, _
                                    ByVal Ende As String) As String
    SchichtendeAusdruck = _
        "IF(N(" & Ende & ")<=N(" & Start & ")," & _
        "N(" & Ende & ")+1,N(" & Ende & "))"
End Function

Private Function Ueberschneidungsregel(ByVal ws As Worksheet, _
                                      ByVal EigeneSpalte As Long) As String
    Dim c As Variant, Bedingungen As String
    Dim a As String, b As String, x As String, y As String

    a = "$" & Spaltenbuchstabe(ws, EigeneSpalte) & "3"
    b = "$" & Spaltenbuchstabe(ws, EigeneSpalte + 1) & "3"

    For Each c In MitarbeiterSpalten(ws)
        If CLng(c) <> EigeneSpalte Then
            x = "$" & Spaltenbuchstabe(ws, CLng(c)) & "3"
            y = "$" & Spaltenbuchstabe(ws, CLng(c) + 1) & "3"

            If Len(Bedingungen) > 0 Then Bedingungen = Bedingungen & ","

            Bedingungen = Bedingungen & _
                "AND(ISNUMBER(" & a & "),ISNUMBER(" & b & ")," & _
                "ISNUMBER(" & x & "),ISNUMBER(" & y & ")," & _
                "ROUND((MIN(" & SchichtendeAusdruck(a, b) & "," & _
                SchichtendeAusdruck(x, y) & ")-MAX(N(" & a & ")," & _
                "N(" & x & ")))*24,4)>Ueberschneidung_Std)"
        End If
    Next c

    If Len(Bedingungen) = 0 Then
        Ueberschneidungsregel = "=FALSE"
    Else
        Ueberschneidungsregel = _
            "=AND($A3<>"""",OR(" & Bedingungen & "))"
    End If

    ' Konservative Grenze f�r lange bedingte Formatierungsformeln.
    If Len(Ueberschneidungsregel) > 7500 Then
        Err.Raise vbObjectError + 307, , _
            "Zu viele Mitarbeiter f�r die aktuelle �berschneidungspr�fung."
    End If
End Function

Private Sub KopiereRegelformat(ByVal Quelle As FormatCondition, _
                               ByVal Ziel As FormatCondition)
    Ziel.StopIfTrue = Quelle.StopIfTrue
    Ziel.Interior.Pattern = Quelle.Interior.Pattern
    Ziel.Interior.Color = Quelle.Interior.Color
    Ziel.Font.Color = Quelle.Font.Color
End Sub

Private Sub ErsetzeRegelJeBereich(ByVal Regel As FormatCondition, _
                                  ByVal Formel As String)
    Dim Bereiche As New Collection, NeueRegeln As New Collection
    Dim Teil As Range, Neu As FormatCondition
    Dim i As Long, AltePrioritaet As Long
    Dim Fehlernummer As Long, Fehlerbeschreibung As String

    On Error GoTo Fehler
    AltePrioritaet = Regel.Priority

    For Each Teil In Regel.AppliesTo.Areas
        Bereiche.Add Teil
    Next Teil

    For Each Teil In Bereiche
        Set Neu = Teil.FormatConditions.Add( _
            Type:=xlExpression, Formula1:=Formel)
        NeueRegeln.Add Neu
        Neu.SetLastPriority
        KopiereRegelformat Regel, Neu
    Next Teil

    For i = 1 To NeueRegeln.Count
        Set Neu = NeueRegeln(i)
        Neu.Priority = AltePrioritaet + i - 1
    Next i

    Regel.Delete
    Exit Sub

Fehler:
    Fehlernummer = Err.Number
    Fehlerbeschreibung = Err.Description
    On Error Resume Next
    For Each Neu In NeueRegeln
        Neu.Delete
    Next Neu
    On Error GoTo 0
    Err.Raise Fehlernummer, "ErsetzeRegelJeBereich", Fehlerbeschreibung
End Sub

Private Sub AktualisiereSummenUndRegeln(ByVal ws As Worksheet, _
                                        ByRef Arbeitsschritt As String)
    Dim Spalten As Collection
    Dim Startregeln As New Collection, Mindestregeln As New Collection
    Dim c As Variant, Bereich As Range, Regel As FormatCondition
    Dim Tagessumme As Range, TagessummenBezug As String
    Dim Stunden As String, Starts As String, Abwesenheit As String
    Dim s As String, h As String, f As String
    Dim Neu As FormatCondition, Formel As String

    Arbeitsschritt = "Mitarbeiterspalten in " & ws.Name & " lesen"
    Set Spalten = MitarbeiterSpalten(ws)
    Arbeitsschritt = "Tagessummenbereich in " & ws.Name & " pruefen"
    Set Tagessumme = ws.Range("DP_Tagessumme")
    If Tagessumme.Rows.Count <> 32 Then
        Err.Raise vbObjectError + 309, , _
            "Der Bereich DP_Tagessumme muss 32 Zeilen umfassen."
    End If
    TagessummenBezug = "$" & _
        Spaltenbuchstabe(ws, Tagessumme.Column) & "3"

    For Each c In Spalten
        s = "$" & Spaltenbuchstabe(ws, CLng(c)) & "3"
        h = "$" & Spaltenbuchstabe(ws, CLng(c) + 2) & "3"

        If Len(Stunden) > 0 Then
            Stunden = Stunden & ","
            Starts = Starts & "&"
        End If

        Stunden = Stunden & h
        Starts = Starts & s
        Abwesenheit = Abwesenheit & _
            "-N(" & h & ")*OR(" & s & "=""U""," & s & "=""K"")"
    Next c

    Arbeitsschritt = "Tagessummenformeln in " & ws.Name & " schreiben"
    Tagessumme.Cells(1, 1).Formula = _
        "=IF($A3="""","""",SUM(" & Stunden & "))"
    Tagessumme.Cells(1, 1).Resize(31, 1).FillDown
    Tagessumme.Cells(32, 1).Formula = _
        "=SUM(" & Tagessumme.Cells(1, 1).Address(False, False) & ":" & _
        Tagessumme.Cells(31, 1).Address(False, False) & ")"

    ' Vorhandene Farben/Priorit�ten beibehalten; Bedingungen erweitern.
    Arbeitsschritt = "Tages-Formatierungsregeln in " & ws.Name & " pruefen"
    For Each Regel In ws.Range("A3:A033").FormatConditions
        If Regel.Type = xlExpression Then
            f = Regel.Formula1

            If InStr(1, f, "Mindest_Std", vbTextCompare) > 0 Then
                Mindestregeln.Add Regel

            ElseIf InStr(1, f, "$B3&$E3&", vbTextCompare) > 0 Then
                Startregeln.Add Regel
            End If
        End If
    Next Regel

    For Each Regel In Mindestregeln
        f = Regel.Formula1
        If InStr(1, f, "=7", vbTextCompare) > 0 Then
            s = "=7"
        ElseIf InStr(1, f, "=6", vbTextCompare) > 0 Then
            s = "=6"
        Else
            s = "<=5"
        End If

        Formel = "=AND($A3<>"""",WEEKDAY($A3,2)" & s & ",(N(" & _
                 TagessummenBezug & ")" & Abwesenheit & ")<Mindest_Std)"
        Arbeitsschritt = "Mindeststundenregel in " & ws.Name & _
                         " je Bereich neu erstellen"
        ErsetzeRegelJeBereich Regel, Formel
    Next Regel

    For Each Regel In Startregeln
        f = Regel.Formula1
        If InStr(1, f, "=7", vbTextCompare) > 0 Then
            Formel = "=AND($A3<>"""",WEEKDAY($A3,2)=7," & _
                     Starts & "="""")"
        ElseIf InStr(1, f, "=6", vbTextCompare) > 0 Then
            Formel = "=AND($A3<>"""",WEEKDAY($A3,2)=6," & _
                     Starts & "="""")"
        Else
            Formel = "=AND($A3<>""""," & Starts & "="""")"
        End If

        Arbeitsschritt = "Startzeitregel in " & ws.Name & _
                         " je Bereich neu erstellen"
        ErsetzeRegelJeBereich Regel, Formel
    Next Regel

    For Each c In Spalten
        Arbeitsschritt = "Formatierungsregeln in " & ws.Name & " fuer Spalte " & _
                         Spaltenbuchstabe(ws, CLng(c)) & " aktualisieren"
        Set Bereich = ws.Range(ws.Cells(3, CLng(c)), _
                               ws.Cells(33, CLng(c) + 2))

        ' Alte paarweise �berschneidungsregel gezielt entfernen.
        Dim i As Long
        Arbeitsschritt = "Vorhandene Ueberschneidungsregeln in " & _
                         ws.Name & " pruefen"
        For i = Bereich.FormatConditions.Count To 1 Step -1
            Set Regel = Bereich.FormatConditions(i)
            If Regel.Type = xlExpression Then
                If InStr(1, Regel.Formula1, _
                         "Ueberschneidung_Std", vbTextCompare) > 0 Then
                    Arbeitsschritt = "Alte Ueberschneidungsregel in " & _
                                     ws.Name & " loeschen"
                    Regel.Delete
                End If
            End If
        Next i

        Arbeitsschritt = "Ueberschneidungsregel in " & ws.Name & _
                         " fuer Spalte " & Spaltenbuchstabe(ws, CLng(c)) & _
                         " erstellen"
        Set Neu = Bereich.FormatConditions.Add( _
            Type:=xlExpression, _
            Formula1:=Ueberschneidungsregel(ws, CLng(c)))
        Neu.Interior.Color = RGB(255, 235, 156)
        Neu.Font.Color = RGB(70, 55, 0)
        Neu.Font.Italic = True
        Neu.StopIfTrue = False

        If CLng(c) >= ERSTE_NEUE_SPALTE Then
        Arbeitsschritt = "Mindeststundenregel fuer neue Mitarbeiter in " & _
                         ws.Name & " erstellen"
        s = "$" & Spaltenbuchstabe(ws, CLng(c)) & "3"

        Arbeitsschritt = "Leere-Startzeitregel fuer neue Mitarbeiter in " & _
                         ws.Name & " erstellen"
        Set Neu = Bereich.FormatConditions.Add( _
            Type:=xlExpression, _
            Formula1:="=AND($A3<>"""",(N(" & TagessummenBezug & ")" & _
                      Abwesenheit & ")<Mindest_Std)")
            Neu.Interior.Color = RGB(255, 199, 206)
            Neu.Font.Color = RGB(156, 0, 6)
            Neu.StopIfTrue = False

            Set Neu = Bereich.FormatConditions.Add( _
                Type:=xlExpression, _
                Formula1:="=AND($A3<>""""," & Starts & "="""")")
            Neu.Interior.Color = RGB(255, 224, 178)
            Neu.Font.Color = RGB(80, 45, 0)
            Neu.StopIfTrue = False
        End If
    Next c
End Sub

Public Sub MitarbeiterAnwenden()
    Dim ws As Worksheet, t As ListObject, Zeile As ListRow
    Dim c As Long, Slot As Variant
    Dim ID As String, Name As String, Aktiv As Boolean
    Dim AlteEvents As Boolean, AlteAnzeige As Boolean
    Dim Fehlertext As String, Arbeitsschritt As String
    Dim AktuellesBlatt As String, Fehlernummer As Long

    AlteEvents = Application.EnableEvents
    AlteAnzeige = Application.ScreenUpdating
    On Error GoTo Fehler

    Arbeitsschritt = "Mitarbeiterliste pruefen"
    PruefeMitarbeiterliste

    ' Schutz vor Beginn pr�fen, damit keine Teilumstellung n�tig ist.
    For Each ws In ThisWorkbook.Worksheets
        If IstDienstplanMonat(ws.Name) And ws.ProtectContents Then
            AktuellesBlatt = ws.Name
            Arbeitsschritt = "Blattschutz pruefen"
            Err.Raise vbObjectError + 308, , _
                "Bitte zuerst den Blattschutz in " & ws.Name & " aufheben."
        End If
    Next ws

    Application.EnableEvents = False
    Application.ScreenUpdating = False
    Set t = MitarbeiterTabelle()

    For Each ws In ThisWorkbook.Worksheets
        If IstDienstplanMonat(ws.Name) Then
            AktuellesBlatt = ws.Name
            Arbeitsschritt = "Mitarbeiter-Spalten initialisieren"
            RegistriereBestand ws
            Arbeitsschritt = "Doppelte Mitarbeiter-Zuordnungen bereinigen"
            BereinigeDoppelteMitarbeiter ws

            ' Aus der Liste entfernte IDs ebenfalls nur ausblenden.
            For Each Slot In MitarbeiterSpalten(ws)
                ws.Range(ws.Columns(CLng(Slot)), _
                         ws.Columns(CLng(Slot) + 2)).Hidden = True
            Next Slot

            For Each Zeile In t.ListRows
                ID = Trim$(CStr(Zeile.Range.Cells(1, 1).Value2))
                Arbeitsschritt = "Mitarbeiter " & ID & " zuordnen"
                Name = Trim$(CStr(Zeile.Range.Cells(1, 2).Value2))
                Aktiv = (StrComp(Trim$(CStr( _
                    Zeile.Range.Cells(1, 3).Value2)), _
                    "Ja", vbTextCompare) = 0)

                c = FesterMitarbeiterSlot(ID)
                If c > 0 Then
                    Arbeitsschritt = "Feste Mitarbeiterzuordnung " & ID & _
                                     " in " & ws.Name & " pruefen"
                    If StrComp(Trim$(CStr(ws.Cells(IDZEILE, c).Value2)), _
                               "MA|" & ID, vbTextCompare) <> 0 Then
                        Err.Raise vbObjectError + 504, , _
                            "Die feste Zuordnung fuer " & ID & _
                            " fehlt in " & ws.Name & "."
                    End If
                Else
                    c = FindeMitarbeiter(ws, ID)
                    If c = 0 Then c = NeuerMitarbeiter(ws, ID)
                End If

                ws.Cells(2, c).Value2 = Name
                ws.Range(ws.Columns(c), ws.Columns(c + 2)).Hidden = Not Aktiv
            Next Zeile

            Arbeitsschritt = "Tagessummen und Formatierungsregeln aktualisieren"
            AktualisiereSummenUndRegeln ws, Arbeitsschritt
            ws.Rows(IDZEILE).Hidden = True
            ws.Columns("AP:AT").Hidden = True
            ws.Columns("AV:AW").Hidden = True
            ws.Columns("AO").Hidden = False
            ws.Columns("AU").Hidden = False
            Arbeitsschritt = "Monatsblatt berechnen"
            ws.Calculate
        End If
    Next ws

Fertig:
    Application.EnableEvents = AlteEvents
    Application.ScreenUpdating = AlteAnzeige

    If Len(Fehlertext) > 0 Then
        MsgBox Fehlertext, vbExclamation, "Mitarbeiterverwaltung"
    Else
        MsgBox "Die Mitarbeiterliste wurde in allen Monatsbl�ttern angewendet.", _
               vbInformation, "Mitarbeiterverwaltung"
    End If
    Exit Sub

Fehler:
    Fehlernummer = Err.Number
    Fehlertext = "Die Mitarbeiterverwaltung wurde abgebrochen: " & _
                 Err.Description & " (Fehler " & CStr(Fehlernummer) & ")." & _
                 vbCrLf & "Arbeitsschritt: " & Arbeitsschritt
    If Len(AktuellesBlatt) > 0 Then
        Fehlertext = Fehlertext & vbCrLf & "Monatsblatt: " & AktuellesBlatt
    End If
    Fehlertext = Fehlertext & vbCrLf & _
                 "Bereits bearbeitete Monatsblaetter koennen geaendert sein."
    Resume Fertig
End Sub

Public Sub DienstplanLayoutUmstellen()
    Dim ws As Worksheet
    Dim Vorhanden As Name
    Dim AlteEvents As Boolean
    Dim AlteAnzeige As Boolean
    Dim Fehlertext As String
    Dim Blattbezug As String
    Dim Monatsblaetter As Long
    Dim EingerichteteMonate As Long

    AlteEvents = Application.EnableEvents
    AlteAnzeige = Application.ScreenUpdating
    On Error GoTo Fehler

    ' Schutz und Migrationsstatus vor �nderungen auf allen Bl�ttern pr�fen.
    For Each ws In ThisWorkbook.Worksheets
        If IstDienstplanMonat(ws.Name) Then
            Monatsblaetter = Monatsblaetter + 1
            If ws.ProtectContents Then
                Err.Raise vbObjectError + 500, , _
                    "Bitte den Blattschutz in " & ws.Name & " aufheben."
            End If

            Set Vorhanden = Nothing
            On Error Resume Next
            Set Vorhanden = ws.Names("DP_Eingaben")
            On Error GoTo Fehler
            If Not Vorhanden Is Nothing Then
                EingerichteteMonate = EingerichteteMonate + 1
            End If
        End If
    Next ws

    If EingerichteteMonate > 0 And _
       EingerichteteMonate <> Monatsblaetter Then
        Err.Raise vbObjectError + 509, , _
            "Die Layoutumstellung wurde nur auf einem Teil der Monatsbl�tter " & _
            "eingerichtet. Bitte nicht erneut automatisch verschieben."
    End If

    Application.EnableEvents = False
    Application.ScreenUpdating = False

    For Each ws In ThisWorkbook.Worksheets
        If IstDienstplanMonat(ws.Name) Then
            Set Vorhanden = Nothing

            On Error Resume Next
            Set Vorhanden = ws.Names("DP_Eingaben")
            On Error GoTo Fehler

            ' Der lokale Name verhindert eine doppelte Verschiebung.
            If Vorhanden Is Nothing Then
                ' Bekannte Beschriftungen in AO:AW geh�ren zur Vorlage.
                If Application.CountA(ws.Range("T2:AN35")) > 0 Or _
                   Application.CountA(ws.Range("AX2:XFD35")) > 0 Then
                    Err.Raise vbObjectError + 501, , _
                        "In " & ws.Name & _
                        " liegen bereits Daten im Reservebereich. " & _
                        "Diese m�ssen zuerst gesondert gepr�ft werden."
                End If

                ws.Columns("T:AN").Insert Shift:=xlToRight

                ' Die Eingaben und Notizen r�cken beim Einf�gen nach rechts.
                ws.Range("BL1:BO33").Copy Destination:=ws.Range("AQ1")
                ws.Range("BP1:BP33").Copy Destination:=ws.Range("AU1")
                ws.Range("BJ2").Copy Destination:=ws.Range("AO2")
                Application.CutCopyMode = False
                ws.Range("BL1:BO33").ClearContents
                ws.Range("BP1:BP33").ClearContents
                ws.Range("BJ2:BJ34").ClearContents

                Blattbezug = "'" & Replace(ws.Name, "'", "''") & "'!"

                ws.Names.Add Name:="DP_Eingaben", _
                    RefersTo:="=" & Blattbezug & "$AQ$3:$AT$33"

                ws.Names.Add Name:="DP_Tagessumme", _
                    RefersTo:="=" & Blattbezug & "$AO$3:$AO$34"

                ws.Names.Add Name:="DP_Notizen", _
                    RefersTo:="=" & Blattbezug & "$AU$3:$AU$33"
            End If

            ' Die noch unbelegten Reservebl�cke bleiben verborgen.
            ws.Columns("T:AN").Hidden = True
            ws.Columns("AP:AT").Hidden = True
            ws.Columns("AV:AW").Hidden = True
            ws.Columns("AO").Hidden = False
            ws.Columns("AU").Hidden = False
        End If
    Next ws

    MitarbeiterAnwenden
    DienstplanAlleAktualisieren

Fertig:
    Application.EnableEvents = AlteEvents
    Application.ScreenUpdating = AlteAnzeige

    If Len(Fehlertext) > 0 Then
        MsgBox Fehlertext, vbExclamation, "Layoutumstellung"
    Else
        MsgBox "Die Layoutumstellung wurde ausgef�hrt." & vbCrLf & _
               "Bitte die Monatsbl�tter und Testeingaben pr�fen.", _
               vbInformation, "Layoutumstellung"
    End If
    Exit Sub

Fehler:
    Fehlertext = "Die Umstellung wurde abgebrochen: " & _
                 Err.Description & vbCrLf & _
                 "Einzelne Monatsbl�tter k�nnen bereits verschoben sein." & _
                 vbCrLf & "Bitte nicht mit dem alten Code weiterarbeiten."
    Resume Fertig
End Sub
