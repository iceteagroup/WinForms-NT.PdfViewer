// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using PdfEngine;

namespace WinFormsNT.PdfViewer;

/// <summary>
/// The zoom control: a fit button (fit width and fit page in turn; its icon shows the active fit, in the accent color
/// while fitting) and a slider (10% to 800% on a log scale, snapping to 100% and the fits; a double click gives 100%;
/// the percentage shows while dragging). No text to translate.
/// </summary>
internal sealed class ChromeZoom : ChromeItem
{
    public const double Min = 0.1, Max = 8;
    private const int FitSize = 32, SliderWidth = 112, Gap = 6;
    private readonly ToolTip _bubble = new() { UseAnimation = false, UseFading = false };
    private bool _dragging, _overFit;

    public ChromeZoom(PdfViewController controller)
    {
        Controller = controller;
    }

    public PdfViewController Controller { get; }

    /// <summary>Shows the slider (narrow screens show the fit button alone).</summary>
    public bool ShowSlider { get; set; } = true;

    public override int MeasureWidth(ChromeBar bar) => bar.Scale(FitSize + (ShowSlider ? Gap + SliderWidth + 4 : 0));

    private Rectangle FitBounds(ChromeBar bar) => new(Bounds.X, Bounds.Y, bar.Scale(FitSize), Bounds.Height);

    private Rectangle TrackBounds(ChromeBar bar)
    {
        int x = Bounds.X + bar.Scale(FitSize + Gap + 8);
        return new Rectangle(x, Bounds.Y + Bounds.Height / 2 - bar.Scale(2), bar.Scale(SliderWidth - 16), bar.Scale(4));
    }

    public static double ToValue(double zoom) => Math.Clamp(Math.Log(zoom / Min) / Math.Log(Max / Min), 0, 1);

    public static double ToZoom(double value) => Min * Math.Pow(Max / Min, Math.Clamp(value, 0, 1));

    private bool IsFitting => Controller.ZoomMode is PdfZoomMode.FitWidth or PdfZoomMode.FitPage;

    /// <summary>The fit button's next mode: fit width, fit page, fit width…; not fitting: fit width.</summary>
    public static PdfZoomMode NextFit(PdfZoomMode mode) => mode == PdfZoomMode.FitWidth ? PdfZoomMode.FitPage : PdfZoomMode.FitWidth;

    public string FitToolTip => Controller.Strings[NextFit(Controller.ZoomMode) == PdfZoomMode.FitPage ? "Zoom.FitPage" : "Zoom.FitWidth"];

    public override void Paint(Graphics g, ChromeBar bar, bool hover, bool pressed)
    {
        PdfViewerTheme t = bar.Theme;
        bool enabled = Enabled && Controller.PageCount > 0;
        // Fit button.
        Rectangle fit = FitBounds(bar);
        fit = new Rectangle(fit.X, Bounds.Y + (Bounds.Height - bar.Scale(32)) / 2, fit.Width, bar.Scale(32));
        PaintButtonBack(g, bar, fit, hover && _overFit && enabled, pressed && _overFit, IsFitting && enabled);
        PdfIcon icon = Controller.ZoomMode == PdfZoomMode.FitPage ? PdfIcon.FitPage : PdfIcon.FitWidth;
        float s = bar.ScaleF(20);
        Color iconColor = !enabled ? Color.FromArgb(110, C(t.Muted)) : IsFitting ? C(t.Accent) : C(t.Foreground);
        ChromePainter.DrawIcon(g, Controller.Icons[icon], new RectangleF(fit.X + (fit.Width - s) / 2, fit.Y + (fit.Height - s) / 2, s, s), iconColor);
        if (!ShowSlider)
            return;

        // Slider: the track, the filled part, the snap points, the thumb.
        Rectangle track = TrackBounds(bar);
        ChromePainter.FillRounded(g, C(t.Line), track, track.Height / 2f);
        double value = enabled ? ToValue(Controller.Zoom) : ToValue(1);
        int thumbX = track.X + (int)Math.Round(value * track.Width);
        if (enabled)
            ChromePainter.FillRounded(g, C(t.Accent), new Rectangle(track.X, track.Y, Math.Max(track.Height, thumbX - track.X), track.Height), track.Height / 2f);
        using (var dot = new SolidBrush(Color.FromArgb(160, C(t.Muted))))
        {
            float d = bar.ScaleF(2);
            double hundred = ToValue(1);
            float hx = track.X + (float)(hundred * track.Width);
            g.FillEllipse(dot, hx - d / 2, track.Bottom + bar.ScaleF(4), d, d);
        }
        float r = bar.ScaleF(_dragging || (hover && !_overFit) ? 8 : 7);
        var thumb = new RectangleF(thumbX - r, track.Y + track.Height / 2f - r, 2 * r, 2 * r);
        ChromePainter.DrawShadow(g, thumb, r, Color.FromArgb(t.IsDark ? 90 : 40, 0, 0, 0));
        ChromePainter.FillRounded(g, enabled ? C(t.Background) : C(t.Hover), thumb, r);
        ChromePainter.StrokeRounded(g, enabled ? C(t.Accent) : C(t.Line), new RectangleF(thumb.X + 1, thumb.Y + 1, thumb.Width - 2, thumb.Height - 2), r - 1, bar.ScaleF(2));
    }

    private void UpdateToolTip(ChromeBar bar, Point p)
    {
        _overFit = FitBounds(bar).Contains(p);
        ToolTip = _overFit ? FitToolTip : Controller.Strings["Zoom"] + $" ({Controller.Zoom * 100:0}%)";
    }

    public override void OnMouseDown(ChromeBar bar, Point p, int clicks)
    {
        UpdateToolTip(bar, p);
        if (_overFit || !ShowSlider || Controller.PageCount == 0)
            return;
        if (clicks >= 2)
        {
            Controller.SetZoom(1, null);
            _dragging = false;
            return;
        }
        _dragging = true;
        Drag(bar, p);
    }

    public override void OnMouseMove(ChromeBar bar, Point p)
    {
        if (_dragging)
            Drag(bar, p);
        else
        {
            bool over = _overFit;
            UpdateToolTip(bar, p);
            if (over != _overFit)
                bar.Invalidate();
        }
    }

    public override void OnMouseUp(ChromeBar bar, Point p)
    {
        if (_dragging)
        {
            _dragging = false;
            _bubble.Hide(bar);
            bar.Invalidate();
        }
    }

    public override void OnClick(ChromeBar bar, Point p)
    {
        if (!FitBounds(bar).Contains(p) || Controller.PageCount == 0)
            return;
        Controller.ZoomMode = NextFit(Controller.ZoomMode);
        UpdateToolTip(bar, p);
    }

    /// <summary>The zoom for a slider position: snapped to 100%, fit width or fit page when near.</summary>
    internal (double Zoom, PdfZoomMode Mode) Snap(double value)
    {
        double zoom = ToZoom(value);
        foreach ((double z, PdfZoomMode mode) in new[] { (1.0, PdfZoomMode.Custom), (Controller.GetFitZoom(PdfZoomMode.FitWidth), PdfZoomMode.FitWidth), (Controller.GetFitZoom(PdfZoomMode.FitPage), PdfZoomMode.FitPage) })
        {
            if (Math.Abs(ToValue(z) - value) < 0.025)
                return (z, mode);
        }
        return (zoom, PdfZoomMode.Custom);
    }

    private void Drag(ChromeBar bar, Point p)
    {
        Rectangle track = TrackBounds(bar);
        double value = (p.X - track.X) / (double)Math.Max(1, track.Width);
        (double zoom, PdfZoomMode mode) = Snap(value);
        if (mode != PdfZoomMode.Custom)
            Controller.ZoomMode = mode;
        else
            Controller.SetZoom(zoom, null);
        int thumbX = track.X + (int)Math.Round(ToValue(Controller.Zoom) * track.Width);
        string text = string.Format(CultureInfo.CurrentCulture, "{0:0}%", Controller.Zoom * 100);
        _bubble.Show(text, bar, thumbX - bar.Scale(16), Bounds.Bottom + bar.Scale(6));
        bar.Invalidate();
    }

    public void Dispose() => _bubble.Dispose();
}
