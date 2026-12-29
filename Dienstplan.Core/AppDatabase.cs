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
                employee_id TEXT,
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

            CREATE TABLE IF NOT EXISTS public_holidays (
                date TEXT PRIMARY KEY,
                name TEXT NOT NULL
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

            CREATE TABLE IF NOT EXISTS change_log (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                changed_at TEXT NOT NULL,
                target TEXT NOT NULL,
                previous_value TEXT NOT NULL,
                new_value TEXT NOT NULL,
                change_kind TEXT NOT NULL,
                source TEXT NOT NULL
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
        MigrateEmployeeDayAssignmentsNullableEmployeeId();
        EnsureSection8Schema();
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

    public string SaveEmployee(Employee employee)
    {
        var id = string.IsNullOrWhiteSpace(employee.Id)
            ? GenerateEmployeeId()
            : employee.Id;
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
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$name", employee.Name);
        command.Parameters.AddWithValue("$active", employee.Active ? 1 : 0);
        command.Parameters.AddWithValue("$role", employee.Role);
        command.Parameters.AddWithValue("$sortOrder", employee.Order);
        command.Parameters.AddWithValue("$email", employee.Email);
        command.ExecuteNonQuery();
        return id;
    }

    public void DeleteEmployee(string employeeId, DateOnly today)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(employeeId);

        using var transaction = _connection.BeginTransaction();
        using var command = _connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE shifts
            SET employee_id = NULL
            WHERE employee_id = $employeeId;

            UPDATE employee_day_assignments
            SET employee_id = NULL
            WHERE employee_id = $employeeId
              AND date < $today;

            DELETE FROM employee_day_assignments
            WHERE employee_id = $employeeId;

            DELETE FROM employees
            WHERE id = $employeeId;
            """;
        command.Parameters.AddWithValue("$employeeId", employeeId);
        command.Parameters.AddWithValue("$today", today.ToString("yyyy-MM-dd"));
        command.ExecuteNonQuery();
        transaction.Commit();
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

    private string GenerateEmployeeId()
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var command = _connection.CreateCommand())
        {
            command.CommandText = "SELECT id FROM employees;";
            using var reader = command.ExecuteReader();
            while (reader.Read())
                ids.Add(reader.GetString(0));
        }

        var nextNumber = ids
            .Where(id => id.StartsWith("MA", StringComparison.OrdinalIgnoreCase))
            .Select(id => int.TryParse(id.AsSpan(2), out var number) ? number : 0)
            .DefaultIfEmpty(0)
            .Max() + 1;

        string id;
        do
        {
            id = $"MA{nextNumber++:000}";
        } while (ids.Contains(id));

        return id;
    }

    private void MigrateEmployeeDayAssignmentsNullableEmployeeId()
    {
        var employeeIdIsRequired = false;
        using (var command = _connection.CreateCommand())
        {
            command.CommandText = "PRAGMA table_info(employee_day_assignments);";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (reader.GetString(1) == "employee_id")
                    employeeIdIsRequired = reader.GetInt32(3) != 0;
            }
        }

        if (!employeeIdIsRequired)
            return;

        using var transaction = _connection.BeginTransaction();
        using var migration = _connection.CreateCommand();
        migration.Transaction = transaction;
        migration.CommandText = """
            CREATE TABLE employee_day_assignments_new (
                date TEXT NOT NULL,
                employee_id TEXT,
                shift INTEGER,
                kind INTEGER NOT NULL,
                PRIMARY KEY (date, employee_id),
                FOREIGN KEY (employee_id) REFERENCES employees(id)
            );

            INSERT INTO employee_day_assignments_new (date, employee_id, shift, kind)
            SELECT date, employee_id, shift, kind
            FROM employee_day_assignments;

            DROP TABLE employee_day_assignments;
            ALTER TABLE employee_day_assignments_new RENAME TO employee_day_assignments;
            """;
        migration.ExecuteNonQuery();
        transaction.Commit();
    }

    private void EnsureSection8Schema()
    {
        EnsureColumn("settings", "warning_threshold_minutes", "INTEGER NOT NULL DEFAULT 30");
        EnsureColumn("settings", "outlook_cc_recipients", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn("special_events", "manual_fields_json", "TEXT NOT NULL DEFAULT '[]'");
        EnsureColumn("special_events", "imported_snapshot_json", "TEXT NOT NULL DEFAULT '{}'");
    }

    private void EnsureColumn(string tableName, string columnName, string definition)
    {
        using var pragma = _connection.CreateCommand();
        pragma.CommandText = $"PRAGMA table_info({tableName});";
        using var reader = pragma.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
                return;
        }
        reader.Close();

        using var alter = _connection.CreateCommand();
        alter.CommandText = $"ALTER TABLE {tableName} ADD COLUMN {columnName} {definition};";
        alter.ExecuteNonQuery();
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
                sick_hours,
                warning_threshold_minutes,
                outlook_cc_recipients
            ) VALUES (
                1, $shift1Start, $shift1End, $shift2Start, $shift2End,
                $fridayEnd, $schoolStart, $vacationHours, $sickHours,
                $warningThreshold, $outlookCc
            )
            ON CONFLICT(id) DO UPDATE SET
                shift1_start_ticks = excluded.shift1_start_ticks,
                shift1_end_ticks = excluded.shift1_end_ticks,
                shift2_start_ticks = excluded.shift2_start_ticks,
                shift2_end_ticks = excluded.shift2_end_ticks,
                friday_saturday_shift2_end_ticks = excluded.friday_saturday_shift2_end_ticks,
                school_cinema_shift1_start_ticks = excluded.school_cinema_shift1_start_ticks,
                vacation_hours = excluded.vacation_hours,
                sick_hours = excluded.sick_hours,
                warning_threshold_minutes = excluded.warning_threshold_minutes,
                outlook_cc_recipients = excluded.outlook_cc_recipients;
            """;
        command.Parameters.AddWithValue("$shift1Start", settings.Shift1Start.Ticks);
        command.Parameters.AddWithValue("$shift1End", settings.Shift1End.Ticks);
        command.Parameters.AddWithValue("$shift2Start", settings.Shift2Start.Ticks);
        command.Parameters.AddWithValue("$shift2End", settings.Shift2End.Ticks);
        command.Parameters.AddWithValue("$fridayEnd", settings.FridaySaturdayShift2End.Ticks);
        command.Parameters.AddWithValue("$schoolStart", settings.SchoolCinemaShift1Start.Ticks);
        command.Parameters.AddWithValue("$vacationHours", settings.VacationHours.ToString(System.Globalization.CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$sickHours", settings.SickHours.ToString(System.Globalization.CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$warningThreshold", settings.WarningThresholdMinutes);
                command.Parameters.AddWithValue("$outlookCc", settings.OutlookCcRecipients);
        command.ExecuteNonQuery();
    }

    public DienstplanSettings LoadSettings()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT
                shift1_start_ticks, shift1_end_ticks, shift2_start_ticks,
                shift2_end_ticks, friday_saturday_shift2_end_ticks,
                school_cinema_shift1_start_ticks, vacation_hours, sick_hours,
                warning_threshold_minutes, outlook_cc_recipients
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
            SickHours = decimal.Parse(reader.GetString(7), System.Globalization.CultureInfo.InvariantCulture),
            WarningThresholdMinutes = reader.GetInt32(8),
            OutlookCcRecipients = reader.GetString(9)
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
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : (ShiftType)reader.GetInt32(2),
                (AssignmentKind)reader.GetInt32(3)));
        }
        return assignments;
    }

    public IReadOnlyList<DateOnly> LoadMonthsWithAssignments()
    {
        var months = new List<DateOnly>();
        using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT DISTINCT substr(date, 1, 7)
            FROM employee_day_assignments
            ORDER BY 1;
            """;
        using var reader = command.ExecuteReader();
        while (reader.Read())
            months.Add(DateOnly.ParseExact(reader.GetString(0) + "-01", "yyyy-MM-dd"));
        return months;
    }

    public void ReplaceEmployeeDayAssignments(
        DateOnly from,
        DateOnly to,
        IEnumerable<EmployeeDayAssignment> assignments)
    {
        var scopedAssignments = assignments
            .Where(assignment => assignment.Date >= from && assignment.Date <= to)
            .ToArray();
        var namedAssignments = scopedAssignments
            .Where(assignment => assignment.EmployeeId is not null)
            .GroupBy(assignment => (assignment.Date, EmployeeId: assignment.EmployeeId))
            .Select(group => group.Last())
            .ToArray();
        var anonymousAssignments = scopedAssignments
            .Where(assignment => assignment.EmployeeId is null)
            .ToArray();
        var values = namedAssignments.Concat(anonymousAssignments).ToArray();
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
                employeeParameter.Value = (object?)assignment.EmployeeId ?? DBNull.Value;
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

    public void SeedSpecialEventExamples(DateOnly? referenceDate = null)
    {
        if (GetMetadata("special_event_examples_seeded") == "true")
            return;
        if (LoadSpecialEvents().Count != 0)
        {
            SetMetadata("special_event_examples_seeded", "true");
            return;
        }

        var reference = referenceDate ?? DateOnly.FromDateTime(DateTime.Today);
        var examples = new[]
        {
            new SpecialEvent
            {
                SourceKey = "example-premiere",
                SourceRow = 1,
                PresentationIndex = 1,
                Date = reference.AddDays(3),
                StartTime = new TimeSpan(18, 30, 0),
                ImportedStartTime = new TimeSpan(18, 30, 0),
                Kind = "Kinopremiere",
                Cinema = "Hauptkino",
                Film35 = "Ja",
                Price = "12 EUR",
                Visitors = "80",
                Contact = "Frau Müller",
                Remarks = "Frühzeitige Begrüßung und Vorführung"
            },
            new SpecialEvent
            {
                SourceKey = "example-spaetvorstellung",
                SourceRow = 2,
                PresentationIndex = 1,
                Date = reference.AddDays(10),
                StartTime = new TimeSpan(21, 15, 0),
                ImportedStartTime = new TimeSpan(21, 15, 0),
                Kind = "Spätvorstellung",
                Cinema = "Nebenkino",
                Price = "9 EUR",
                Visitors = "45",
                Contact = "Herr Schmidt",
                Remarks = "Zusätzliche Reinigung nach Vorstellung"
            },
            new SpecialEvent
            {
                SourceKey = "example-uebergabe",
                SourceRow = 3,
                PresentationIndex = 1,
                Date = reference.AddDays(18),
                StartTime = new TimeSpan(17, 45, 0),
                ImportedStartTime = new TimeSpan(17, 45, 0),
                Kind = "Übergabe",
                Cinema = "Hauptkino",
                Visitors = "25",
                Contact = "Projektleitung",
                Remarks = "Vorbereitungszeit und Geräteübergabe"
            },
            new SpecialEvent
            {
                SourceKey = "example-filmfest",
                SourceRow = 4,
                PresentationIndex = 1,
                Date = reference.AddDays(25),
                StartTime = new TimeSpan(20, 0, 0),
                ImportedStartTime = new TimeSpan(20, 0, 0),
                Kind = "Filmfest",
                Cinema = "Alle Kinos",
                Price = "Festival-Ticket",
                Visitors = "120",
                Contact = "Festivalbüro",
                Remarks = "Eröffnungsvorstellung"
            }
        };

        foreach (var eventItem in examples)
            SaveSpecialEvent(eventItem);

        SetMetadata("special_event_examples_seeded", "true");
    }

    public void SaveSpecialEvent(SpecialEvent specialEvent)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            INSERT INTO special_events (
                source_key, presentation_index, source_row, event_date,
                start_time_ticks, imported_start_time_ticks, start_time_is_manual,
                kind, cinema, film35, price, visitors, contact, remarks,
                manual_fields_json, imported_snapshot_json
            ) VALUES (
                $sourceKey, $presentationIndex, $sourceRow, $date,
                $startTime, $importedStartTime, $startManual,
                $kind, $cinema, $film35, $price, $visitors, $contact, $remarks,
                $manualFields, $importedSnapshot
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
                remarks = excluded.remarks,
                manual_fields_json = excluded.manual_fields_json,
                imported_snapshot_json = excluded.imported_snapshot_json;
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
        command.Parameters.AddWithValue("$manualFields", specialEvent.ManualFieldsJson);
        command.Parameters.AddWithValue("$importedSnapshot", specialEvent.ImportedSnapshotJson);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<SpecialEvent> LoadSpecialEvents(DateOnly? from = null, DateOnly? to = null)
    {
        var events = new List<SpecialEvent>();
        using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT source_key, presentation_index, source_row, event_date,
                   start_time_ticks, imported_start_time_ticks, start_time_is_manual,
                   kind, cinema, film35, price, visitors, contact, remarks,
                   manual_fields_json, imported_snapshot_json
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
                Remarks = reader.GetString(13),
                ManualFieldsJson = reader.GetString(14),
                ImportedSnapshotJson = reader.GetString(15)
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

    public void SaveChangeLog(
        string target,
        string previousValue,
        string newValue,
        string changeKind,
        string source)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            INSERT INTO change_log (
                changed_at, target, previous_value, new_value, change_kind, source
            ) VALUES (
                $changedAt, $target, $previousValue, $newValue, $changeKind, $source
            );
            """;
        command.Parameters.AddWithValue("$changedAt", DateTimeOffset.UtcNow.ToString("O"));
        command.Parameters.AddWithValue("$target", target);
        command.Parameters.AddWithValue("$previousValue", previousValue);
        command.Parameters.AddWithValue("$newValue", newValue);
        command.Parameters.AddWithValue("$changeKind", changeKind);
        command.Parameters.AddWithValue("$source", source);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<ChangeLogEntry> LoadChangeLog(int limit = 500)
    {
        var entries = new List<ChangeLogEntry>();
        using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT id, changed_at, target, previous_value, new_value, change_kind, source
            FROM change_log
            ORDER BY id DESC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            entries.Add(new ChangeLogEntry(
                reader.GetInt64(0),
                DateTimeOffset.Parse(reader.GetString(1)),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6)));
        }
        return entries;
    }

    public HolidayUpdateResult ReplaceImportedHolidays(
        IReadOnlyList<Holiday> imported,
        bool applyChanges)
    {
        var existing = LoadHolidays();
        var manualConflicts = existing
            .Where(h => h.Manual)
            .Where(manual => imported.Any(incoming =>
                incoming.Name == manual.Name &&
                (incoming.From != manual.From || incoming.To != manual.To)))
            .ToList();

        if (!applyChanges)
            return new HolidayUpdateResult(imported, manualConflicts, 0);

        using var transaction = _connection.BeginTransaction();
        using var command = _connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "DELETE FROM holidays WHERE manual = 0;";
        command.ExecuteNonQuery();

        foreach (var holiday in imported)
        {
            if (existing.Any(h => h.Manual &&
                                  h.Name == holiday.Name &&
                                  h.From == holiday.From &&
                                  h.To == holiday.To))
                continue;

            command.CommandText = """
                INSERT INTO holidays (name, date_from, date_to, manual)
                VALUES ($name, $from, $to, 0);
                """;
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$name", holiday.Name);
            command.Parameters.AddWithValue("$from", holiday.From.ToString("yyyy-MM-dd"));
            command.Parameters.AddWithValue("$to", holiday.To.ToString("yyyy-MM-dd"));
            command.ExecuteNonQuery();
        }
        transaction.Commit();
        return new HolidayUpdateResult(imported, manualConflicts, imported.Count);
    }

    // Ersetzt alle gesetzlichen Feiertage im Zeitraum (Quelle: IPublicHolidayProvider).
    public void ReplacePublicHolidays(IReadOnlyList<PublicHoliday> holidays, DateOnly from, DateOnly to)
    {
        using var transaction = _connection.BeginTransaction();
        using var command = _connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "DELETE FROM public_holidays WHERE date >= $from AND date <= $to;";
        command.Parameters.AddWithValue("$from", from.ToString("yyyy-MM-dd"));
        command.Parameters.AddWithValue("$to", to.ToString("yyyy-MM-dd"));
        command.ExecuteNonQuery();

        command.CommandText = "INSERT OR REPLACE INTO public_holidays (date, name) VALUES ($date, $name);";
        foreach (var holiday in holidays.Where(h => h.Date >= from && h.Date <= to))
        {
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$date", holiday.Date.ToString("yyyy-MM-dd"));
            command.Parameters.AddWithValue("$name", holiday.Name);
            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    public IReadOnlyList<PublicHoliday> LoadPublicHolidays(DateOnly from, DateOnly to)
    {
        var holidays = new List<PublicHoliday>();
        using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT date, name FROM public_holidays
            WHERE date >= $from AND date <= $to
            ORDER BY date;
            """;
        command.Parameters.AddWithValue("$from", from.ToString("yyyy-MM-dd"));
        command.Parameters.AddWithValue("$to", to.ToString("yyyy-MM-dd"));
        using var reader = command.ExecuteReader();
        while (reader.Read())
            holidays.Add(new PublicHoliday(DateOnly.ParseExact(reader.GetString(0), "yyyy-MM-dd"), reader.GetString(1)));
        return holidays;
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

    public void DeleteHoliday(string name, DateOnly from, DateOnly to)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            DELETE FROM holidays
            WHERE name = $name AND date_from = $from AND date_to = $to AND manual = 1;
            """;
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$from", from.ToString("yyyy-MM-dd"));
        command.Parameters.AddWithValue("$to", to.ToString("yyyy-MM-dd"));
        command.ExecuteNonQuery();
    }

    public void DeleteSchoolCinemaPeriod(DateOnly from, DateOnly to)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "DELETE FROM school_cinema_periods WHERE date_from = $from AND date_to = $to;";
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
