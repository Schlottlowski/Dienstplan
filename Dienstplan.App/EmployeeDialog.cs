using Dienstplan.Core;

namespace Dienstplan.App;

public sealed class EmployeeDialog : Form
{
    private readonly AppDatabase _database;
    private readonly DataGridView _grid = new();
    private readonly HashSet<string> _employeesToDelete = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _employeeActiveById = new(StringComparer.Ordinal);
    private readonly Button _saveButton = new() { Text = "Speichern", DialogResult = DialogResult.OK };
    private readonly Button _cancelButton = new() { Text = "Abbrechen", DialogResult = DialogResult.Cancel };

    public EmployeeDialog(AppDatabase database)
    {
        _database = database;
        Text = "Mitarbeitende";
        AppTheme.ApplyDialog(this);
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(850, 500);
        BuildLayout();
        AppTheme.ApplyControls(this);
        LoadEmployees();
    }

    private void BuildLayout()
    {
        _grid.Dock = DockStyle.Fill;
        _grid.AllowUserToAddRows = true;
        _grid.AllowUserToDeleteRows = false;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.Columns.Add("Id", "ID");
        _grid.Columns["Id"]!.ReadOnly = true;
        _grid.Columns.Add("Name", "Name");
        _grid.Columns.Add(new DataGridViewComboBoxColumn
        {
            Name = "Role",
            HeaderText = "Rolle",
            FlatStyle = FlatStyle.Flat,
            DataSource = new[] { "Vollzeit", "Aushilfe" },
            ValueType = typeof(string),
            DefaultCellStyle = { NullValue = "Vollzeit" }
        });
        _grid.Columns.Add("Order", "Reihenfolge");
        _grid.Columns.Add("Email", "E-Mail");
        _grid.Columns.Add(new DataGridViewButtonColumn
        {
            Name = "Delete",
            HeaderText = "",
            Text = "Löschen",
            UseColumnTextForButtonValue = true,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            Width = 90
        });
        _grid.CellContentClick += Grid_CellContentClick;

        var buttonPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 45,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(8)
        };
        buttonPanel.Controls.Add(_saveButton);
        buttonPanel.Controls.Add(_cancelButton);
        _saveButton.Click += SaveEmployees;

        Controls.Add(_grid);
        Controls.Add(buttonPanel);
    }

    private void LoadEmployees()
    {
        _grid.Rows.Clear();
        _employeeActiveById.Clear();
        foreach (var employee in _database.LoadEmployees())
        {
            _employeeActiveById[employee.Id] = employee.Active;
            _grid.Rows.Add(
                employee.Id,
                employee.Name,
                NormalizeRole(employee.Role),
                employee.Order,
                employee.Email);
        }
    }

    private static string NormalizeRole(string role)
        => role.Equals("Aushilfe", StringComparison.OrdinalIgnoreCase)
            ? "Aushilfe"
            : "Vollzeit";

    private void Grid_CellContentClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0 || _grid.Columns[e.ColumnIndex].Name != "Delete")
            return;

        var row = _grid.Rows[e.RowIndex];
        if (row.IsNewRow)
            return;

        var id = row.Cells["Id"].Value?.ToString();
        var name = row.Cells["Name"].Value?.ToString();
        if (string.IsNullOrWhiteSpace(id))
        {
            _grid.Rows.RemoveAt(e.RowIndex);
            return;
        }

        var confirmation = MessageBox.Show(
            $"Mitarbeiter „{name}“ löschen? Vergangene Schichten bleiben anonymisiert erhalten.",
            "Mitarbeiter löschen",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (confirmation != DialogResult.Yes)
            return;

        _employeesToDelete.Add(id);
        _grid.Rows.RemoveAt(e.RowIndex);
    }

    private void SaveEmployees(object? sender, EventArgs e)
    {
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.IsNewRow)
                continue;

            var name = row.Cells["Name"].Value?.ToString()?.Trim();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            var id = row.Cells["Id"].Value?.ToString()?.Trim() ?? "";
            var role = row.Cells["Role"].Value?.ToString()?.Trim();
            var order = int.TryParse(row.Cells["Order"].Value?.ToString(), out var parsed)
                ? parsed
                : 0;
            var email = row.Cells["Email"].Value?.ToString()?.Trim() ?? "";
            var active = _employeeActiveById.TryGetValue(id, out var wasActive)
                ? wasActive
                : true;
            var savedId = _database.SaveEmployee(
                new Employee(id, name, active, role is "Aushilfe" ? role : "Vollzeit", order, email));
            row.Cells["Id"].Value = savedId;
        }

        foreach (var id in _employeesToDelete)
            _database.DeleteEmployee(id, DateOnly.FromDateTime(DateTime.Today));
    }
}
