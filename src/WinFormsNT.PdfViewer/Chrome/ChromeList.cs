// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using PdfEngine;

namespace WinFormsNT.PdfViewer;

/// <summary>A row of a <see cref="ChromeList"/>: measures and draws itself.</summary>
internal abstract class ChromeListItem
{
    public int Top { get; set; }
    public int Height { get; set; }
    public virtual bool Selectable => true;

    public abstract int Measure(ChromeList list, Graphics g, int width);

    public abstract void Paint(ChromeList list, Graphics g, Rectangle bounds, bool hover, bool selected);

    /// <summary>A click inside the row (bounds in list coordinates); true when the row handled it (a link in it).</summary>
    public virtual bool Click(ChromeList list, Point p, Rectangle bounds) => false;
}

/// <summary>
/// A themed, owner-drawn list of rows of any height (search results, comments, attachments, the outline): only the
/// visible rows are drawn.
/// </summary>
internal sealed class ChromeList : Control
{
    private readonly VScrollBar _scroll = new() { Dock = DockStyle.Right, Visible = false, TabStop = false };
    private readonly List<ChromeListItem> _items = new();
    private int _hover = -1, _selected = -1;
    private int _total;
    private string _empty = string.Empty;

    public ChromeList(PdfViewController controller)
    {
        Controller = controller;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Controls.Add(_scroll);
        _scroll.ValueChanged += (_, _) => Invalidate();
        controller.Theme.Changed += (_, _) => Invalidate();
    }

    public PdfViewController Controller { get; }

    public PdfViewerTheme Theme => Controller.Theme;

    public IReadOnlyList<ChromeListItem> Items => _items;

    /// <summary>The text shown when the list is empty.</summary>
    public string EmptyText
    {
        get => _empty;
        set
        {
            _empty = value;
            Invalidate();
        }
    }

    public ChromeListItem? SelectedItem => _selected >= 0 && _selected < _items.Count ? _items[_selected] : null;

    /// <summary>A row was clicked (or chosen with Enter).</summary>
    public event EventHandler<ChromeListItem>? ItemClicked;

    /// <summary>A row was double-clicked.</summary>
    public event EventHandler<ChromeListItem>? ItemDoubleClicked;

    /// <summary>A row was right-clicked (after it was selected): show a menu.</summary>
    public event EventHandler<(ChromeListItem Item, Point Location)>? ItemContextMenu;

    public int Scale(int logical) => (int)Math.Round(logical * DeviceDpi / 96.0);

    public void SetItems(IEnumerable<ChromeListItem> items, bool keepScroll = false)
    {
        int scroll = _scroll.Value;
        _items.Clear();
        _items.AddRange(items);
        _hover = -1;
        _selected = -1;
        Measure();
        if (!keepScroll)
            _scroll.Value = 0;
        else if (_scroll.Visible)
            _scroll.Value = Math.Clamp(scroll, 0, MaxScroll);
        Invalidate();
    }

    public void Select(ChromeListItem? item, bool ensureVisible = true)
    {
        SetSelected(item == null ? -1 : _items.IndexOf(item));
        if (ensureVisible && _selected >= 0)
            EnsureVisible(_items[_selected]);
        Invalidate();
    }

    public void EnsureVisible(ChromeListItem item)
    {
        if (!_scroll.Visible)
            return;
        if (item.Top < _scroll.Value)
            _scroll.Value = Math.Max(0, item.Top - Scale(4));
        else if (item.Top + item.Height > _scroll.Value + ClientSize.Height)
            _scroll.Value = Math.Min(MaxScroll, item.Top + item.Height - ClientSize.Height + Scale(4));
    }

    /// <summary>Selects a row; the rows are measured again (a selected row may show more, as actions).</summary>
    private void SetSelected(int index)
    {
        if (index == _selected)
            return;
        _selected = index;
        Measure();
        Invalidate();
    }

    private int MaxScroll => Math.Max(0, _total - ClientSize.Height);

    /// <summary>Measures the rows again (after a resize or a change of their content).</summary>
    public void Measure()
    {
        if (!IsHandleCreated && Width == 0)
            return;
        using Graphics g = CreateGraphics();
        int pad = Scale(8);
        for (int pass = 0; pass < 2; pass++)
        {
            int width = ClientSize.Width - (_scroll.Visible ? _scroll.Width : 0) - 2 * pad;
            int y = pad;
            foreach (ChromeListItem item in _items)
            {
                item.Top = y;
                item.Height = item.Measure(this, g, Math.Max(10, width));
                y += item.Height;
            }
            _total = y + pad;
            bool visible = _total > ClientSize.Height;
            if (visible == _scroll.Visible)
                break;
            _scroll.Visible = visible;
        }
        if (_scroll.Visible)
        {
            _scroll.Maximum = _total;
            _scroll.LargeChange = Math.Max(1, ClientSize.Height);
            _scroll.SmallChange = Scale(24);
            _scroll.Value = Math.Clamp(_scroll.Value, 0, MaxScroll);
        }
        else
        {
            _scroll.Value = 0;
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Measure();
        Invalidate();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        Measure();
    }

    private Rectangle BoundsOf(ChromeListItem item)
    {
        int pad = Scale(8);
        int width = ClientSize.Width - (_scroll.Visible ? _scroll.Width : 0) - 2 * pad;
        return new Rectangle(pad, item.Top - _scroll.Value, width, item.Height);
    }

    private int IndexAt(Point p)
    {
        int y = p.Y + _scroll.Value;
        for (int i = 0; i < _items.Count; i++)
        {
            if (y >= _items[i].Top && y < _items[i].Top + _items[i].Height)
                return _items[i].Selectable ? i : -1;
        }
        return -1;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(ChromePainter.ToColor(Theme.Background));
        if (_items.Count == 0)
        {
            if (_empty.Length > 0)
            {
                using Font font = new(Font.FontFamily, 9.4f);
                TextRenderer.DrawText(g, _empty, font, new Rectangle(0, Scale(24), ClientSize.Width, Scale(24)), ChromePainter.ToColor(Theme.Muted),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            return;
        }
        for (int i = 0; i < _items.Count; i++)
        {
            ChromeListItem item = _items[i];
            Rectangle r = BoundsOf(item);
            if (r.Bottom < 0)
                continue;
            if (r.Top > ClientSize.Height)
                break;
            item.Paint(this, g, r, i == _hover, i == _selected);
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

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        int index = IndexAt(e.Location);
        if (index < 0)
            return;
        SetSelected(index);
        if (e.Button == MouseButtons.Right)
            ItemContextMenu?.Invoke(this, (_items[index], e.Location));
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        int index = IndexAt(e.Location);
        if (index >= 0 && e.Button == MouseButtons.Left && !_items[index].Click(this, e.Location, BoundsOf(_items[index])))
            ItemClicked?.Invoke(this, _items[index]);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        int index = IndexAt(e.Location);
        if (index >= 0 && e.Button == MouseButtons.Left)
            ItemDoubleClicked?.Invoke(this, _items[index]);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!_scroll.Visible)
            return;
        int step = e.Delta % 120 == 0 ? e.Delta / 120 * Scale(48) : e.Delta;
        _scroll.Value = Math.Clamp(_scroll.Value - step, 0, MaxScroll);
        if (e is HandledMouseEventArgs h)
            h.Handled = true;
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int step = e.KeyCode == Keys.Down ? 1 : e.KeyCode == Keys.Up ? -1 : 0;
        if (step != 0)
        {
            for (int i = _selected + step; i >= 0 && i < _items.Count; i += step)
            {
                if (_items[i].Selectable)
                {
                    SetSelected(i);
                    EnsureVisible(_items[i]);
                    ItemClicked?.Invoke(this, _items[i]);
                    Invalidate();
                    break;
                }
            }
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Enter && SelectedItem is { } item)
        {
            ItemDoubleClicked?.Invoke(this, item);
            e.Handled = true;
        }
    }

    // ---- shared drawing ----

    public Font TextFont(float size = 9.4f, FontStyle style = FontStyle.Regular) => new(Font.FontFamily, size, style, GraphicsUnit.Point);

    /// <summary>The height of wrapped text in a width (at most some lines).</summary>
    public int TextHeight(Graphics g, string text, Font font, int width, int maxLines)
    {
        if (text.Length == 0)
            return 0;
        Size size = TextRenderer.MeasureText(g, text, font, new Size(width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
        return Math.Min(size.Height, font.Height * maxLines);
    }

    public void DrawWrapped(Graphics g, string text, Font font, Color color, Rectangle r) =>
        TextRenderer.DrawText(g, text, font, r, color, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl | TextFormatFlags.EndEllipsis);

    public void DrawLine(Graphics g, string text, Font font, Color color, Rectangle r, TextFormatFlags align = TextFormatFlags.Left) =>
        TextRenderer.DrawText(g, text, font, r, color, align | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

    /// <summary>The background of a card row (hover, selected).</summary>
    public void PaintRowBack(Graphics g, Rectangle r, bool hover, bool selected)
    {
        if (selected)
            ChromePainter.FillRounded(g, ChromePainter.ToColor(Theme.AccentSoft), r, Scale(8));
        else if (hover)
            ChromePainter.FillRounded(g, ChromePainter.ToColor(Theme.Hover), r, Scale(8));
    }
}

/// <summary>A section header of a list (a page).</summary>
internal sealed class ChromeListHeader : ChromeListItem
{
    public ChromeListHeader(string text, string? count = null)
    {
        Text = text;
        Count = count;
    }

    public string Text { get; }
    public string? Count { get; }
    public override bool Selectable => false;

    public override int Measure(ChromeList list, Graphics g, int width) => list.Scale(30);

    public override void Paint(ChromeList list, Graphics g, Rectangle bounds, bool hover, bool selected)
    {
        using Font font = list.TextFont(8.6f, FontStyle.Bold);
        var r = new Rectangle(bounds.X + list.Scale(6), bounds.Y + list.Scale(6), bounds.Width - list.Scale(12), bounds.Height - list.Scale(6));
        list.DrawLine(g, Text.ToUpperInvariant(), font, ChromePainter.ToColor(list.Theme.Muted), r);
        if (Count != null)
            list.DrawLine(g, Count, font, ChromePainter.ToColor(list.Theme.Muted), r, TextFormatFlags.Right);
    }
}
