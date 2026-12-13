using System.Drawing.Drawing2D;

namespace Dienstplan.App;

internal static class AppTheme
{
    internal static readonly Color Accent = Color.FromArgb(226, 29, 45);
    internal static readonly Color AccentDark = Color.FromArgb(178, 18, 32);
    internal static readonly Color Ink = Color.FromArgb(32, 38, 48);
    internal static readonly Color Muted = Color.FromArgb(105, 112, 124);
    internal static readonly Color Surface = Color.FromArgb(255, 255, 255);
    internal static readonly Color Canvas = Color.FromArgb(245, 247, 250);
    internal static readonly Color Border = Color.FromArgb(221, 225, 232);
    internal static readonly Color Header = Color.FromArgb(31, 39, 51);
    internal static readonly Color HeaderText = Color.FromArgb(255, 255, 255);
    internal static readonly Color Today = Color.FromArgb(237, 244, 252);
    internal static readonly Color Work = Color.FromArgb(232, 246, 238);
    internal static readonly Color Vacation = Color.FromArgb(229, 239, 248);
    internal static readonly Color Sick = Color.FromArgb(253, 233, 226);
    internal static readonly Font BodyFont = new("Segoe UI", 9f, FontStyle.Regular);
    internal static readonly Font TitleFont = new("Segoe UI", 14f, FontStyle.Bold);

    internal static void ApplyForm(Form form)
    {
        form.Font = BodyFont;
        form.BackColor = Canvas;
        form.ForeColor = Ink;
        form.StartPosition = FormStartPosition.CenterParent;
    }

    internal static void ApplyDialog(Form form)
    {
        ApplyForm(form);
        form.BackColor = Surface;
    }

    internal static void ApplyControls(Control control)
    {
        if (control is Button button)
            StyleButton(button);
        else if (control is TextBox textBox)
        {
            textBox.BorderStyle = BorderStyle.FixedSingle;
            textBox.BackColor = Surface;
            textBox.ForeColor = Ink;
        }
        else if (control is ComboBox combo)
        {
            combo.FlatStyle = FlatStyle.Flat;
            combo.BackColor = Surface;
            combo.ForeColor = Ink;
        }
        else if (control is NumericUpDown numeric)
        {
            numeric.BorderStyle = BorderStyle.FixedSingle;
            numeric.BackColor = Surface;
            numeric.ForeColor = Ink;
        }
        else if (control is Label || control is RadioButton || control is CheckBox)
        {
            control.ForeColor = Ink;
        }
        else if (control is DataGridView grid)
        {
            StyleGrid(grid);
        }
        else if (control is TableLayoutPanel || control is FlowLayoutPanel || control is Panel)
        {
            control.BackColor = Surface;
        }

        foreach (Control child in control.Controls)
            ApplyControls(child);
    }

    internal static void StyleGrid(DataGridView grid)
    {
        grid.EnableHeadersVisualStyles = false;
        grid.BackgroundColor = Canvas;
        grid.BorderStyle = BorderStyle.None;
        grid.GridColor = Border;
        grid.Font = BodyFont;
        grid.DefaultCellStyle.Font = BodyFont;
        grid.DefaultCellStyle.ForeColor = Ink;
        grid.DefaultCellStyle.BackColor = Surface;
        grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(220, 232, 246);
        grid.DefaultCellStyle.SelectionForeColor = Ink;
        grid.ColumnHeadersDefaultCellStyle.BackColor = Header;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = HeaderText;
        grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        grid.RowHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
    }

    internal static void StyleToolbar(ToolStrip toolbar)
    {
        toolbar.RenderMode = ToolStripRenderMode.ManagerRenderMode;
        toolbar.Renderer = new ThemeToolStripRenderer();
        toolbar.BackColor = Header;
        toolbar.ForeColor = HeaderText;
        toolbar.Font = new Font("Segoe UI", 9f, FontStyle.Regular);
        toolbar.Height = 44;
        toolbar.Padding = new Padding(8, 5, 8, 5);

        foreach (var item in toolbar.Items.OfType<ToolStripItem>())
        {
            item.ForeColor = HeaderText;
            item.BackColor = Header;
        }
    }

    internal static void StyleButton(Button button)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = Border;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(248, 249, 251);
        button.Cursor = Cursors.Hand;
        button.Height = 34;

        if (button.DialogResult == DialogResult.OK)
        {
            button.BackColor = Accent;
            button.ForeColor = Color.White;
            button.FlatAppearance.BorderColor = Accent;
            button.FlatAppearance.MouseOverBackColor = AccentDark;
        }
        else
        {
            button.BackColor = Surface;
            button.ForeColor = Ink;
        }
    }

    private sealed class ThemeToolStripRenderer : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using var brush = new SolidBrush(Header);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var bounds = new Rectangle(Point.Empty, e.Item.Size);
            var color = e.Item.Selected ? Accent : Header;
            using var brush = new SolidBrush(color);
            e.Graphics.FillRectangle(brush, bounds);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            var x = e.Vertical ? e.Item.Width / 2 : 4;
            var y = e.Vertical ? 5 : e.Item.Height / 2;
            var w = e.Vertical ? 1 : e.Item.Width - 8;
            var h = e.Vertical ? e.Item.Height - 10 : 1;
            using var pen = new Pen(Color.FromArgb(70, 255, 255, 255));
            e.Graphics.DrawRectangle(pen, x, y, w, h);
        }
    }
}
