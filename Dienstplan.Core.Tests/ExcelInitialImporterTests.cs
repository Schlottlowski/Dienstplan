using ClosedXML.Excel;

namespace Dienstplan.Core.Tests;

public class ExcelInitialImporterTests
{
    [Fact]
    public void ImportsEmployeesHolidaysCinemaAndSettingsOnlyOnce()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"dienstplan-import-{Guid.NewGuid():N}.sqlite");
        var workbookPath = Path.Combine(
            Path.GetTempPath(),
            $"dienstplan-import-{Guid.NewGuid():N}.xlsx");

        try
        {
            using (var workbook = new XLWorkbook())
            {
                var settings = workbook.Worksheets.Add("Einstellungen");
                settings.Cell("G4").Value = new TimeSpan(13, 0, 0);
                settings.Cell("G5").Value = new TimeSpan(18, 0, 0);

                settings.Cell("B34").Value = "ID";
                settings.Cell("C34").Value = "Name";
                settings.Cell("D34").Value = "Aktiv";
                settings.Cell("E34").Value = "Rolle";
                settings.Cell("B35").Value = "MA001";
                settings.Cell("C35").Value = "Nicolai";
                settings.Cell("D35").Value = "Ja";
                settings.Cell("E35").Value = "Gegenschicht A";
                settings.Range("B34:E35").CreateTable("tblMitarbeiter");

                settings.Cell("F11").Value = "Bezeichnung";
                settings.Cell("G11").Value = "Von";
                settings.Cell("H11").Value = "Bis";
                settings.Cell("F12").Value = "Sommerferien";
                settings.Cell("G12").Value = new DateTime(2027, 8, 2);
                settings.Cell("H12").Value = new DateTime(2027, 9, 13);
                settings.Range("F11:H12").CreateTable("tblFerien");

                settings.Cell("B11").Value = "Bezeichnung";
                settings.Cell("C11").Value = "Von";
                settings.Cell("D11").Value = "Bis";
                settings.Cell("B12").Value = "Schulkinowoche";
                settings.Cell("C12").Value = new DateTime(2027, 4, 12);
                settings.Cell("D12").Value = new DateTime(2027, 4, 16);
                settings.Range("B11:D12").CreateTable("tblKino");

                workbook.SaveAs(workbookPath);
            }

            using (var database = new AppDatabase(databasePath))
            {
                var importer = new ExcelInitialImporter(database);
                var result = importer.Import(workbookPath);

                Assert.Equal(1, result.EmployeeCount);
                Assert.Equal(1, result.HolidayCount);
                Assert.Equal(1, result.SchoolCinemaCount);
                Assert.True(importer.HasAlreadyImported());
                Assert.Equal("Nicolai", Assert.Single(database.LoadEmployees()).Name);
                Assert.Equal(new TimeSpan(13, 0, 0), database.LoadSettings().Shift1Start);
                Assert.Equal(new TimeSpan(18, 0, 0), database.LoadSettings().Shift2Start);
                Assert.Single(database.LoadHolidays());
                Assert.Single(database.LoadSchoolCinemaPeriods());
                Assert.Empty(database.LoadShifts());

                Assert.Throws<InvalidOperationException>(() => importer.Import(workbookPath));
            }
        }
        finally
        {
            foreach (var path in new[]
            {
                databasePath,
                databasePath + "-wal",
                databasePath + "-shm",
                workbookPath
            })
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }
    }
}
