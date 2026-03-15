using System;
using System.Drawing;
using System.Windows.Forms;

namespace Switcher;

public class ModernTextBox : TextBox
{
    public new string PlaceholderText { get; set; } = string.Empty;

    public ModernTextBox()
    {
        BorderStyle = BorderStyle.None;
        BackColor = ColorTranslator.FromHtml("#2f3136"); // Discord panel color
        ForeColor = ColorTranslator.FromHtml("#E6E6F0");
        Font = new Font("Segoe UI", 9F, FontStyle.Regular);
        Margin = new Padding(0);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);

        const int WM_PAINT = 0x000F;
        if (m.Msg == WM_PAINT)
        {
            using var g = CreateGraphics();
            var rect = ClientRectangle;

            using var pen = new Pen(ColorTranslator.FromHtml("#343450"), 1);
            g.DrawRectangle(pen, 0, 0, rect.Width - 1, rect.Height - 1);

            if (!Focused && string.IsNullOrEmpty(Text) && !string.IsNullOrEmpty(PlaceholderText))
            {
                TextRenderer.DrawText(
                    g,
                    PlaceholderText,
                    Font,
                    new Rectangle(4, 2, rect.Width - 8, rect.Height - 4),
                    ColorTranslator.FromHtml("#666688"),
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            }
        }
    }
}


