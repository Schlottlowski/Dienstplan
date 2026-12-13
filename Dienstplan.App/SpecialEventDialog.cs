using Dienstplan.Core;

namespace Dienstplan.App;

public sealed class SpecialEventDialog : Form
{
    private readonly DateTimePicker _date = new() { Format = DateTimePickerFormat.Short };
    private readonly TextBox _time = new();
    private readonly TextBox _kind = new();
    private readonly TextBox _cinema = new();
    private readonly TextBox _film35 = new();
    private readonly TextBox _price = new();
    private readonly TextBox _visitors = new();
    private readonly TextBox _contact = new();
    private readonly TextBox _remarks = new();

    public SpecialEventDialog(DateOnly initialDate)
    {
        Text = "Sonderveranstaltung manuell hinzufügen";
        AppTheme.ApplyDialog(this);
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(520, 520);
        MinimumSize = new Size(520, 520);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        _date.Value = initialDate.ToDateTime(TimeOnly.MinValue);
        BuildLayout();
        AppTheme.ApplyControls(this);
    }

    public SpecialEvent? Result { get; private set; }

    private void BuildLayout()
    {
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 10,
            Padding = new Padding(12),
            AutoSize = true
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        AddRow(table, 0, "Datum:", _date);
        AddRow(table, 1, "Uhrzeit (HH:mm):", _time);
        AddRow(table, 2, "Art:", _kind);
        AddRow(table, 3, "Kino:", _cinema);
        AddRow(table, 4, "35-mm:", _film35);
        AddRow(table, 5, "Preis:", _price);
        AddRow(table, 6, "Besucher:", _visitors);
        AddRow(table, 7, "Kontakt:", _contact);
        AddRow(table, 8, "Bemerkungen:", _remarks);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(8)
        };
        var save = new Button { Text = "Hinzufügen", DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel };
        save.Click += Save;
        buttons.Controls.Add(save);
        buttons.Controls.Add(cancel);

        Controls.Add(table);
        Controls.Add(buttons);
        AcceptButton = save;
        CancelButton = cancel;
    }

    private static void AddRow(TableLayoutPanel table, int row, string label, Control control)
    {
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, row == 8 ? 95 : 36));
        table.Controls.Add(new Label
        {
            Text = label,
            TextAlign = ContentAlignment.MiddleLeft,
            Dock = DockStyle.Fill
        }, 0, row);
        if (control is TextBox textBox)
            textBox.Multiline = row == 8;
        control.Dock = DockStyle.Fill;
        table.Controls.Add(control, 1, row);
    }

    private void Save(object? sender, EventArgs e)
    {
        var kind = _kind.Text.Trim();
        if (string.IsNullOrWhiteSpace(kind))
        {
            MessageBox.Show("Bitte geben Sie die Art der Veranstaltung ein.", "Sonderveranstaltung",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            DialogResult = DialogResult.None;
            return;
        }

        TimeSpan? startTime = null;
        if (!string.IsNullOrWhiteSpace(_time.Text))
        {
            if (!TimeSpan.TryParseExact(_time.Text.Trim(), @"hh\:mm", null, out var parsedTime))
            {
                MessageBox.Show("Die Uhrzeit muss im Format HH:mm eingegeben werden.", "Sonderveranstaltung",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                DialogResult = DialogResult.None;
                return;
            }
            startTime = parsedTime;
        }

        var fields = new List<string>();
        if (startTime.HasValue) fields.Add("StartTime");
        if (kind.Length > 0) fields.Add("Kind");
        if (_cinema.Text.Trim().Length > 0) fields.Add("Cinema");
        if (_film35.Text.Trim().Length > 0) fields.Add("Film35");
        if (_price.Text.Trim().Length > 0) fields.Add("Price");
        if (_visitors.Text.Trim().Length > 0) fields.Add("Visitors");
        if (_contact.Text.Trim().Length > 0) fields.Add("Contact");
        if (_remarks.Text.Trim().Length > 0) fields.Add("Remarks");

        var date = DateOnly.FromDateTime(_date.Value.Date);
        Result = new SpecialEvent
        {
            SourceKey = "manual-" + Guid.NewGuid().ToString("N"),
            SourceRow = 0,
            PresentationIndex = 1,
            Date = date,
            StartTime = startTime,
            ImportedStartTime = startTime,
            StartTimeIsManual = startTime.HasValue,
            ManualFieldsJson = System.Text.Json.JsonSerializer.Serialize(fields),
            ImportedSnapshotJson = "{}",
            Kind = kind,
            Cinema = _cinema.Text.Trim(),
            Film35 = _film35.Text.Trim(),
            Price = _price.Text.Trim(),
            Visitors = _visitors.Text.Trim(),
            Contact = _contact.Text.Trim(),
            Remarks = _remarks.Text.Trim()
        };
    }
}
