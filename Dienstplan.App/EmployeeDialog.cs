using Dienstplan.Core;

namespace Dienstplan.App;

public sealed class EmployeeDialog : Form
{
    private readonly AppDatabase _database;
    private readonly DataGridView _grid = new();
    private readonly Button _saveButton = new() { Text = "Speichern", DialogResult = DialogResult.OK };
    private readonly Button _cancelButton = new() { Text = "Abbrechen", DialogResult = DialogResult.Cancel };

    public EmployeeDialog(AppDatabase database)
    {
        _database = database;
        Text = "Mitarbeitende";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(850, 500);
        BuildLayout();
        LoadEmployees();
    }

    private void BuildLayout()
    {
        _grid.Dock = DockStyle.Fill;
        _grid.AllowUserToAddRows = true;
        _grid.AllowUserToDeleteRows = true;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.Columns.Add("Id", "ID");
        _grid.Columns.Add("Name", "Name");
        _grid.Columns.Add("Active", "Aktiv");
        _grid.Columns.Add("Role", "Rolle");
        _grid.Columns.Add("Order", "Reihenfolge");
        _grid.Columns.Add("Email", "E-Mail");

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
        foreach (var employee in _database.LoadEmployees())
        {
            _grid.Rows.Add(
                employee.Id,
                employee.Name,
                employee.Active,
                employee.Role,
                employee.Order,
                employee.Email);
        }
    }

    private void SaveEmployees(object? sender, EventArgs e)
    {
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.IsNewRow)
                continue;

            var id = row.Cells["Id"].Value?.ToString()?.Trim();
            var name = row.Cells["Name"].Value?.ToString()?.Trim();
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name))
                continue;

            var active = Convert.ToBoolean(row.Cells["Active"].Value ?? true);
            var role = row.Cells["Role"].Value?.ToString()?.Trim() ?? "";
            var order = int.TryParse(row.Cells["Order"].Value?.ToString(), out var parsed)
                ? parsed
                : 0;
            var email = row.Cells["Email"].Value?.ToString()?.Trim() ?? "";
            _database.SaveEmployee(new Employee(id, name, active, role, order, email));
        }
    }
}
