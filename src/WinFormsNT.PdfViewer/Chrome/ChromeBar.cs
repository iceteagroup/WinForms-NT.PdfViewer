// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using PdfEngine;

namespace WinFormsNT.PdfViewer;

/// <summary>Where an item of a <see cref="ChromeBar"/> goes.</summary>
internal enum ChromeZone { Left, Center, Right }

/// <summary>
/// A bar of the viewer's chrome (the main bar, a tool row, a panel header): items in three zones, drawn in the
/// viewer's theme. The centre zone is centred on the bar when it fits, after the left zone otherwise, and scrolls
/// sideways (wheel or drag) when the bar is too narrow.
/// </summary>
internal sealed class ChromeBar : Control
{
    private readonly List<(ChromeItem Item, ChromeZone Zone)> _items = new();
    private readonly ToolTip _toolTip = new() { ShowAlways = true, InitialDelay = 500 };
    private ChromeItem? _hover, _pressed;
    private int _scroll, _scrollMax;
    private Point _dragStart;
    private int _dragScroll;
    private bool _dragging;

    public ChromeBar(PdfViewController controller, int height)
    {
        Controller = controller;
        LogicalHeight = height;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        Height = Scale(height);
        controller.Theme.Changed += (_, _) => Invalidate();
        controller.Icons.Changed += (_, _) => Invalidate();
    }

    public PdfViewController Controller { get; }

    public PdfViewerTheme Theme => Controller.Theme;

    public int LogicalHeight { get; }

    /// <summary>The background (default: the theme's bar background).</summary>
    public Func<PdfColor>? BackgroundColor { get; set; }

    /// <summary>Draws the bottom hairline.</summary>
    public bool BottomLine { get; set; } = true;

    /// <summary>Draws a top hairline.</summary>
    public bool TopLine { get; set; }

    /// <summary>The horizontal padding at both ends (logical pixels).</summary>
    public int SidePadding { get; set; } = 10;

    /// <summary>Centre the centre zone on the whole bar (false: right after the left zone).</summary>
    public bool CenterOnBar { get; set; } = true;

    public int Scale(int logical) => (int)Math.Round(logical * DeviceDpi / 96.0);

    public float ScaleF(float logical) => logical * DeviceDpi / 96f;

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        Height = Scale(LogicalHeight);
    }

    public void Clear()
    {
        _items.Clear();
        _hover = _pressed = null;
        _scroll = 0;
        PerformLayout();
        Invalidate();
    }

    public T Add<T>(T item, ChromeZone zone) where T : ChromeItem
    {
        item.Bar = this;
        _items.Add((item, zone));
        return item;
    }

    public IEnumerable<ChromeItem> Items => _items.Select(i => i.Item);

    /// <summary>The visible items with their zone.</summary>
    private IEnumerable<(ChromeItem Item, ChromeZone Zone)> VisibleItems => _items.Where(i => i.Item.Visible);

    /// <summary>Recomputes the bounds of the items (after changes of visibility, text or size).</summary>
    public void Relayout()
    {
        int gap = Scale(4), pad = Scale(SidePadding), h = ClientSize.Height;
        int Width(ChromeZone z)
        {
            var items = VisibleItems.Where(i => i.Zone == z).Select(i => i.Item.MeasureWidth(this)).ToList();
            return items.Count == 0 ? 0 : items.Sum() + gap * (items.Count - 1);
        }
        int left = Width(ChromeZone.Left), center = Width(ChromeZone.Center), right = Width(ChromeZone.Right);
        int x = pad;
        Place(ChromeZone.Left, ref x, 0);
        int rx = ClientSize.Width - pad - right;
        Place(ChromeZone.Right, ref rx, 0);
        int leftEnd = pad + left + (left > 0 ? Scale(12) : 0);
        int rightStart = ClientSize.Width - pad - right - (right > 0 ? Scale(12) : 0);
        int cx = CenterOnBar ? (ClientSize.Width - center) / 2 : leftEnd;
        if (cx < leftEnd)
            cx = leftEnd;
        if (cx + center > rightStart)
            cx = Math.Max(leftEnd, rightStart - center);
        int available = rightStart - leftEnd;
        _scrollMax = Math.Max(0, center - available);
        _scroll = Math.Clamp(_scroll, 0, _scrollMax);
        if (_scrollMax > 0)
            cx = leftEnd;
        cx -= _scroll;
        Place(ChromeZone.Center, ref cx, 0);

        void Place(ChromeZone zone, ref int px, int _)
        {
            foreach ((ChromeItem item, ChromeZone z) in VisibleItems)
            {
                if (z != zone)
                    continue;
                int w = item.MeasureWidth(this);
                int ih = item.MeasureHeight(this);
                item.Bounds = new Rectangle(px, (h - ih) / 2, w, ih);
                px += w + gap;
            }
        }
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        Relayout();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        using (var bg = new SolidBrush(ChromePainter.ToColor(BackgroundColor?.Invoke() ?? Theme.Background)))
            g.FillRectangle(bg, ClientRectangle);
        if (BottomLine)
        {
            using var line = new Pen(ChromePainter.ToColor(Theme.Line));
            g.DrawLine(line, 0, ClientSize.Height - 1, ClientSize.Width, ClientSize.Height - 1);
        }
        if (TopLine)
        {
            using var line = new Pen(ChromePainter.ToColor(Theme.Line));
            g.DrawLine(line, 0, 0, ClientSize.Width, 0);
        }
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        foreach ((ChromeItem item, _) in VisibleItems)
        {
            if (item.Bounds.Right < 0 || item.Bounds.Left > ClientSize.Width)
                continue;
            item.Paint(g, this, item == _hover && item.Enabled, item == _pressed);
        }
        if (_scrollMax > 0)
        {
            // Fades at the ends that hide items.
            Color bg = ChromePainter.ToColor(BackgroundColor?.Invoke() ?? Theme.Background);
            int f = Scale(18);
            if (_scroll > 0)
            {
                using var brush = new LinearGradientBrush(new Rectangle(0, 0, f, ClientSize.Height), bg, Color.FromArgb(0, bg), 0f);
                g.FillRectangle(brush, 0, 0, f, ClientSize.Height - 1);
            }
            if (_scroll < _scrollMax)
            {
                using var brush = new LinearGradientBrush(new Rectangle(ClientSize.Width - f, 0, f, ClientSize.Height), Color.FromArgb(0, bg), bg, 0f);
                g.FillRectangle(brush, ClientSize.Width - f, 0, f, ClientSize.Height - 1);
            }
        }
    }

    private ChromeItem? HitTest(Point p) =>
        VisibleItems.Select(i => i.Item).LastOrDefault(i => i.Interactive && i.Bounds.Contains(p));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_pressed != null)
        {
            _pressed.OnMouseMove(this, e.Location);
            return;
        }
        if (_dragging || (e.Button == MouseButtons.Left && _scrollMax > 0 && Math.Abs(e.X - _dragStart.X) > Scale(6) && _hover == null))
        {
            _dragging = true;
            _scroll = Math.Clamp(_dragScroll - (e.X - _dragStart.X), 0, _scrollMax);
            Relayout();
            return;
        }
        ChromeItem? hover = HitTest(e.Location);
        string? before = hover?.ToolTip;
        hover?.OnMouseMove(this, e.Location);
        if (hover != _hover || hover?.ToolTip != before)
        {
            _hover = hover;
            _toolTip.SetToolTip(this, hover?.ToolTip is { Length: > 0 } tip ? tip : null);
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover != null)
        {
            _hover = null;
            _toolTip.SetToolTip(this, null);
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _dragStart = e.Location;
        _dragScroll = _scroll;
        _dragging = false;
        if (e.Button != MouseButtons.Left)
            return;
        ChromeItem? item = HitTest(e.Location);
        _hover = item;
        if (item == null || !item.Enabled)
            return;
        _pressed = item;
        Capture = true;
        item.OnMouseDown(this, e.Location, e.Clicks);
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        Capture = false;
        _dragging = false;
        ChromeItem? pressed = _pressed;
        _pressed = null;
        Invalidate();
        if (pressed == null)
            return;
        pressed.OnMouseUp(this, e.Location);
        if (pressed.Bounds.Contains(e.Location) && pressed.Enabled)
            pressed.OnClick(this, e.Location);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_scrollMax == 0)
            return;
        _scroll = Math.Clamp(_scroll - e.Delta / 2, 0, _scrollMax);
        Relayout();
    }

    /// <summary>Shows a menu under an item.</summary>
    public void ShowMenu(ContextMenuStrip menu, ChromeItem under)
    {
        menu.Renderer = new ChromeMenuRenderer(() => Theme);
        LastMenu = menu;
        _toolTip.SetToolTip(this, null);
        _toolTip.Hide(this);
        menu.Show(this, new Point(under.Bounds.Left, under.Bounds.Bottom + Scale(4)));
    }

    /// <summary>The last menu shown from the bar (tests).</summary>
    internal ContextMenuStrip? LastMenu { get; private set; }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _toolTip.Dispose();
        base.Dispose(disposing);
    }

    // ---- shared drawing ----

    public Font TextFont(float size = 9.75f, FontStyle style = FontStyle.Regular) => new(Font.FontFamily, size, style, GraphicsUnit.Point);

    public int MeasureText(string text, Font font) => TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;

    public void DrawText(Graphics g, string text, Font font, Color color, Rectangle bounds, TextFormatFlags align = TextFormatFlags.HorizontalCenter)
    {
        TextRenderer.DrawText(g, text, font, bounds, color, align | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>An item of a <see cref="ChromeBar"/>.</summary>
internal abstract class ChromeItem
{
    public ChromeBar? Bar { get; set; }
    public Rectangle Bounds { get; set; }
    public bool Visible { get; set; } = true;
    public bool Enabled { get; set; } = true;
    public string ToolTip { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public virtual bool Interactive => true;

    public abstract int MeasureWidth(ChromeBar bar);

    public virtual int MeasureHeight(ChromeBar bar) => bar.Scale(32);

    public abstract void Paint(Graphics g, ChromeBar bar, bool hover, bool pressed);

    public virtual void OnMouseDown(ChromeBar bar, Point p, int clicks) { }

    public virtual void OnMouseMove(ChromeBar bar, Point p) { }

    public virtual void OnMouseUp(ChromeBar bar, Point p) { }

    public virtual void OnClick(ChromeBar bar, Point p) { }

    protected static Color C(PdfColor c) => ChromePainter.ToColor(c);

    /// <summary>The hover and pressed fill of a button-like item.</summary>
    protected static void PaintButtonBack(Graphics g, ChromeBar bar, Rectangle r, bool hover, bool pressed, bool active)
    {
        PdfViewerTheme t = bar.Theme;
        if (active)
        {
            ChromePainter.FillRounded(g, C(t.AccentSoft), r, bar.ScaleF(6));
            ChromePainter.StrokeRounded(g, Color.FromArgb(90, C(t.Accent)), new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), bar.ScaleF(6));
        }
        else if (pressed)
            ChromePainter.FillRounded(g, ChromePainter.Mix(C(t.Hover), C(t.Line), 0.6), r, bar.ScaleF(6));
        else if (hover)
            ChromePainter.FillRounded(g, C(t.Hover), r, bar.ScaleF(6));
    }
}

/// <summary>An icon button (32×32, a 20-pixel icon), optionally checked, optionally with a drop-down part.</summary>
internal sealed class ChromeButton : ChromeItem
{
    public ChromeButton(Func<PdfIconData> icon, string toolTip, Action<ChromeButton>? click = null)
    {
        Icon = icon;
        ToolTip = toolTip;
        Click = click;
    }

    public Func<PdfIconData> Icon { get; set; }
    public Action<ChromeButton>? Click { get; set; }
    public bool Checked { get; set; }

    /// <summary>A drop-down arrow part: its click runs this (the rest of the button runs <see cref="Click"/>).</summary>
    public Action<ChromeButton>? DropDown { get; set; }

    /// <summary>Draws a color bar under the icon (the color of a tool).</summary>
    public Func<Color?>? Underline { get; set; }

    public int Size { get; set; } = 32;

    public override int MeasureWidth(ChromeBar bar) => bar.Scale(Size + (DropDown != null ? 12 : 0));

    public override int MeasureHeight(ChromeBar bar) => bar.Scale(Size);

    private bool OnArrow(ChromeBar bar, Point p) => DropDown != null && p.X >= Bounds.Right - bar.Scale(14);

    public override void Paint(Graphics g, ChromeBar bar, bool hover, bool pressed)
    {
        PaintButtonBack(g, bar, Bounds, hover, pressed, Checked);
        PdfViewerTheme t = bar.Theme;
        Color color = !Enabled ? Color.FromArgb(110, C(t.Muted)) : Checked ? C(t.Accent) : C(t.Foreground);
        float icon = bar.ScaleF(Size >= 30 ? 20 : 18);
        float left = Bounds.X + (bar.Scale(Size) - icon) / 2;
        var r = new RectangleF(left, Bounds.Y + (Bounds.Height - icon) / 2, icon, icon);
        ChromePainter.DrawIcon(g, Icon(), r, color);
        if (DropDown != null)
        {
            float a = bar.ScaleF(9);
            ChromePainter.DrawIcon(g, PdfIconSet.Default(PdfIcon.ChevronDown),
                new RectangleF(Bounds.Right - bar.ScaleF(13), Bounds.Y + (Bounds.Height - a) / 2, a, a), C(t.Muted));
        }
    }

    public override void OnClick(ChromeBar bar, Point p)
    {
        if (OnArrow(bar, p))
            DropDown!(this);
        else
            Click?.Invoke(this);
    }
}

/// <summary>A 1×20 separator between groups.</summary>
internal sealed class ChromeSeparator : ChromeItem
{
    public override bool Interactive => false;

    public override int MeasureWidth(ChromeBar bar) => bar.Scale(9);

    public override int MeasureHeight(ChromeBar bar) => bar.Scale(20);

    public override void Paint(Graphics g, ChromeBar bar, bool hover, bool pressed)
    {
        using var pen = new Pen(C(bar.Theme.Line));
        int x = Bounds.X + Bounds.Width / 2;
        g.DrawLine(pen, x, Bounds.Top, x, Bounds.Bottom);
    }
}

/// <summary>A mode tab: text (or an icon), the active one in the accent color and underlined.</summary>
internal sealed class ChromeTab : ChromeItem
{
    public ChromeTab(string text, Func<PdfIconData>? icon, Action click)
    {
        Text = text;
        Icon = icon;
        Click = click;
    }

    public string Text { get; set; }
    public Func<PdfIconData>? Icon { get; set; }
    public bool ShowIcon { get; set; }
    public Action Click { get; }
    public bool Checked { get; set; }

    public override int MeasureWidth(ChromeBar bar)
    {
        if (ShowIcon && Icon != null)
            return bar.Scale(40);
        using Font font = bar.TextFont(10.1f);
        return bar.MeasureText(Text, font) + bar.Scale(24);
    }

    public override int MeasureHeight(ChromeBar bar) => bar.ClientSize.Height - 1;

    public override void Paint(Graphics g, ChromeBar bar, bool hover, bool pressed)
    {
        PdfViewerTheme t = bar.Theme;
        Color color = Checked ? C(t.Accent) : hover ? C(t.Foreground) : C(t.Muted);
        if (ShowIcon && Icon != null)
        {
            float s = bar.ScaleF(20);
            ChromePainter.DrawIcon(g, Icon(), new RectangleF(Bounds.X + (Bounds.Width - s) / 2, Bounds.Y + (Bounds.Height - s) / 2, s, s), color);
        }
        else
        {
            using Font font = bar.TextFont(10.1f, FontStyle.Regular);
            bar.DrawText(g, Text, font, color, Bounds);
        }
        if (Checked)
        {
            int inset = bar.Scale(10);
            var line = new RectangleF(Bounds.X + inset, Bounds.Bottom - bar.ScaleF(8), Bounds.Width - 2 * inset, bar.ScaleF(2));
            ChromePainter.FillRounded(g, C(t.Accent), line, bar.ScaleF(1));
        }
    }

    public override void OnClick(ChromeBar bar, Point p) => Click();
}

/// <summary>A secondary text (a count, a status).</summary>
internal sealed class ChromeLabel : ChromeItem
{
    public ChromeLabel(string text) => Text = text;

    public string Text { get; set; }
    public bool Strong { get; set; }
    public override bool Interactive => !string.IsNullOrEmpty(ToolTip);

    public override int MeasureWidth(ChromeBar bar)
    {
        using Font font = bar.TextFont(9.4f, Strong ? FontStyle.Bold : FontStyle.Regular);
        return bar.MeasureText(Text, font) + bar.Scale(12);
    }

    public override void Paint(Graphics g, ChromeBar bar, bool hover, bool pressed)
    {
        using Font font = bar.TextFont(9.4f, Strong ? FontStyle.Bold : FontStyle.Regular);
        bar.DrawText(g, Text, font, C(Strong ? bar.Theme.Foreground : bar.Theme.Muted), Bounds);
    }
}

/// <summary>A text button: a bordered one, or the filled (destructive) one.</summary>
internal sealed class ChromeTextButton : ChromeItem
{
    public ChromeTextButton(string text, Action click, bool danger = false, Func<PdfIconData>? icon = null)
    {
        Text = text;
        Click = click;
        Danger = danger;
        Icon = icon;
    }

    public string Text { get; set; }
    public Action Click { get; }
    public bool Danger { get; }
    public Func<PdfIconData>? Icon { get; }
    public bool Checked { get; set; }

    /// <summary>A toggle chip (rounded, accent when checked) instead of a button.</summary>
    public bool Chip { get; set; }

    public override int MeasureWidth(ChromeBar bar)
    {
        using Font font = bar.TextFont(9.4f, Danger ? FontStyle.Bold : FontStyle.Regular);
        return bar.MeasureText(Text, font) + bar.Scale(Chip ? 18 : 24) + (Icon != null ? bar.Scale(20) : 0);
    }

    public override int MeasureHeight(ChromeBar bar) => bar.Scale(Chip ? 26 : 30);

    public override void Paint(Graphics g, ChromeBar bar, bool hover, bool pressed)
    {
        PdfViewerTheme t = bar.Theme;
        var r = new RectangleF(Bounds.X + 0.5f, Bounds.Y + 0.5f, Bounds.Width - 1, Bounds.Height - 1);
        float radius = Chip ? Bounds.Height / 2f : bar.ScaleF(6);
        Color text;
        if (Danger)
        {
            Color fill = !Enabled ? Color.FromArgb(120, C(t.Danger)) : pressed ? ChromePainter.Mix(C(t.Danger), Color.Black, 0.15) : hover ? ChromePainter.Mix(C(t.Danger), Color.Black, 0.08) : C(t.Danger);
            ChromePainter.FillRounded(g, fill, r, radius);
            text = Color.White;
        }
        else if (Chip && Checked)
        {
            ChromePainter.FillRounded(g, C(t.AccentSoft), r, radius);
            ChromePainter.StrokeRounded(g, Color.FromArgb(120, C(t.Accent)), r, radius);
            text = C(t.Accent);
        }
        else
        {
            if (hover || pressed)
                ChromePainter.FillRounded(g, C(t.Hover), r, radius);
            ChromePainter.StrokeRounded(g, C(t.Line), r, radius);
            text = Enabled ? C(Chip ? t.Muted : t.Foreground) : C(t.Muted);
        }
        int x = Bounds.X;
        if (Icon != null)
        {
            float s = bar.ScaleF(16);
            ChromePainter.DrawIcon(g, Icon(), new RectangleF(Bounds.X + bar.ScaleF(10), Bounds.Y + (Bounds.Height - s) / 2, s, s), text);
            x += bar.Scale(18);
        }
        using Font font = bar.TextFont(9.4f, Danger ? FontStyle.Bold : FontStyle.Regular);
        bar.DrawText(g, Text, font, text, new Rectangle(x, Bounds.Y, Bounds.Right - x, Bounds.Height));
    }

    public override void OnClick(ChromeBar bar, Point p) => Click();
}

/// <summary>A color swatch button (the color of the active tool), opening a palette.</summary>
internal sealed class ChromeSwatch : ChromeItem
{
    public ChromeSwatch(Func<Color> color, Action<ChromeSwatch> click, string toolTip)
    {
        Color = color;
        Click = click;
        ToolTip = toolTip;
    }

    public Func<Color> Color { get; }
    public Action<ChromeSwatch> Click { get; }

    public override int MeasureWidth(ChromeBar bar) => bar.Scale(32);

    public override void Paint(Graphics g, ChromeBar bar, bool hover, bool pressed)
    {
        PaintButtonBack(g, bar, Bounds, hover, pressed, false);
        float s = bar.ScaleF(18);
        var r = new RectangleF(Bounds.X + (Bounds.Width - s) / 2, Bounds.Y + (Bounds.Height - s) / 2, s, s);
        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var brush = new SolidBrush(Color()))
            g.FillEllipse(brush, r);
        using (var pen = new Pen(System.Drawing.Color.FromArgb(50, 0, 0, 0)))
            g.DrawEllipse(pen, r);
        g.SmoothingMode = smoothing;
    }

    public override void OnClick(ChromeBar bar, Point p) => Click(this);
}

/// <summary>A value chip ("— 2 pt"): a light pill with a drop-down.</summary>
internal sealed class ChromeChip : ChromeItem
{
    public ChromeChip(Func<string> text, Action<ChromeChip> click, string toolTip, bool line)
    {
        Text = text;
        Click = click;
        ToolTip = toolTip;
        Line = line;
    }

    public Func<string> Text { get; }
    public Action<ChromeChip> Click { get; }
    public bool Line { get; }

    public override int MeasureWidth(ChromeBar bar)
    {
        using Font font = bar.TextFont(9.4f);
        return bar.MeasureText(Text(), font) + bar.Scale(Line ? 40 : 28);
    }

    public override int MeasureHeight(ChromeBar bar) => bar.Scale(28);

    public override void Paint(Graphics g, ChromeBar bar, bool hover, bool pressed)
    {
        PdfViewerTheme t = bar.Theme;
        ChromePainter.FillRounded(g, hover ? ChromePainter.Mix(C(t.Hover), C(t.Line), 0.5) : C(t.Hover), Bounds, bar.ScaleF(6));
        int x = Bounds.X + bar.Scale(8);
        if (Line)
        {
            ChromePainter.FillRounded(g, C(t.Foreground), new RectangleF(x, Bounds.Y + Bounds.Height / 2f - bar.ScaleF(1), bar.ScaleF(16), bar.ScaleF(2)), bar.ScaleF(1));
            x += bar.Scale(22);
        }
        using Font font = bar.TextFont(9.4f);
        bar.DrawText(g, Text(), font, C(t.Foreground), new Rectangle(x, Bounds.Y, Bounds.Right - x - bar.Scale(14), Bounds.Height), TextFormatFlags.Left);
        float a = bar.ScaleF(9);
        ChromePainter.DrawIcon(g, PdfIconSet.Default(PdfIcon.ChevronDown), new RectangleF(Bounds.Right - bar.ScaleF(14), Bounds.Y + (Bounds.Height - a) / 2, a, a), C(t.Muted));
    }

    public override void OnClick(ChromeBar bar, Point p) => Click(this);
}

/// <summary>A drop-down showing a current choice (the mode selector of narrow screens).</summary>
internal sealed class ChromeSelector : ChromeItem
{
    public ChromeSelector(Func<string> text, Action<ChromeSelector> click)
    {
        Text = text;
        Click = click;
    }

    public Func<string> Text { get; }
    public Action<ChromeSelector> Click { get; }

    public override int MeasureWidth(ChromeBar bar)
    {
        using Font font = bar.TextFont(9.75f, FontStyle.Bold);
        return bar.MeasureText(Text(), font) + bar.Scale(36);
    }

    public override void Paint(Graphics g, ChromeBar bar, bool hover, bool pressed)
    {
        PdfViewerTheme t = bar.Theme;
        var r = new RectangleF(Bounds.X + 0.5f, Bounds.Y + 0.5f, Bounds.Width - 1, Bounds.Height - 1);
        if (hover)
            ChromePainter.FillRounded(g, C(t.Hover), r, bar.ScaleF(7));
        ChromePainter.StrokeRounded(g, C(t.Line), r, bar.ScaleF(7));
        using Font font = bar.TextFont(9.75f, FontStyle.Bold);
        bar.DrawText(g, Text(), font, C(t.Foreground), new Rectangle(Bounds.X + bar.Scale(10), Bounds.Y, Bounds.Width - bar.Scale(30), Bounds.Height), TextFormatFlags.Left);
        float a = bar.ScaleF(12);
        ChromePainter.DrawIcon(g, PdfIconSet.Default(PdfIcon.ChevronDown), new RectangleF(Bounds.Right - bar.ScaleF(20), Bounds.Y + (Bounds.Height - a) / 2, a, a), C(t.Muted));
    }

    public override void OnClick(ChromeBar bar, Point p) => Click(this);
}
