// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using PdfEngine;

namespace WinFormsNT.PdfViewer;

/// <summary>Draws the viewer's chrome: icons from <see cref="PdfIconData"/>, rounded shapes, theme colors.</summary>
internal static class ChromePainter
{
    public static Color ToColor(PdfColor c) => Color.FromArgb(c.A, c.R, c.G, c.B);

    public static PdfColor ToPdfColor(Color c) => PdfColor.FromArgb(c.A, c.R, c.G, c.B);

    /// <summary>Mixes two colors (amount of b: 0 to 1).</summary>
    public static Color Mix(Color a, Color b, double amount) => Color.FromArgb(
        (int)(a.A + (b.A - a.A) * amount), (int)(a.R + (b.R - a.R) * amount), (int)(a.G + (b.G - a.G) * amount), (int)(a.B + (b.B - a.B) * amount));

    /// <summary>The path of an icon layer, scaled from the 24-unit grid into <paramref name="bounds"/>.</summary>
    public static GraphicsPath ToPath(PdfIconLayer layer, RectangleF bounds)
    {
        float s = bounds.Width / (float)PdfIconData.GridSize;
        PointF P(double x, double y) => new(bounds.X + (float)x * s, bounds.Y + (float)y * s);
        var path = new GraphicsPath(FillMode.Winding);
        PointF current = default;
        bool open = false;
        foreach (PdfIconSegment seg in layer.Segments)
        {
            switch (seg.Kind)
            {
                case PdfIconSegmentKind.Move:
                    path.StartFigure();
                    current = P(seg.X3, seg.Y3);
                    open = false;
                    break;
                case PdfIconSegmentKind.Line:
                {
                    PointF to = P(seg.X3, seg.Y3);
                    // A zero-length line is a dot (".01" segments): draw it as a tiny line so the round cap shows.
                    if (Math.Abs(to.X - current.X) < 0.01f && Math.Abs(to.Y - current.Y) < 0.01f)
                        to = new PointF(to.X + 0.01f * s, to.Y);
                    path.AddLine(current, to);
                    current = to;
                    open = true;
                    break;
                }
                case PdfIconSegmentKind.Cubic:
                {
                    PointF to = P(seg.X3, seg.Y3);
                    path.AddBezier(current, P(seg.X1, seg.Y1), P(seg.X2, seg.Y2), to);
                    current = to;
                    open = true;
                    break;
                }
                case PdfIconSegmentKind.Close:
                    if (open)
                        path.CloseFigure();
                    current = P(seg.X3, seg.Y3);
                    open = false;
                    break;
            }
        }
        return path;
    }

    /// <summary>Draws an icon in a square (the color for the layers without their own).</summary>
    public static void DrawIcon(Graphics g, PdfIconData icon, RectangleF bounds, Color color)
    {
        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = bounds.Width / (float)PdfIconData.GridSize;
        foreach (PdfIconLayer layer in icon.Layers)
        {
            Color c = layer.Color is PdfColor own ? ToColor(own) : color;
            if (!layer.Color.HasValue && color.A < 255)
                c = color;
            using GraphicsPath path = ToPath(layer, bounds);
            if (layer.Paint == PdfIconPaint.Fill)
            {
                using var brush = new SolidBrush(c);
                g.FillPath(brush, path);
            }
            else
            {
                using var pen = new Pen(c, (float)layer.StrokeWidth * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                g.DrawPath(pen, path);
            }
        }
        g.SmoothingMode = smoothing;
    }

    /// <summary>An icon as a bitmap (menu items), at the screen's scale.</summary>
    public static Bitmap IconBitmap(PdfIconData icon, int size, Color color, float deviceScale)
    {
        int px = Math.Max(1, (int)Math.Round(size * Math.Max(1, deviceScale)));
        var bitmap = new Bitmap(px, px, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);
        DrawIcon(g, icon, new RectangleF(0, 0, px, px), color);
        return bitmap;
    }

    public static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0.5f)
        {
            path.AddRectangle(r);
            return path;
        }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRounded(Graphics g, Color color, RectangleF r, float radius)
    {
        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using GraphicsPath path = RoundedRect(r, radius);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
        g.SmoothingMode = smoothing;
    }

    public static void StrokeRounded(Graphics g, Color color, RectangleF r, float radius, float width = 1)
    {
        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using GraphicsPath path = RoundedRect(r, radius);
        using var pen = new Pen(color, width);
        g.DrawPath(pen, path);
        g.SmoothingMode = smoothing;
    }

    /// <summary>A soft shadow under a floating card.</summary>
    public static void DrawShadow(Graphics g, RectangleF r, float radius, Color shadow)
    {
        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = 6; i >= 1; i--)
        {
            RectangleF s = new(r.X - i + 0.5f, r.Y - i + 2.5f, r.Width + 2 * i - 1, r.Height + 2 * i - 1);
            using GraphicsPath path = RoundedRect(s, radius + i);
            using var brush = new SolidBrush(Color.FromArgb(Math.Max(1, shadow.A / (i * 3)), shadow));
            g.FillPath(brush, path);
        }
        g.SmoothingMode = smoothing;
    }
}

/// <summary>Menus in the viewer's theme: flat, rounded hover, the theme's colors.</summary>
internal sealed class ChromeMenuRenderer : ToolStripRenderer
{
    private readonly Func<PdfViewerTheme> _theme;

    public ChromeMenuRenderer(Func<PdfViewerTheme> theme) => _theme = theme;

    private PdfViewerTheme T => _theme();

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using var brush = new SolidBrush(ChromePainter.ToColor(T.Background));
        e.Graphics.FillRectangle(brush, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(ChromePainter.ToColor(T.Line));
        Rectangle r = e.AffectedBounds;
        e.Graphics.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
    }

    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
    {
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled)
            return;
        Rectangle r = new(3, 1, e.Item.Width - 6, e.Item.Height - 2);
        ChromePainter.FillRounded(e.Graphics, ChromePainter.ToColor(T.Hover), r, 5);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        using var pen = new Pen(ChromePainter.ToColor(T.Line));
        int y = e.Item.Height / 2;
        e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = ChromePainter.ToColor(e.Item.Enabled ? T.Foreground : T.Muted);
        if (e.Item is ToolStripMenuItem && e.TextFormat.HasFlag(TextFormatFlags.Right))
            e.TextColor = ChromePainter.ToColor(T.Muted); // shortcut keys
        base.OnRenderItemText(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        Rectangle r = e.ImageRectangle;
        ChromePainter.FillRounded(e.Graphics, ChromePainter.ToColor(T.AccentSoft), new RectangleF(r.X - 2, r.Y - 2, r.Width + 4, r.Height + 4), 4);
        ChromePainter.DrawIcon(e.Graphics, PdfIconSet.Default(PdfIcon.Apply), r, ChromePainter.ToColor(T.Accent));
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = ChromePainter.ToColor(T.Muted);
        base.OnRenderArrow(e);
    }
}
