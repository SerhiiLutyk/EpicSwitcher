using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Switcher;

public class AccountListBox : ListBox
{
    public event EventHandler? SelectionChangedVisual;
    private BufferedGraphicsContext _bufferedContext;

    public AccountListBox()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = 60; // Better spacing for account items
        IntegralHeight = false;

        // Темний стиль в дусі Discord
        BackColor = ColorTranslator.FromHtml("#2f3136");
        ForeColor = Color.White;
        BorderStyle = BorderStyle.None;

        // Use BufferedGraphicsContext for flicker elimination
        _bufferedContext = BufferedGraphicsManager.Current;
        // Set initial buffer size only if dimensions are valid (use Math.Max to ensure positive values)
        int bufferWidth = Math.Max(1, Width + 1);
        int bufferHeight = Math.Max(1, Height + 1);
        _bufferedContext.MaximumBuffer = new Size(bufferWidth, bufferHeight);

        SetStyle(ControlStyles.AllPaintingInWmPaint, true);
        SetStyle(ControlStyles.UserPaint, false);
        SetStyle(ControlStyles.DoubleBuffer, true);
        SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
        SetStyle(ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.SupportsTransparentBackColor, false);

        DoubleBuffered = true;

        SelectedIndexChanged += (s, e) => SelectionChangedVisual?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        // IMPORTANT: Do NOT call base.OnDrawItem - this causes the blink
        if (e.Index < 0 || e.Index >= Items.Count)
            return;

        var bounds = e.Bounds;
        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

        // Use BufferedGraphicsContext for flicker elimination
        using (var bufferedGraphics = _bufferedContext.Allocate(e.Graphics, bounds))
        {
            var g = bufferedGraphics.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // Clear background
            g.Clear(BackColor);

            // Rounded rectangle background color
            Color backColor = selected
                ? ColorTranslator.FromHtml("#5865f2") // Discord blue when selected
                : ColorTranslator.FromHtml("#2f3136"); // Normal background

            // Draw rounded rectangle background
            float radius = 8f;
            var itemRect = new Rectangle(4, 4, bounds.Width - 8, bounds.Height - 8);
            using (var path = RoundedRect(itemRect, radius))
            using (var bg = new SolidBrush(backColor))
            {
                g.FillPath(bg, path);
            }

            // Draw small circle/icon placeholder on the left (at X: 16, Y: center)
            int iconSize = 32;
            int iconX = 16;
            int iconY = (bounds.Height - iconSize) / 2;
            using (var iconBrush = new SolidBrush(ColorTranslator.FromHtml("#5865f2")))
            {
                g.FillEllipse(iconBrush, iconX, iconY, iconSize, iconSize);
            }

            // Draw Account Name at X: 50, Y: 10 with Font(Bold)
            string accountName = Items[e.Index].ToString() ?? "Account";
            using var nameFont = new Font("Segoe UI", 10F, FontStyle.Bold);
            TextRenderer.DrawText(
                g,
                accountName,
                nameFont,
                new Rectangle(50, 10, bounds.Width - 60, 20),
                Color.White,
                TextFormatFlags.Left | TextFormatFlags.Top);

            // Draw Subtitle at X: 50, Y: 30 with Gray color
            using var subtitleFont = new Font("Segoe UI", 8F, FontStyle.Regular);
            TextRenderer.DrawText(
                g,
                "Epic Games акаунт",
                subtitleFont,
                new Rectangle(50, 30, bounds.Width - 60, 20),
                ColorTranslator.FromHtml("#A0A0C0"), // Gray color
                TextFormatFlags.Left | TextFormatFlags.Top);

            // Draw focus rectangle if needed
            if ((e.State & DrawItemState.Focus) == DrawItemState.Focus)
            {
                using var focusPen = new Pen(Color.FromArgb(120, Color.White), 1);
                using var focusPath = RoundedRect(itemRect, radius);
                g.DrawPath(focusPen, focusPath);
            }

            // Render the buffered graphics
            bufferedGraphics.Render();
        }
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        // Update buffer size on resize - use Math.Max to ensure positive values even during layout
        int bufferWidth = Math.Max(1, Width + 1);
        int bufferHeight = Math.Max(1, Height + 1);
        _bufferedContext.MaximumBuffer = new Size(bufferWidth, bufferHeight);
    }
}
