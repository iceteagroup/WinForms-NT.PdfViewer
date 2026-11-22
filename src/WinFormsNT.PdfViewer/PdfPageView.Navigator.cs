// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using PdfEngine;

namespace WinFormsNT.PdfViewer;

// The floating page navigator: a card at the bottom of the pages with previous, the page box, "/ N" and next.
public partial class PdfPageView
{
    private readonly TextBox _pageBox = new() { BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Center, Visible = false, TabStop = false };
    private bool _showNavigator = true;
    private int _navHover, _navPressed;
    private bool _navCaptured;

    /// <summary>Shows the floating page navigator (previous, page box, next) at the bottom of the pages. Default true.</summary>
    [DefaultValue(true)]
    public bool ShowPageNavigator
    {
        get => _showNavigator;
        set
        {
            if (_showNavigator == value)
                return;
            _showNavigator = value;
            UpdateNavigator();
            Invalidate();
        }
    }

    /// <summary>A page label or number was typed in the navigator's page box (the viewer goes there).</summary>
    public event EventHandler<string>? PageEntered;

    /// <summary>The text of the navigator's page box (the current page's label).</summary>
    internal TextBox PageBox => _pageBox;

    private int L(int logical) => (int)Math.Round(logical * DeviceDpi / 96.0);

    private string OfText => string.Format(Controller.Strings["Page.Of"], Controller.PageCount);

    private string CurrentLabel => Controller.Document is { } doc && Controller.PageCount > 0 ? doc.GetPage(Controller.CurrentPageIndex).Label : string.Empty;

    private Font NavigatorFont => Font;

    /// <summary>The navigator's card (empty when hidden).</summary>
    internal Rectangle NavigatorBounds
    {
        get
        {
            if (!_showNavigator || Controller.PageCount == 0)
                return Rectangle.Empty;
            int box = BoxWidth;
            int of = TextRenderer.MeasureText(OfText, NavigatorFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
            int w = L(6) + L(32) + L(6) + box + L(8) + of + L(6) + L(32) + L(6);
            int h = L(44);
            int vw = _vScroll.Visible ? _vScroll.Width : 0, hh = _hScroll.Visible ? _hScroll.Height : 0;
            int areaW = ClientSize.Width - vw;
            return new Rectangle((areaW - w) / 2, ClientSize.Height - hh - L(16) - h, w, h);
        }
    }

    private int BoxWidth
    {
        get
        {
            int text = TextRenderer.MeasureText(string.IsNullOrEmpty(CurrentLabel) ? "000" : CurrentLabel, NavigatorFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
            return Math.Max(L(44), text + L(16));
        }
    }

    internal Rectangle PrevBounds => NavigatorBounds is { IsEmpty: false } r ? new Rectangle(r.X + L(6), r.Y + L(6), L(32), L(32)) : Rectangle.Empty;

    internal Rectangle NextBounds => NavigatorBounds is { IsEmpty: false } r ? new Rectangle(r.Right - L(38), r.Y + L(6), L(32), L(32)) : Rectangle.Empty;

    internal Rectangle BoxBounds => NavigatorBounds is { IsEmpty: false } r ? new Rectangle(r.X + L(44), r.Y + L(8), BoxWidth, L(28)) : Rectangle.Empty;

    private void UpdateNavigator()
    {
        if (IsDisposed)
            return;
        Rectangle box = BoxBounds;
        bool visible = !box.IsEmpty;
        if (visible)
        {
            PdfViewerTheme t = Controller.Theme;
            _pageBox.BackColor = ChromePainter.ToColor(t.Hover);
            _pageBox.ForeColor = ChromePainter.ToColor(t.Foreground);
            _pageBox.Font = NavigatorFont;
            if (!_pageBox.Focused)
                _pageBox.Text = CurrentLabel;
            int th = _pageBox.PreferredHeight;
            _pageBox.SetBounds(box.X + L(4), box.Y + (box.Height - th) / 2, box.Width - L(8), th);
        }
        if (_pageBox.Visible != visible)
            _pageBox.Visible = visible;
        Invalidate(Rectangle.Inflate(NavigatorBounds, L(12), L(12)));
    }

    private void DrawNavigator(Graphics g)
    {
        Rectangle r = NavigatorBounds;
        if (r.IsEmpty)
            return;
        PdfViewerTheme t = Controller.Theme;
        float radius = L(12);
        ChromePainter.DrawShadow(g, r, radius, Color.FromArgb(t.IsDark ? 120 : 50, 0, 0, 0));
        ChromePainter.FillRounded(g, ChromePainter.ToColor(t.Background), r, radius);
        ChromePainter.StrokeRounded(g, ChromePainter.ToColor(t.Line), new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), radius);
        DrawNavButton(g, PrevBounds, PdfIcon.Previous, 1, Controller.CurrentPageIndex > 0);
        DrawNavButton(g, NextBounds, PdfIcon.Next, 2, Controller.CurrentPageIndex < Controller.PageCount - 1);
        Rectangle box = BoxBounds;
        ChromePainter.FillRounded(g, ChromePainter.ToColor(t.Hover), box, L(6));
        if (_pageBox.Focused)
            ChromePainter.StrokeRounded(g, ChromePainter.ToColor(t.Accent), new RectangleF(box.X + 0.5f, box.Y + 0.5f, box.Width - 1, box.Height - 1), L(6), Math.Max(1, L(1)));
        var of = new Rectangle(box.Right + L(8), r.Y, NextBounds.X - L(6) - box.Right - L(8), r.Height);
        TextRenderer.DrawText(g, OfText, NavigatorFont, of, ChromePainter.ToColor(t.Muted), TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }

    private void DrawNavButton(Graphics g, Rectangle r, PdfIcon icon, int id, bool enabled)
    {
        PdfViewerTheme t = Controller.Theme;
        if (enabled && (_navHover == id || _navPressed == id))
            ChromePainter.FillRounded(g, ChromePainter.ToColor(_navPressed == id ? t.Line : t.Hover), r, L(6));
        float s = L(20);
        Color color = enabled ? ChromePainter.ToColor(t.Foreground) : Color.FromArgb(110, ChromePainter.ToColor(t.Muted));
        ChromePainter.DrawIcon(g, Controller.Icons[icon], new RectangleF(r.X + (r.Width - s) / 2, r.Y + (r.Height - s) / 2, s, s), color);
    }

    private int NavigatorHit(Point p) =>
        PrevBounds.Contains(p) ? 1 : NextBounds.Contains(p) ? 2 : NavigatorBounds.Contains(p) ? 3 : 0;

    private bool NavigatorDown(Point p)
    {
        int hit = NavigatorHit(p);
        if (hit == 0)
            return false;
        _navCaptured = true;
        _navPressed = hit;
        if (hit == 3 && _pageBox.Visible)
            _pageBox.Focus();
        Invalidate(NavigatorBounds);
        return true;
    }

    private bool NavigatorMove(Point p, bool buttonDown)
    {
        int hit = NavigatorHit(p);
        if (hit != _navHover)
        {
            _navHover = hit;
            Invalidate(NavigatorBounds);
        }
        if (_navCaptured)
            return true;
        if (hit != 0 && !buttonDown)
        {
            // Over the card: no page cursor or hover.
            Cursor = Cursors.Default;
            Controller.PointerLeave();
            return true;
        }
        if (hit == 0 && Cursor == Cursors.Default)
            Cursor = ToCursor(Controller.Cursor);
        return false;
    }

    private bool NavigatorUp(Point p)
    {
        if (!_navCaptured)
            return false;
        _navCaptured = false;
        int pressed = _navPressed;
        _navPressed = 0;
        int hit = NavigatorHit(p);
        if (hit == pressed)
        {
            if (hit == 1)
                Controller.PreviousPage();
            else if (hit == 2)
                Controller.NextPage();
        }
        Invalidate(NavigatorBounds);
        return true;
    }
}
