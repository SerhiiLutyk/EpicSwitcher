using System.Drawing;
using System.Drawing.Drawing2D;

namespace Switcher;

public static class ModernIcons
{
    public static Image FolderIcon(Color color)
    {
        var bmp = new Bitmap(20, 20);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        var rect = new Rectangle(2, 6, 16, 10);
        var tabRect = new Rectangle(3, 4, 6, 4);

        using var brush = new SolidBrush(color);
        using var dark = new SolidBrush(ControlPaint.Dark(color));

        g.FillRectangle(brush, tabRect);
        g.FillRectangle(dark, rect);

        using var pen = new Pen(Color.FromArgb(180, Color.Black), 1);
        g.DrawRectangle(pen, rect);
        g.DrawRectangle(pen, tabRect);

        return bmp;
    }
}



