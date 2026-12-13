namespace Dienstplan.App;

public sealed class ExcelExportDialog : Form
{
    private readonly RadioButton _standard = new()
    {
        Text = "Aktueller Monat und Folgemonat",
        AutoSize = true,
        Checked = true
    };

    private readonly RadioButton _custom = new()
    {
        Text = "Export-Zeitraum ändern",
        AutoSize = true
    };

    private readonly RadioButton _fullYear = new()
    {
        Text = "Ganzes Jahr",
        AutoSize = true
    };

    private readonly ComboBox _fromMonth = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 130
    };

    private readonly ComboBox _toMonth = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 130
    };

    private readonly NumericUpDown _year = new()
    {
        Minimum = 2000,
        Maximum = 2100,
        Width = 90
    };

    public DateOnly From { get; private set; }
    public DateOnly To { get; private set; }

    public ExcelExportDialog()
    {
        Text = "Excel-Export";
        AppTheme.ApplyDialog(this);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(410, 210);

        var today = DateTime.Today;
        var monthNames = new[]
        {
            "Januar", "Februar", "März", "April", "Mai", "Juni",
            "Juli", "August", "September", "Oktober", "November", "Dezember"
        };
        _fromMonth.Items.AddRange(monthNames);
        _toMonth.Items.AddRange(monthNames);
        _fromMonth.SelectedIndex = today.Month - 1;
        _toMonth.SelectedIndex = today.Month - 1;
        _year.Value = today.Year;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14),
            ColumnCount = 4,
            RowCount = 6
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));

        layout.Controls.Add(_standard, 0, 0);
        layout.SetColumnSpan(_standard, 4);
        layout.Controls.Add(_custom, 0, 1);
        layout.SetColumnSpan(_custom, 4);
        layout.Controls.Add(new Label { Text = "Von:", AutoSize = true }, 0, 2);
        layout.Controls.Add(_fromMonth, 1, 2);
        layout.Controls.Add(new Label { Text = "Bis:", AutoSize = true }, 2, 2);
        layout.Controls.Add(_toMonth, 3, 2);
        layout.Controls.Add(new Label { Text = "Jahr:", AutoSize = true }, 0, 3);
        layout.Controls.Add(_year, 1, 3);
        layout.Controls.Add(_fullYear, 0, 4);
        layout.SetColumnSpan(_fullYear, 4);

        var okButton = new Button
        {
            Text = "Exportieren",
            DialogResult = DialogResult.OK,
            Width = 110
        };
        var cancelButton = new Button
        {
            Text = "Abbrechen",
            DialogResult = DialogResult.Cancel,
            Width = 110
        };
        layout.Controls.Add(okButton, 2, 5);
        layout.Controls.Add(cancelButton, 3, 5);
        AcceptButton = okButton;
        CancelButton = cancelButton;
        Controls.Add(layout);
        AppTheme.ApplyControls(this);

        _custom.CheckedChanged += (_, _) =>
        {
            _fromMonth.Enabled = _custom.Checked;
            _toMonth.Enabled = _custom.Checked;
        };
        _fullYear.CheckedChanged += (_, _) =>
            _year.Enabled = _fullYear.Checked || _custom.Checked;
        _year.Enabled = false;
        _fromMonth.Enabled = false;
        _toMonth.Enabled = false;
    }

    public void ApplySelection()
    {
        var today = DateTime.Today;
        var year = (int)_year.Value;

        if (_standard.Checked)
        {
            var next = new DateOnly(today.Year, today.Month, 1).AddMonths(1);
            From = new DateOnly(today.Year, today.Month, 1);
            To = new DateOnly(next.Year, next.Month,
                DateTime.DaysInMonth(next.Year, next.Month));
            return;
        }

        if (_fullYear.Checked)
        {
            From = new DateOnly(year, 1, 1);
            To = new DateOnly(year, 12, 31);
            return;
        }

        var fromMonth = _fromMonth.SelectedIndex + 1;
        var toMonth = _toMonth.SelectedIndex + 1;
        if (toMonth < fromMonth)
            throw new InvalidOperationException(
                "Der Endmonat darf nicht vor dem Startmonat liegen.");

        From = new DateOnly(year, fromMonth, 1);
        To = new DateOnly(year, toMonth,
            DateTime.DaysInMonth(year, toMonth));
    }
}
