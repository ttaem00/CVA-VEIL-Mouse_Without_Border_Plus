// Copyright (c) Mouse Without Borders contributors. Licensed under the MIT license.
#if PORTABLE_SINGLE_FILE
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MouseWithoutBorders.Core;

namespace MouseWithoutBorders;

internal sealed class WindowsDisplayNumberForm : System.Windows.Forms.Form
{
    internal sealed record Display(string Binding, Rectangle Bounds, int Number);

    private readonly Dictionary<string, TextBox> entries = new(StringComparer.Ordinal);
    private readonly Label error;

    internal Dictionary<string, int> Numbers => entries.ToDictionary(pair => pair.Key,
        pair => string.IsNullOrWhiteSpace(pair.Value.Text) ? 0
            : int.TryParse(pair.Value.Text, out int number) ? number : -1, StringComparer.Ordinal);

    internal WindowsDisplayNumberForm(IReadOnlyList<Display> displays, IReadOnlyList<Rectangle> desktop, bool allowUnmatched = false)
    {
        bool hasUnavailableDisplay = displays.Count != desktop.Count;
        Text = Ui.Text("Match monitors");
        ClientSize = new Size(450, 240 + 30 * Math.Min(displays.Count, 7) + (hasUnavailableDisplay ? 42 : 0));
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        Font = SystemFonts.MessageBoxFont;
        StandaloneBranding.Apply(this);

        var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12) };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var prompt = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(415, 0),
            Text = Ui.Text("Compare these numbers with Identify in Windows Display Settings. Correct any differences, then save.")
                + (allowUnmatched ? " " + Ui.Text("Leave a field blank to clear its number.") : string.Empty),
        };
        content.Controls.Add(prompt);

        var map = new Panel { Dock = DockStyle.Fill, BackColor = SystemColors.ControlLight, AccessibleName = Ui.Text("Physical screen positions") };
        map.Paint += (_, args) => DrawMonitorMap(map.ClientRectangle, args.Graphics, displays, desktop);
        content.Controls.Add(map);

        var fields = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, AutoScroll = true, WrapContents = false,
        };
        for (int i = 0; i < displays.Count; i++)
        {
            var display = displays[i];
            string label = Ui.Format("Screen {0}", MapLabel(i));
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            var number = new TextBox
            {
                Width = 74,
                MaxLength = 3,
                Text = display.Number > 0 ? display.Number.ToString() : string.Empty,
                AccessibleName = Ui.Format("Windows number for {0}", label),
            };
            entries.Add(display.Binding, number);
            row.Controls.AddRange([new Label { Text = label, Width = 135, TextAlign = ContentAlignment.MiddleLeft }, number]);
            fields.Controls.Add(row);
        }
        content.Controls.Add(fields);

        var notice = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(415, 0),
            Text = hasUnavailableDisplay ? Ui.Text("Some screens could not be identified and are not included.") : string.Empty,
            Visible = hasUnavailableDisplay,
        };
        content.Controls.Add(notice);

        error = new Label
        {
            AutoSize = true, MaximumSize = new Size(415, 0), ForeColor = SystemColors.HotTrack, AccessibleRole = AccessibleRole.Alert,
        };
        content.Controls.Add(error);

        var save = new Button { Text = Ui.Text("Confirm and save"), DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = Ui.Text("Cancel"), DialogResult = DialogResult.Cancel, AutoSize = true };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        actions.Controls.AddRange([cancel, save]);
        content.Controls.Add(actions);

        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 106));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(content);
        AcceptButton = save;
        CancelButton = cancel;
    }

    internal void ShowError(string message)
    {
        error.Text = message;
        AccessibleDescription = message;
        AccessibilityNotifyClients(AccessibleEvents.SystemAlert, -1);
    }

    private static string MapLabel(int index) => index < 26 ? ((char)('A' + index)).ToString() : $"#{index + 1}";

    private void DrawMonitorMap(Rectangle client, Graphics graphics, IReadOnlyList<Display> displays, IReadOnlyList<Rectangle> desktop)
    {
        if (desktop.Count == 0 || client.Width <= 16 || client.Height <= 16) return;
        var bounds = desktop.Aggregate(Rectangle.Union);
        float scale = Math.Min((client.Width - 16) / (float)bounds.Width, (client.Height - 16) / (float)bounds.Height);
        float x = (client.Width - bounds.Width * scale) / 2;
        float y = (client.Height - bounds.Height * scale) / 2;
        Rectangle Tile(Rectangle screen) => new((int)(x + (screen.Left - bounds.Left) * scale),
            (int)(y + (screen.Top - bounds.Top) * scale), Math.Max(1, (int)(screen.Width * scale)), Math.Max(1, (int)(screen.Height * scale)));
        foreach (var screen in desktop)
            graphics.DrawRectangle(SystemPens.GrayText, Tile(screen));

        for (int i = 0; i < displays.Count; i++)
        {
            var tile = Tile(displays[i].Bounds);
            graphics.FillRectangle(SystemBrushes.Window, tile);
            graphics.DrawRectangle(SystemPens.WindowText, tile);
            TextRenderer.DrawText(graphics, MapLabel(i), Font, tile, SystemColors.WindowText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}
#endif
