// Copyright (c) Mouse Without Borders contributors. Licensed under the MIT license.
#if PORTABLE_SINGLE_FILE
using System;
using System.Drawing;
using System.Windows.Forms;
using MouseWithoutBorders.Core;

namespace MouseWithoutBorders;

internal sealed class WindowsDisplayNumberForm : System.Windows.Forms.Form
{
    private readonly NumericUpDown number;
    internal int Number => (int)number.Value;

    internal WindowsDisplayNumberForm(Rectangle screenArea, int initial)
    {
        Text = Ui.Text("Windows screen number");
        ClientSize = new Size(430, 136);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        Font = SystemFonts.MessageBoxFont;
        StandaloneBranding.Apply(this);

        var prompt = new Label
        {
            Text = Ui.Text("Enter the number Windows Display Settings shows when you identify this screen. Use 0 to clear the number."),
            Bounds = new Rectangle(16, 14, 398, 45),
        };
        number = new NumericUpDown
        {
            Minimum = 0, Maximum = 999, Value = Math.Clamp(initial, 0, 999),
            Bounds = new Rectangle(16, 64, 100, 24), AccessibleName = Ui.Text("Windows screen number"),
        };
        var save = new Button { Text = Ui.Text("Apply"), DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = Ui.Text("Cancel"), DialogResult = DialogResult.Cancel, AutoSize = true };
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(8), FlowDirection = FlowDirection.RightToLeft,
        };
        actions.Controls.AddRange([cancel, save]);
        Controls.AddRange([prompt, number, actions]);
        AcceptButton = save;
        CancelButton = cancel;
        Shown += (_, _) => Location = new Point(screenArea.Left + Math.Max(0, (screenArea.Width - Width) / 2),
            screenArea.Top + Math.Max(0, (screenArea.Height - Height) / 2));
        // Start on the target screen so its DPI is used before final centring.
        Location = screenArea.Location;
    }
}
#endif
