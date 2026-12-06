using Microsoft.Data.Sqlite;

namespace Dienstplan.Core;

public sealed class AppDatabase : IDisposable
{
    private readonly SqliteConnection _connection;

    public AppDatabase(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        var fullPath = Path.GetFullPath(databasePath);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        _connection = new SqliteConnection(
            new SqliteConnectionStringBuilder
            {
                DataSource = fullPath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                ForeignKeys = true,
                Pooling = false
            }.ToString());
        _connection.Open();
        CreateSchema();
    }

    public void Dispose()
    {
        _connection.Dispose();
    }

    private void CreateSchema()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode=WAL;

            CREATE TABLE IF NOT EXISTS employees (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                active INTEGER NOT NULL DEFAULT 1,
                role TEXT NOT NULL DEFAULT '',
                sort_order INTEGER NOT NULL DEFAULT 0,
                email TEXT NOT NULL DEFAULT ''
            );

            CREATE TABLE IF NOT EXISTS settings (
                id INTEGER PRIMARY KEY CHECK (id = 1),
                shift1_start_ticks INTEGER NOT NULL,
                shift1_end_ticks INTEGER NOT NULL,
                shift2_start_ticks INTEGER NOT NULL,
                shift2_end_ticks INTEGER NOT NULL,
                friday_saturday_shift2_end_ticks INTEGER NOT NULL,
                school_cinema_shift1_start_ticks INTEGER NOT NULL,
                vacation_hours TEXT NOT NULL,
                sick_hours TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS shifts (
                date TEXT NOT NULL,
                shift INTEGER NOT NULL,
                employee_id TEXT,
                kind INTEGER NOT NULL DEFAULT 0,
                manual_start_ticks INTEGER,
                manual_end_ticks INTEGER,
                start_is_manual INTEGER NOT NULL DEFAULT 0,
                end_is_manual INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (date, shift),
                FOREIGN KEY (employee_id) REFERENCES employees(id)
            );

            CREATE TABLE IF NOT EXISTS employee_day_assignments (
                date TEXT NOT NULL,
                employee_id TEXT NOT NULL,
                shift INTEGER,
                kind INTEGER NOT NULL,
                PRIMARY KEY (date, employee_id),
                FOREIGN KEY (employee_id) REFERENCES employees(id)
            );

            CREATE TABLE IF NOT EXISTS holidays (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL,
                date_from TEXT NOT NULL,
                date_to TEXT NOT NULL,
                manual INTEGER NOT NULL DEFAULT 1
            );

            CREATE TABLE IF NOT EXISTS school_cinema_periods (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL,
                date_from TEXT NOT NULL,
                date_to TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS app_metadata (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS special_events (
                source_key TEXT NOT NULL,
                presentation_index INTEGER NOT NULL,
                source_row INTEGER NOT NULL,
                event_date TEXT NOT NULL,
                start_time_ticks INTEGER,
                imported_start_time_ticks INTEGER,
                start_time_is_manual INTEGER NOT NULL DEFAULT 0,
                kind TEXT NOT NULL DEFAULT '',
                cinema TEXT NOT NULL DEFAULT '',
                film35 TEXT NOT NULL DEFAULT '',
                price TEXT NOT NULL DEFAULT '',
                visitors TEXT NOT NULL DEFAULT '',
                contact TEXT NOT NULL DEFAULT '',
                remarks TEXT NOT NULL DEFAULT '',
                PRIMARY KEY (source_key, presentation_index)
            );
            """;
        command.ExecuteNonQuery();

        using var migration = _connection.CreateCommand();
        migration.CommandText = """
            INSERT OR IGNORE INTO employee_day_assignments (date, employee_id, shift, kind)
            SELECT date, employee_id, shift, kind
            FROM shifts
            WHERE employee_id IS NOT NULL
              AND NOT EXISTS (
                  SELECT 1 FROM app_metadata
                  WHERE key = 'employee_day_assignments_migrated'
              );

            INSERT INTO app_metadata (key, value)
            VALUES ('employee_day_assignments_migrated', 'true')
            ON CONFLICT(key) DO NOTHING;
            """;
        migration.ExecuteNonQuery();
    }

    public bool HasInitialExcelImport()
    {
        using var command = _connection.CreateCommand();
        command.CommandText =
            "SELECT COUNT(*) FROM app_metadata WHERE key = 'initial_excel_import' AND value = 'completed';";
        return Convert.ToInt64(command.ExecuteScalar()) != 0;
    }

    public void MarkInitialExcelImportCompleted(string sourcePath)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            INSERT INTO app_metadata (key, value)
            VALUES ('initial_excel_import', 'completed')
            ON CONFLICT(key) DO UPDATE SET value = excluded.value;

            INSERT INTO app_metadata (key, value)
            VALUES ('initial_excel_import_source', $source)
            ON CONFLICT(key) DO UPDATE SET value = excluded.value;
            """;
        command.Parameters.AddWithValue("$source", sourcePath);
        command.ExecuteNonQuery();
    }

    public void SaveEmployee(Employee employee)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            INSERT INTO employees (id, name, active, role, sort_order, email)
            VALUES ($id, $name, $active, $role, $sortOrder, $email)
            ON CONFLICT(id) DO UPDATE SET
                name = excluded.name,
                active = excluded.active,
                role = excluded.role,
                sort_order = excluded.sort_order,
                email = excluded.email;
            """;
        command.Parameters.AddWithValue("$id", employee.Id);
        command.Parameters.AddWithValue("$name", employee.Name);
        command.Parameters.AddWithValue("$active", employee.Active ? 1 : 0);
        command.Parameters.AddWithValue("$role", employee.Role);
        command.Parameters.AddWithValue("$sortOrder", employee.Order);
        command.Parameters.AddWithValue("$email", employee.Email);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<Employee> LoadEmployees()
    {
        var employees = new List<Employee>();
        using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT id, name, active, role, sort_order, email
            FROM employees
            ORDER BY sort_order, name;
            """;
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            employees.Add(new Employee(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetInt32(2) != 0,
                reader.GetString(3),
                reader.GetInt32(4),
                reader.GetString(5)));
        }
        return employees;
    }

    public void SaveSettings(DienstplanSettings settings)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            INSERT INTO settings (
                id,
                shift1_start_ticks,
                shift1_end_ticks,
                shift2_start_ticks,
                shift2_end_ticks,
                friday_saturday_shift2_end_ticks,
                school_cinema_shift1_start_ticks,
                vacation_hours,
                sick_hours
            ) VALUES (
                1, $shift1Start, $shift1End, $shift2Start, $shift2End,
                $fridayEnd, $schoolStart, $vacationHours, $sickHours
            )
            ON CONFLICT(id) DO UPDATE SET
                shift1_start_ticks = excluded.shift1_start_ticks,
                shift1_end_ticks = excluded.shift1_end_ticks,
                shift2_start_ticks = excluded.shift2_start_ticks,
                shift2_end_ticks = excluded.shift2_end_ticks,
                friday_saturday_shift2_end_ticks = excluded.friday_saturday_shift2_end_ticks,
                school_cinema_shift1_start_ticks = excluded.school_cinema_shift1_start_ticks,
                vacation_hours = excluded.vacation_hours,
                sick_hours = excluded.sick_hours;
            """;
        command.Parameters.AddWithValue("$shift1Start", settings.Shift1Start.Ticks);
        command.Parameters.AddWithValue("$shift1End", settings.Shift1End.Ticks);
        command.Parameters.AddWithValue("$shift2Start", settings.Shift2Start.Ticks);
        command.Parameters.AddWithValue("$shift2End", settings.Shift2End.Ticks);
        command.Parameters.AddWithValue("$fridayEnd", settings.FridaySaturdayShift2End.Ticks);
        command.Parameters.AddWithValue("$schoolStart", settings.SchoolCinemaShift1Start.Ticks);
        command.Parameters.AddWithValue("$vacationHours", settings.VacationHours.ToString(System.Globalization.CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$sickHours", settings.SickHours.ToString(System.Globalization.CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    public DienstplanSettings LoadSettings()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT
                shift1_start_ticks, shift1_end_ticks, shift2_start_ticks,
                shift2_end_ticks, friday_saturday_shift2_end_ticks,
                school_cinema_shift1_start_ticks, vacation_hours, sick_hours
            FROM settings
            WHERE id = 1;
            """;
        using var reader = command.ExecuteReader();
        if (!reader.Read())
            return new DienstplanSettings();

        return new DienstplanSettings
        {
            Shift1Start = TimeSpan.FromTicks(reader.GetInt64(0)),
            Shift1End = TimeSpan.FromTicks(reader.GetInt64(1)),
            Shift2Start = TimeSpan.FromTicks(reader.GetInt64(2)),
            Shift2End = TimeSpan.FromTicks(reader.GetInt64(3)),
            FridaySaturdayShift2End = TimeSpan.FromTicks(reader.GetInt64(4)),
            SchoolCinemaShift1Start = TimeSpan.FromTicks(reader.GetInt64(5)),
            VacationHours = decimal.Parse(reader.GetString(6), System.Globalization.CultureInfo.InvariantCulture),
            SickHours = decimal.Parse(reader.GetString(7), System.Globalization.CultureInfo.InvariantCulture)
        };
    }

    public void SaveShift(ShiftAssignment shift)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            INSERT INTO shifts (
                date, shift, employee_id, kind, manual_start_ticks,
                manual_end_ticks, start_is_manual, end_is_manual
            ) VALUES (
                $date, $shift, $employeeId, $kind, $manualStart,
                $manualEnd, $startManual, $endManual
            )
            ON CONFLICT(date, shift) DO UPDATE SET
                employee_id = excluded.employee_id,
                kind = excluded.kind,
                manual_start_ticks = excluded.manual_start_ticks,
                manual_end_ticks = excluded.manual_end_ticks,
                start_is_manual = excluded.start_is_manual,
                end_is_manual = excluded.end_is_manual;
            """;
        command.Parameters.AddWithValue("$date", shift.Date.ToString("yyyy-MM-dd"));
        command.Parameters.AddWithValue("$shift", (int)shift.Shift);
        command.Parameters.AddWithValue("$employeeId", (object?)shift.EmployeeId ?? DBNull.Value);
        command.Parameters.AddWithValue("$kind", (int)shift.Kind);
        command.Parameters.AddWithValue("$manualStart", shift.ManualStart.HasValue ? shift.ManualStart.Value.Ticks : DBNull.Value);
        command.Parameters.AddWithValue("$manualEnd", shift.ManualEnd.HasValue ? shift.ManualEnd.Value.Ticks : DBNull.Value);
        command.Parameters.AddWithValue("$startManual", shift.StartIsManual ? 1 : 0);
        command.Parameters.AddWithValue("$endManual", shift.EndIsManual ? 1 : 0);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<ShiftAssignment> LoadShifts(DateOnly? from = null, DateOnly? to = null)
    {
        var shifts = new List<ShiftAssignment>();
        using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT date, shift, employee_id, kind, manual_start_ticks,
                   manual_end_ticks, start_is_manual, end_is_manual
            FROM shifts
            WHERE ($from IS NULL OR date >= $from)
              AND ($to IS NULL OR date <= $to)
            ORDER BY date, shift;
            """;
        command.Parameters.AddWithValue("$from", from.HasValue ? from.Value.ToString("yyyy-MM-dd") : DBNull.Value);
        command.Parameters.AddWithValue("$to", to.HasValue ? to.Value.ToString("yyyy-MM-dd") : DBNull.Value);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            shifts.Add(new ShiftAssignment
            {
                Date = DateOnly.ParseExact(reader.GetString(0), "yyyy-MM-dd"),
                Shift = (ShiftType)reader.GetInt32(1),
                EmployeeId = reader.IsDBNull(2) ? null : reader.GetString(2),
                Kind = (AssignmentKind)reader.GetInt32(3),
                ManualStart = reader.IsDBNull(4) ? null : TimeSpan.FromTicks(reader.GetInt64(4)),
                ManualEnd = reader.IsDBNull(5) ? null : TimeSpan.FromTicks(reader.GetInt64(5)),
                StartIsManual = reader.GetInt32(6) != 0,
                EndIsManual = reader.GetInt32(7) != 0
            });
        }
        return shifts;
    }

    public IReadOnlyList<EmployeeDayAssignment> LoadEmployeeDayAssignments(
        DateOnly? from = null,
        DateOnly? to = null)
    {
        var assignments = new List<EmployeeDayAssignment>();
        using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT date, employee_id, shift, kind
            FROM employee_day_assignments
            WHERE ($from IS NULL OR date >= $from)
              AND ($to IS NULL OR date <= $to)
            ORDER BY date, employee_id;
            """;
        command.Parameters.AddWithValue("$from", from.HasValue ? from.Value.ToString("yyyy-MM-dd") : DBNull.Value);
        command.Parameters.AddWithValue("$to", to.HasValue ? to.Value.ToString("yyyy-MM-dd") : DBNull.Value);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            assignments.Add(new EmployeeDayAssignment(
                DateOnly.ParseExact(reader.GetString(0), "yyyy-MM-dd"),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : (ShiftType)reader.GetInt32(2),
                (AssignmentKind)reader.GetInt32(3)));
        }
        return assignments;
    }

    public void ReplaceEmployeeDayAssignments(
        DateOnly from,
        DateOnly to,
        IEnumerable<EmployeeDayAssignment> assignments)
    {
        var values = assignments
            .Where(assignment => assignment.Date >= from && assignment.Date <= to)
            .ToArray();
        using var transaction = _connection.BeginTransaction();

        using (var delete = _connection.CreateCommand())
        {
            delete.Transaction = transaction;
            delete.CommandText = """
                DELETE FROM employee_day_assignments
                WHERE date >= $from AND date <= $to;
                """;
            delete.Parameters.AddWithValue("$from", from.ToString("yyyy-MM-dd"));
            delete.Parameters.AddWithValue("$to", to.ToString("yyyy-MM-dd"));
            delete.ExecuteNonQuery();
        }

        using (var insert = _connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO employee_day_assignments (date, employee_id, shift, kind)
                VALUES ($date, $employeeId, $shift, $kind);
                """;
            var dateParameter = insert.Parameters.Add("$date", SqliteType.Text);
            var employeeParameter = insert.Parameters.Add("$employeeId", SqliteType.Text);
            var shiftParameter = insert.Parameters.Add("$shift", SqliteType.Integer);
            var kindParameter = insert.Parameters.Add("$kind", SqliteType.Integer);

            foreach (var assignment in values)
            {
                dateParameter.Value = assignment.Date.ToString("yyyy-MM-dd");
                employeeParameter.Value = assignment.EmployeeId;
                shiftParameter.Value = assignment.Shift.HasValue
                    ? (int)assignment.Shift.Value
                    : DBNull.Value;
                kindParameter.Value = (int)assignment.Kind;
                insert.ExecuteNonQuery();
            }
        }

        transaction.Commit();
    }

    public string? GetMetadata(string key)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT value FROM app_metadata WHERE key = $key;";
        command.Parameters.AddWithValue("$key", key);
        return command.ExecuteScalar() as string;
    }

    public void SetMetadata(string key, string value)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            INSERT INTO app_metadata (key, value)
            VALUES ($key, $value)
            ON CONFLICT(key) DO UPDATE SET value = excluded.value;
            """;
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$value", value);
        command.ExecuteNonQuery();
    }

    public void SaveSpecialEvent(SpecialEvent specialEvent)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            INSERT INTO special_events (
                source_key, presentation_index, source_row, event_date,
                start_time_ticks, imported_start_time_ticks, start_time_is_manual,
                kind, cinema, film35, price, visitors, contact, remarks
            ) VALUES (
                $sourceKey, $presentationIndex, $sourceRow, $date,
                $startTime, $importedStartTime, $startManual,
                $kind, $cinema, $film35, $price, $visitors, $contact, $remarks
            )
            ON CONFLICT(source_key, presentation_index) DO UPDATE SET
                source_row = excluded.source_row,
                event_date = excluded.event_date,
                start_time_ticks = excluded.start_time_ticks,
                imported_start_time_ticks = excluded.imported_start_time_ticks,
                start_time_is_manual = excluded.start_time_is_manual,
                kind = excluded.kind,
                cinema = excluded.cinema,
                film35 = excluded.film35,
                price = excluded.price,
                visitors = excluded.visitors,
                contact = excluded.contact,
                remarks = excluded.remarks;
            """;
        command.Parameters.AddWithValue("$sourceKey", specialEvent.SourceKey);
        command.Parameters.AddWithValue("$presentationIndex", specialEvent.PresentationIndex);
        command.Parameters.AddWithValue("$sourceRow", specialEvent.SourceRow);
        command.Parameters.AddWithValue("$date", specialEvent.Date.ToString("yyyy-MM-dd"));
        command.Parameters.AddWithValue("$startTime", specialEvent.StartTime.HasValue ? specialEvent.StartTime.Value.Ticks : DBNull.Value);
        command.Parameters.AddWithValue("$importedStartTime", specialEvent.ImportedStartTime.HasValue ? specialEvent.ImportedStartTime.Value.Ticks : DBNull.Value);
        command.Parameters.AddWithValue("$startManual", specialEvent.StartTimeIsManual ? 1 : 0);
        command.Parameters.AddWithValue("$kind", specialEvent.Kind);
        command.Parameters.AddWithValue("$cinema", specialEvent.Cinema);
        command.Parameters.AddWithValue("$film35", specialEvent.Film35);
        command.Parameters.AddWithValue("$price", specialEvent.Price);
        command.Parameters.AddWithValue("$visitors", specialEvent.Visitors);
        command.Parameters.AddWithValue("$contact", specialEvent.Contact);
        command.Parameters.AddWithValue("$remarks", specialEvent.Remarks);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<SpecialEvent> LoadSpecialEvents(DateOnly? from = null, DateOnly? to = null)
    {
        var events = new List<SpecialEvent>();
        using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT source_key, presentation_index, source_row, event_date,
                   start_time_ticks, imported_start_time_ticks, start_time_is_manual,
                   kind, cinema, film35, price, visitors, contact, remarks
            FROM special_events
            WHERE ($from IS NULL OR event_date >= $from)
              AND ($to IS NULL OR event_date <= $to)
            ORDER BY event_date, start_time_ticks;
            """;
        command.Parameters.AddWithValue("$from", from.HasValue ? from.Value.ToString("yyyy-MM-dd") : DBNull.Value);
        command.Parameters.AddWithValue("$to", to.HasValue ? to.Value.ToString("yyyy-MM-dd") : DBNull.Value);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            events.Add(new SpecialEvent
            {
                SourceKey = reader.GetString(0),
                PresentationIndex = reader.GetInt32(1),
                SourceRow = reader.GetInt32(2),
                Date = DateOnly.ParseExact(reader.GetString(3), "yyyy-MM-dd"),
                StartTime = reader.IsDBNull(4) ? null : TimeSpan.FromTicks(reader.GetInt64(4)),
                ImportedStartTime = reader.IsDBNull(5) ? null : TimeSpan.FromTicks(reader.GetInt64(5)),
                StartTimeIsManual = reader.GetInt32(6) != 0,
                Kind = reader.GetString(7),
                Cinema = reader.GetString(8),
                Film35 = reader.GetString(9),
                Price = reader.GetString(10),
                Visitors = reader.GetString(11),
                Contact = reader.GetString(12),
                Remarks = reader.GetString(13)
            });
        }
        return events;
    }

    public void DeleteSpecialEvent(string sourceKey, int presentationIndex)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            DELETE FROM special_events
            WHERE source_key = $sourceKey
              AND presentation_index = $presentationIndex;
            """;
        command.Parameters.AddWithValue("$sourceKey", sourceKey);
        command.Parameters.AddWithValue("$presentationIndex", presentationIndex);
        command.ExecuteNonQuery();
    }

    public void AddHoliday(string name, DateOnly from, DateOnly to, bool manual)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            INSERT INTO holidays (name, date_from, date_to, manual)
            VALUES ($name, $from, $to, $manual);
            """;
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$from", from.ToString("yyyy-MM-dd"));
        command.Parameters.AddWithValue("$to", to.ToString("yyyy-MM-dd"));
        command.Parameters.AddWithValue("$manual", manual ? 1 : 0);
        command.ExecuteNonQuery();
    }

    public void AddSchoolCinemaPeriod(string name, DateOnly from, DateOnly to)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            INSERT INTO school_cinema_periods (name, date_from, date_to)
            VALUES ($name, $from, $to);
            """;
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$from", from.ToString("yyyy-MM-dd"));
        command.Parameters.AddWithValue("$to", to.ToString("yyyy-MM-dd"));
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<Holiday> LoadHolidays(DateOnly? from = null, DateOnly? to = null)
    {
        var holidays = new List<Holiday>();
        using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT name, date_from, date_to, manual
            FROM holidays
            WHERE ($from IS NULL OR date_to >= $from)
              AND ($to IS NULL OR date_from <= $to)
            ORDER BY date_from, name;
            """;
        command.Parameters.AddWithValue("$from", from.HasValue ? from.Value.ToString("yyyy-MM-dd") : DBNull.Value);
        command.Parameters.AddWithValue("$to", to.HasValue ? to.Value.ToString("yyyy-MM-dd") : DBNull.Value);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            holidays.Add(new Holiday(
                reader.GetString(0),
                DateOnly.ParseExact(reader.GetString(1), "yyyy-MM-dd"),
                DateOnly.ParseExact(reader.GetString(2), "yyyy-MM-dd"),
                reader.GetInt32(3) != 0));
        }
        return holidays;
    }

    public IReadOnlyList<SchoolCinemaPeriod> LoadSchoolCinemaPeriods(
        DateOnly? from = null,
        DateOnly? to = null)
    {
        var periods = new List<SchoolCinemaPeriod>();
        using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT date_from, date_to
            FROM school_cinema_periods
            WHERE ($from IS NULL OR date_to >= $from)
              AND ($to IS NULL OR date_from <= $to)
            ORDER BY date_from;
            """;
        command.Parameters.AddWithValue("$from", from.HasValue ? from.Value.ToString("yyyy-MM-dd") : DBNull.Value);
        command.Parameters.AddWithValue("$to", to.HasValue ? to.Value.ToString("yyyy-MM-dd") : DBNull.Value);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            periods.Add(new SchoolCinemaPeriod(
                DateOnly.ParseExact(reader.GetString(0), "yyyy-MM-dd"),
                DateOnly.ParseExact(reader.GetString(1), "yyyy-MM-dd")));
        }
        return periods;
    }
}
