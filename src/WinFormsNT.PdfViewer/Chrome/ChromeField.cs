// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using PdfEngine;

namespace WinFormsNT.PdfViewer;

/// <summary>A themed text field: a rounded box with an icon, a borderless text box and optional buttons on the right.</summary>
internal sealed class ChromeField : Control
{
    private readonly PdfViewController _controller;
    private readonly PdfIcon _icon;

    public ChromeField(PdfViewController controller, PdfIcon icon)
    {
        _controller = controller;
        _icon = icon;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TextBox = new TextBox { BorderStyle = BorderStyle.None };
        Buttons = new ChromeBar(controller, 32) { BottomLine = false, SidePadding = 0, CenterOnBar = false };
        Buttons.BackgroundColor = () => controller.Theme.Background;
        Controls.Add(TextBox);
        Controls.Add(Buttons);
        TextBox.GotFocus += (_, _) => Invalidate();
        TextBox.LostFocus += (_, _) => Invalidate();
        controller.Theme.Changed += (_, _) => ApplyTheme();
        ApplyTheme();
    }

    public TextBox TextBox { get; }

    /// <summary>Buttons inside the field, on the right (their right zone).</summary>
    public ChromeBar Buttons { get; }

    private int S(int logical) => (int)Math.Round(logical * DeviceDpi / 96.0);

    private void ApplyTheme()
    {
        PdfViewerTheme t = _controller.Theme;
        TextBox.BackColor = ChromePainter.ToColor(t.Background);
        TextBox.ForeColor = ChromePainter.ToColor(t.Foreground);
        Invalidate();
        Buttons.Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        Buttons.Relayout();
        int buttons = Buttons.Items.Where(i => i.Visible).Sum(i => i.MeasureWidth(Buttons) + S(4));
        Buttons.SetBounds(ClientSize.Width - buttons - S(4), S(2), buttons, ClientSize.Height - S(4));
        int left = S(34);
        int th = TextBox.PreferredHeight;
        TextBox.SetBounds(left, (ClientSize.Height - th) / 2, Math.Max(10, Buttons.Left - left - S(4)), th);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        PdfViewerTheme t = _controller.Theme;
        Graphics g = e.Graphics;
        Color parent = ChromePainter.ToColor(t.Background);
        g.Clear(parent);
        var r = new RectangleF(0.5f, 0.5f, ClientSize.Width - 1, ClientSize.Height - 1);
        ChromePainter.FillRounded(g, ChromePainter.ToColor(t.Background), r, S(8));
        bool focused = TextBox.Focused;
        ChromePainter.StrokeRounded(g, ChromePainter.ToColor(focused ? t.Accent : t.Line), r, S(8), focused ? Math.Max(1.5f, S(1) * 1.5f) : 1);
        float s = S(18);
        ChromePainter.DrawIcon(g, _controller.Icons[_icon], new RectangleF(S(10), (ClientSize.Height - s) / 2, s, s), ChromePainter.ToColor(t.Muted));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        TextBox.Focus();
    }
}
