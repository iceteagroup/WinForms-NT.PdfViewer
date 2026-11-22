// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using PdfEngine;
using PdfEngine.Rendering;

namespace WinFormsNT.PdfViewer;

/// <summary>
/// The page thumbnails: a virtual list (only the visible thumbnails are drawn and rendered), the current page
/// highlighted; a click shows the page.
/// </summary>
public sealed class PdfThumbnailList : Control
{
    private readonly PdfViewController _controller;
    private readonly VScrollBar _scroll = new() { Dock = DockStyle.Right, Visible = false, TabStop = false };
    private int _hover = -1;

    public PdfThumbnailList(PdfViewController controller)
    {
        _controller = controller;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = ChromePainter.ToColor(controller.Theme.Background);
        controller.Theme.Changed += (s, e) =>
        {
            BackColor = ChromePainter.ToColor(controller.Theme.Background);
            Invalidate();
        };
        Controls.Add(_scroll);
        _scroll.ValueChanged += (s, e) => Invalidate();
        controller.DocumentChanged += (s, e) =>
        {
            _scroll.Value = 0;
            UpdateScrollBar();
            Invalidate();
        };
        controller.ThumbnailRendered += (s, page) => Invalidate();
        controller.CurrentPageChanged += (s, e) =>
        {
            EnsureVisible(controller.CurrentPageIndex);
            Invalidate();
        };
        controller.RotationChanged += (s, e) => Invalidate();
    }

    /// <summary>The longest side of a thumbnail (pixels at 96 DPI).</summary>
    public int ThumbnailSize { get; set; } = 120;

    private int Scaled(int value) => value * DeviceDpi / 96;
    private int ItemHeight => Scaled(ThumbnailSize + 34);
    private int Count => _controller.PageCount;

    private void UpdateScrollBar()
    {
        int total = Count * ItemHeight + Scaled(8);
        bool visible = total > ClientSize.Height;
        _scroll.Visible = visible;
        if (visible)
        {
            _scroll.Maximum = total;
            _scroll.LargeChange = Math.Max(1, ClientSize.Height);
            _scroll.SmallChange = ItemHeight / 3;
            _scroll.Value = Math.Clamp(_scroll.Value, 0, Math.Max(0, total - ClientSize.Height));
        }
        else
        {
            _scroll.Value = 0;
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateScrollBar();
    }

    private void EnsureVisible(int index)
    {
        if (!_scroll.Visible)
            return;
        int top = index * ItemHeight, bottom = top + ItemHeight;
        if (top < _scroll.Value)
            _scroll.Value = top;
        else if (bottom > _scroll.Value + ClientSize.Height)
            _scroll.Value = Math.Min(_scroll.Maximum - _scroll.LargeChange + 1, bottom - ClientSize.Height);
    }

    private int IndexAt(Point p)
    {
        int index = (p.Y + (_scroll.Visible ? _scroll.Value : 0) - Scaled(4)) / ItemHeight;
        return index >= 0 && index < Count ? index : -1;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        if (Count == 0)
            return;
        int width = ClientSize.Width - (_scroll.Visible ? _scroll.Width : 0);
        int offset = _scroll.Visible ? _scroll.Value : 0;
        int first = Math.Max(0, (offset - Scaled(4)) / ItemHeight), last = Math.Min(Count - 1, (offset + ClientSize.Height) / ItemHeight);
        int box = Scaled(ThumbnailSize);
        int current = _controller.CurrentPageIndex;
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        using var font = new Font(Font.FontFamily, 8.5f);
        PdfViewerTheme theme = _controller.Theme;
        Color selected = ChromePainter.ToColor(theme.AccentSoft), hoverColor = ChromePainter.ToColor(theme.Hover);
        using var selectedBorder = new Pen(ChromePainter.ToColor(theme.Accent), Scaled(2));
        using var pageShadow = new SolidBrush(ChromePainter.ToColor(theme.PageShadow));
        for (int i = first; i <= last; i++)
        {
            int y = Scaled(4) + i * ItemHeight - offset;
            var item = new Rectangle(Scaled(4), y, width - Scaled(8), ItemHeight - Scaled(4));
            if (i == current)
                ChromePainter.FillRounded(g, selected, item, Scaled(8));
            else if (i == _hover)
                ChromePainter.FillRounded(g, hoverColor, item, Scaled(8));
            PdfSize size = _controller.Document!.GetPageSize(i);
            bool swap = (_controller.Rotation / 90 & 1) == 1;
            double pw = swap ? size.Height : size.Width, ph = swap ? size.Width : size.Height;
            double scale = box / Math.Max(pw, ph);
            int w = (int)(pw * scale), h = (int)(ph * scale);
            var page = new Rectangle(item.X + (item.Width - w) / 2, y + Scaled(6) + (box - h) / 2, w, h);
            g.FillRectangle(pageShadow, page.X, page.Y + 1, page.Width + 1, page.Height + 1);
            g.FillRectangle(Brushes.White, page);
            PdfTile? tile = _controller.GetThumbnail(i, (int)(box * Math.Max(1, DeviceDpi / 96.0) * RenderScale.Of(this)));
            if (tile != null)
                g.DrawImage(PdfPageView.GetImage(tile), page);
            if (i == current)
                g.DrawRectangle(selectedBorder, page.X - Scaled(2), page.Y - Scaled(2), page.Width + Scaled(4), page.Height + Scaled(4));
            string label = _controller.Document.GetPage(i).Label;
            TextRenderer.DrawText(g, label, font, new Rectangle(item.X, y + Scaled(10) + box, item.Width, Scaled(18)),
                ChromePainter.ToColor(i == current ? theme.Accent : theme.Muted),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int index = IndexAt(e.Location);
        if (index != _hover)
        {
            _hover = index;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = -1;
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        int index = IndexAt(e.Location);
        if (index >= 0)
            _controller.GoToPage(index);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!_scroll.Visible)
            return;
        int step = e.Delta % 120 == 0 ? e.Delta / 120 * ItemHeight / 2 : e.Delta;
        _scroll.Value = Math.Clamp(_scroll.Value - step, 0, Math.Max(0, _scroll.Maximum - _scroll.LargeChange + 1));
        if (e is HandledMouseEventArgs h)
            h.Handled = true;
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int page = _controller.CurrentPageIndex;
        int target = e.KeyCode switch
        {
            Keys.Up or Keys.PageUp => page - 1,
            Keys.Down or Keys.PageDown => page + 1,
            Keys.Home => 0,
            Keys.End => Count - 1,
            _ => -1,
        };
        if (target >= 0 && target < Count)
        {
            _controller.GoToPage(target);
            e.Handled = true;
        }
    }
}
