using System;
using System.Drawing;
using System.Windows.Forms;

namespace Switcher;

public class ModernButton : Button
{
    public bool Primary { get; set; }
    public bool Danger { get; set; }

    private float _hoverProgress;
    private bool _hovering;
    private bool _pressing;
    private readonly System.Windows.Forms.Timer _animTimer;

    public ModernButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = ColorTranslator.FromHtml("#343450");
        ForeColor = ColorTranslator.FromHtml("#E6E6F0");
        Font = new Font(SystemFonts.DefaultFont.FontFamily, 9F, FontStyle.Bold);
        Cursor = Cursors.Hand;
        Padding = new Padding(8, 4, 8, 4);
        DoubleBuffered = true;

        _animTimer = new System.Windows.Forms.Timer { Interval = 15 };
        _animTimer.Tick += (s, e) =>
        {
            float target = _hovering ? 1f : 0f;
            if (Math.Abs(_hoverProgress - target) < 0.01f)
            {
                _hoverProgress = target;
                _animTimer.Stop();
            }
            else
            {
                _hoverProgress += (target - _hoverProgress) * 0.2f;
            }

            Invalidate();
        };
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hovering = true;
        _animTimer.Start();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovering = false;
        _pressing = false;
        _animTimer.Start();
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        base.OnMouseDown(mevent);
        _pressing = true;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        base.OnMouseUp(mevent);
        _pressing = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        pevent.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        pevent.Graphics.Clear(Parent?.BackColor ?? Color.Black);

        var rect = ClientRectangle;
        rect.Inflate(-1, -1);

        float radius = 8f;

        Color baseColor = Primary
            ? ColorTranslator.FromHtml("#5865f2") // Discord primary blue
            : (Danger ? ColorTranslator.FromHtml("#ed4245") : ColorTranslator.FromHtml("#2f3136")); // Discord red for delete

        Color hoverColor = Primary
            ? ColorTranslator.FromHtml("#4752c4") // Darker blue on hover
            : (Danger ? ColorTranslator.FromHtml("#c03e42") : ColorTranslator.FromHtml("#404064")); // Darker red on hover

        Color back = Blend(baseColor, hoverColor, _hoverProgress);
        if (!Enabled)
            back = ColorTranslator.FromHtml("#2A2A3A");

        float scale = _hovering ? 1.03f : 1f;
        if (_pressing)
            scale = 0.98f;

        int w = (int)(rect.Width * scale);
        int h = (int)(rect.Height * scale);
        int x = rect.X + (rect.Width - w) / 2;
        int y = rect.Y + (rect.Height - h) / 2;

        var buttonRect = new Rectangle(x, y, w, h);

        using (var path = RoundedRect(buttonRect, radius))
        using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(
                   buttonRect,
                   back,
                   ControlPaint.Light(back, 0.25f),
                   90f))
        {
            pevent.Graphics.FillPath(brush, path);
        }

        if (_hoverProgress > 0.1f && Enabled)
        {
            using var penGlow = new Pen(Color.FromArgb((int)(50 * _hoverProgress), Color.White), 1.5f);
            using var glowPath = RoundedRect(buttonRect, radius + 1f);
            pevent.Graphics.DrawPath(penGlow, glowPath);
        }

        TextRenderer.DrawText(
            pevent.Graphics,
            Text,
            Font,
            buttonRect,
            Enabled ? ForeColor : Color.Gray,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    private static System.Drawing.Drawing2D.GraphicsPath RoundedRect(Rectangle bounds, float radius)
    {
        var path = new System.Drawing.Drawing2D.GraphicsPath();
        float d = radius * 2;
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Color Blend(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t),
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }
}


