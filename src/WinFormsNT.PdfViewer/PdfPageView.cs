// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using PdfEngine;
using PdfEngine.Rendering;

namespace WinFormsNT.PdfViewer;

/// <summary>
/// The pages of a PDF document: hosts a <see cref="PdfViewController"/> (layout, rendering, input), draws its tiles
/// and overlays, and shows scroll bars. <see cref="PdfViewer"/> adds the toolbars and the sidebar around it; the
/// view can also be used alone.
/// </summary>
[ToolboxItem(true)]
public partial class PdfPageView : Control, IPdfViewHost
{
    private readonly VScrollBar _vScroll = new() { Visible = false, TabStop = false };
    private readonly HScrollBar _hScroll = new() { Visible = false, TabStop = false };
    private readonly ToolTip _toolTip = new() { ShowAlways = true };
    private readonly Queue<Action> _pending = new();
    private bool _updatingScrollBars;
    private TextBox? _textEditor;
    private PdfTextInputRequest? _textRequest;
    private TextBox? _keyboardProxy;
    private string _proxyText = string.Empty;
    private bool _proxyResetting;
    private DateTime _lastClickTime;
    private Point _lastClickPoint;
    private int _clickCount;

    public PdfPageView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        DoubleBuffered = true;
        TabStop = true;
        Controller = new PdfViewController(this) { UnitsPerInch = 96, DeviceScale = 1 };
        BackColor = ChromePainter.ToColor(Controller.Theme.Canvas);
        Controller.Theme.Changed += (s, e) =>
        {
            BackColor = ChromePainter.ToColor(Controller.Theme.Canvas);
            UpdateNavigator();
            Invalidate();
        };
        Controller.CurrentPageChanged += (s, e) => UpdateNavigator();
        Controller.DocumentChanged += (s, e) => UpdateNavigator();
        Controller.Strings.Changed += (s, e) => UpdateNavigator();
        _pageBox.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                PageEntered?.Invoke(this, _pageBox.Text);
                e.Handled = e.SuppressKeyPress = true;
                Focus();
                UpdateNavigator();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.Handled = e.SuppressKeyPress = true;
                Focus();
                UpdateNavigator();
            }
        };
        _pageBox.LostFocus += (s, e) => UpdateNavigator();
        _pageBox.GotFocus += (s, e) => BeginInvoke(_pageBox.SelectAll);
        Controls.Add(_pageBox);
        Controller.ScrollChanged += (s, e) => UpdateScrollBars();
        Controller.CursorChanged += (s, e) => Cursor = ToCursor(Controller.Cursor);
        Controller.HoverAnnotationChanged += (s, e) => UpdateToolTip();
        Controller.TextInputRequested += (s, e) => OnTextInputRequested(e);
        Controller.TextFieldFocusChanged += (s, e) => OnTextFieldFocusChanged(e);
        _vScroll.Scroll += (s, e) => OnScrollBar();
        _hScroll.Scroll += (s, e) => OnScrollBar();
        _vScroll.ValueChanged += (s, e) => OnScrollBar();
        _hScroll.ValueChanged += (s, e) => OnScrollBar();
        Controls.Add(_vScroll);
        Controls.Add(_hScroll);
    }

    /// <summary>The view controller: zoom, layout, navigation, tools, selection, search, editing.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PdfViewController Controller { get; }

    /// <summary>The document shown (not disposed by the view).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PdfDocument? Document
    {
        get => Controller.Document;
        set => Controller.Document = value;
    }

    /// <summary>Shows scroll bars (default: when a mouse is present; touch devices scroll with the finger).</summary>
    [DefaultValue(null)]
    public bool? ShowScrollBars { get; set; }

    private bool UseScrollBars => ShowScrollBars ?? SystemInformation.MousePresent;

    private static PdfPointerKind PointerKind => SystemInformation.MousePresent ? PdfPointerKind.Mouse : PdfPointerKind.Touch;

    // ---- IPdfViewHost ----

    void IPdfViewHost.Post(Action action)
    {
        if (IsDisposed)
            return;
        if (IsHandleCreated)
        {
            try
            {
                BeginInvoke(action);
                return;
            }
            catch (InvalidOperationException)
            {
            }
        }
        lock (_pending)
            _pending.Enqueue(action);
    }

    bool IPdfViewHost.CheckAccess() => !InvokeRequired;

    void IPdfViewHost.Invalidate() => Invalidate();

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Controller.UnitsPerInch = DeviceDpi;
        lock (_pending)
        {
            while (_pending.TryDequeue(out Action? action))
                BeginInvoke(action);
        }
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        Controller.UnitsPerInch = DeviceDpi;
        Invalidate();
    }

    // ---- layout and scroll bars ----

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        LayoutScrollBars();
    }

    private void LayoutScrollBars()
    {
        int vw = SystemInformation.VerticalScrollBarWidth, hh = SystemInformation.HorizontalScrollBarHeight;
        Size client = ClientSize;
        bool v = false, h = false;
        if (UseScrollBars)
        {
            // Twice: a vertical bar narrows the view, which may need a horizontal one.
            for (int i = 0; i < 2; i++)
            {
                Controller.ViewportSize = new ViewSize(Math.Max(1, client.Width - (v ? vw : 0)), Math.Max(1, client.Height - (h ? hh : 0)));
                v = Controller.ExtentHeight > Controller.ViewportSize.Height + 0.5;
                h = Controller.ExtentWidth > Controller.ViewportSize.Width + 0.5;
            }
        }
        Controller.ViewportSize = new ViewSize(Math.Max(1, client.Width - (v ? vw : 0)), Math.Max(1, client.Height - (h ? hh : 0)));
        _vScroll.SetBounds(client.Width - vw, 0, vw, Math.Max(0, client.Height - (h ? hh : 0)));
        _hScroll.SetBounds(0, client.Height - hh, Math.Max(0, client.Width - (v ? vw : 0)), hh);
        _vScroll.Visible = v;
        _hScroll.Visible = h;
        UpdateScrollBars();
        UpdateNavigator();
    }

    private void UpdateScrollBars()
    {
        if (_updatingScrollBars)
            return;
        _updatingScrollBars = true;
        try
        {
            bool needV = UseScrollBars && Controller.ExtentHeight > Controller.ViewportSize.Height + 0.5;
            bool needH = UseScrollBars && Controller.ExtentWidth > Controller.ViewportSize.Width + 0.5;
            if (needV != _vScroll.Visible || needH != _hScroll.Visible)
            {
                _updatingScrollBars = false;
                PerformLayout();
                return;
            }
            Set(_vScroll, Controller.ExtentHeight, Controller.ViewportSize.Height, Controller.ScrollY);
            Set(_hScroll, Controller.ExtentWidth, Controller.ViewportSize.Width, Controller.ScrollX);
        }
        finally
        {
            _updatingScrollBars = false;
        }

        static void Set(ScrollBar bar, double extent, double viewport, double value)
        {
            int max = Math.Max(0, (int)Math.Ceiling(extent));
            int large = Math.Max(1, (int)viewport);
            bar.Minimum = 0;
            bar.Maximum = Math.Max(max - 1, 0);
            bar.LargeChange = Math.Min(large, Math.Max(1, max));
            bar.SmallChange = Math.Max(1, large / 20);
            bar.Value = Math.Clamp((int)Math.Round(value), 0, Math.Max(0, max - bar.LargeChange));
        }
    }

    private void OnScrollBar()
    {
        if (_updatingScrollBars)
            return;
        _updatingScrollBars = true;
        try
        {
            Controller.SetScroll(_hScroll.Visible ? _hScroll.Value : Controller.ScrollX, _vScroll.Visible ? _vScroll.Value : Controller.ScrollY);
        }
        finally
        {
            _updatingScrollBars = false;
        }
        PositionTextEditor();
    }

    // ---- painting ----

    /// <summary>The color of the page shadows (default: the theme's).</summary>
    public Color? PageShadowColor { get; set; }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        // Tiles at the screen's pixels (Android, iOS and high-DPI screens draw logical units scaled).
        Controller.DeviceScale = RenderScale.Of(this);
        IReadOnlyList<PdfPaintPage> pages = Controller.GetPaintPages();
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        using var shadow = new SolidBrush(PageShadowColor ?? ChromePainter.ToColor(Controller.Theme.PageShadow));
        foreach (PdfPaintPage page in pages)
        {
            Rectangle bounds = ToRectangle(page.Bounds);
            g.FillRectangle(shadow, bounds.X + 1, bounds.Y + 2, bounds.Width + 1, bounds.Height + 1);
            g.FillRectangle(Brushes.White, bounds);
            if (page.Preview is PdfTile preview && (!page.IsComplete || page.Tiles.Count == 0))
                g.DrawImage(GetImage(preview), bounds);
            foreach ((PdfTile tile, ViewRect tileBounds) in page.Tiles)
            {
                // Exact (fractional) edges: at a scale above 1 a tile covers its device pixels one to one, and neighbors
                // share their edges (no seams). Rounded to logical units, tiles would be resampled (blurred).
                var r = new RectangleF((float)tileBounds.X, (float)tileBounds.Y, (float)tileBounds.Width, (float)tileBounds.Height);
                g.DrawImage(GetImage(tile), r, new RectangleF(0, 0, tile.Width, tile.Height), GraphicsUnit.Pixel);
            }
        }
        g.PixelOffsetMode = PixelOffsetMode.Default;
        DrawOverlays(g);
        if (_vScroll.Visible && _hScroll.Visible)
            g.FillRectangle(SystemBrushes.Control, _vScroll.Left, _hScroll.Top, _vScroll.Width, _hScroll.Height);
        DrawNavigator(g);
        base.OnPaint(e);
    }

    private void DrawOverlays(Graphics g)
    {
        SmoothingMode smoothing = g.SmoothingMode;
        foreach (PdfOverlay overlay in Controller.GetOverlays())
        {
            Color color = Color.FromArgb(overlay.Color.A, overlay.Color.R, overlay.Color.G, overlay.Color.B);
            switch (overlay.Kind)
            {
                case PdfOverlayKind.Fill:
                    using (var brush = new SolidBrush(color))
                        g.FillRectangle(brush, ToRectangle(overlay.Rect));
                    break;
                case PdfOverlayKind.Stroke:
                    using (var pen = new Pen(color, (float)overlay.Width))
                    {
                        if (overlay.Dashed)
                            pen.DashStyle = DashStyle.Dash;
                        Rectangle r = ToRectangle(overlay.Rect);
                        g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
                    }
                    break;
                case PdfOverlayKind.Polyline when overlay.Points is { Count: > 1 } points:
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var pen = new Pen(color, (float)Math.Max(1, overlay.Width)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        g.DrawLines(pen, points.Select(p => new PointF((float)p.X, (float)p.Y)).ToArray());
                    g.SmoothingMode = smoothing;
                    break;
            }
        }
    }

    private static Rectangle ToRectangle(ViewRect r)
    {
        int left = (int)Math.Round(r.Left), top = (int)Math.Round(r.Top);
        return Rectangle.FromLTRB(left, top, (int)Math.Round(r.Right), (int)Math.Round(r.Bottom));
    }

    /// <summary>The System.Drawing image of a tile (made once, kept with the tile and disposed with it).</summary>
    internal static Bitmap GetImage(PdfTile tile) => tile.GetHostImage(ToBitmap);

    internal static Bitmap ToBitmap(PdfBitmap pixels)
    {
        var bitmap = new Bitmap(pixels.Width, pixels.Height, PixelFormat.Format32bppArgb);
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, pixels.Width, pixels.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < pixels.Height; y++)
                Marshal.Copy(pixels.Pixels, y * pixels.Stride, data.Scan0 + y * data.Stride, pixels.Width * 4);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
        return bitmap;
    }

    // ---- input ----

    private static PdfKeyModifiers Modifiers
    {
        get
        {
            Keys keys = ModifierKeys;
            return (keys.HasFlag(Keys.Shift) ? PdfKeyModifiers.Shift : 0)
                | (keys.HasFlag(Keys.Control) ? PdfKeyModifiers.Control : 0)
                | (keys.HasFlag(Keys.Alt) ? PdfKeyModifiers.Alt : 0)
                | (OperatingSystem.IsMacOS() && keys.HasFlag(Keys.LWin) ? PdfKeyModifiers.Meta : 0);
        }
    }

    private static PdfPointerButton ToButton(MouseButtons b) =>
        b == MouseButtons.Right ? PdfPointerButton.Right : b == MouseButtons.Middle ? PdfPointerButton.Middle : PdfPointerButton.Left;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (NavigatorDown(e.Location))
            return;
        if (!Focused && _textEditor == null)
            Focus();
        CommitTextEditor();
        // Click counting (double click: a word, triple click: a line).
        DateTime now = DateTime.UtcNow;
        Size drag = SystemInformation.DoubleClickSize;
        if ((now - _lastClickTime).TotalMilliseconds <= SystemInformation.DoubleClickTime
            && Math.Abs(e.X - _lastClickPoint.X) <= drag.Width && Math.Abs(e.Y - _lastClickPoint.Y) <= drag.Height)
            _clickCount++;
        else
            _clickCount = 1;
        _lastClickTime = now;
        _lastClickPoint = e.Location;
        if (e.Button == MouseButtons.Left)
            Capture = true;
        Controller.PointerDown(new ViewPoint(e.X, e.Y), ToButton(e.Button), Modifiers, Math.Min(_clickCount, 3), PointerKind);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (NavigatorMove(e.Location, e.Button != MouseButtons.None))
            return;
        Controller.PointerMove(new ViewPoint(e.X, e.Y), Modifiers, e.Button.HasFlag(MouseButtons.Left), PointerKind);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        Capture = false;
        if (NavigatorUp(e.Location))
            return;
        Controller.PointerUp(new ViewPoint(e.X, e.Y), ToButton(e.Button), Modifiers, PointerKind);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        Controller.PointerLeave();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        PdfKeyModifiers modifiers = Modifiers;
        if (e.Delta % 120 != 0 && !modifiers.HasFlag(PdfKeyModifiers.Control))
        {
            // Touch panning arrives as wheel deltas of one unit per pixel.
            Controller.ScrollBy(0, -e.Delta);
        }
        else
        {
            // Pinch gestures arrive as Ctrl+wheel (a notch per factor of 1.2).
            Controller.Wheel(new ViewPoint(e.X, e.Y), 0, e.Delta / 120.0, modifiers);
        }
        if (e is HandledMouseEventArgs handled)
            handled.Handled = true;
        PositionTextEditor();
    }

    protected override bool IsInputKey(Keys keyData)
    {
        Keys key = keyData & Keys.KeyCode;
        if (key is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End
            or Keys.Escape or Keys.Space or Keys.Delete or Keys.Back or Keys.Enter)
            return true;
        if (key == Keys.Tab && Controller.IsFormFieldFocused)
            return true;
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
            return;
        bool ctrl = e.Control || (OperatingSystem.IsMacOS() && (ModifierKeys & Keys.LWin) != 0);
        if (ctrl && e.KeyCode == Keys.C)
        {
            CopyToClipboard();
            e.Handled = e.SuppressKeyPress = true;
            return;
        }
        if (ctrl && e.KeyCode == Keys.X && Controller.IsFormFieldFocused)
        {
            string text = Controller.Cut();
            if (text.Length > 0)
                Clipboard.SetText(text);
            e.Handled = e.SuppressKeyPress = true;
            return;
        }
        if (ctrl && e.KeyCode == Keys.V && Controller.IsFormFieldFocused)
        {
            if (Clipboard.ContainsText())
                Controller.Paste(Clipboard.GetText());
            e.Handled = e.SuppressKeyPress = true;
            return;
        }
        if (Controller.KeyDown((int)e.KeyCode, Modifiers))
        {
            e.Handled = true;
            // Characters still come (KeyPress) for form fields.
            e.SuppressKeyPress = !Controller.IsFormFieldFocused;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (Controller.KeyUp((int)e.KeyCode, Modifiers))
            e.Handled = true;
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (!e.Handled && Controller.Char(e.KeyChar, Modifiers))
            e.Handled = true;
    }

    /// <summary>Copies the selected text (or the selection of the focused form field) to the clipboard.</summary>
    public void CopyToClipboard()
    {
        string text = Controller.Copy();
        if (text.Length > 0)
            Clipboard.SetText(text);
    }

    private static Cursor ToCursor(PdfCursor cursor) => cursor switch
    {
        PdfCursor.IBeam => Cursors.IBeam,
        PdfCursor.Hand or PdfCursor.Grab => Cursors.Hand,
        PdfCursor.Grabbing => Cursors.SizeAll,
        PdfCursor.Cross => Cursors.Cross,
        PdfCursor.SizeNWSE => Cursors.SizeNWSE,
        PdfCursor.SizeNESW => Cursors.SizeNESW,
        _ => Cursors.Default,
    };

    private void UpdateToolTip()
    {
        PdfAnnotation? a = Controller.HoverAnnotation;
        if (a == null)
        {
            _toolTip.SetToolTip(this, null);
            return;
        }
        string title = string.IsNullOrEmpty(a.Author) ? a.TypeName : $"{a.Author} ({a.TypeName})";
        _toolTip.SetToolTip(this, title + Environment.NewLine + a.Contents);
    }

    // ---- text typed on the page ----

    private void OnTextInputRequested(PdfTextInputRequest request)
    {
        if (request.Kind != PdfTextInputKind.PageText)
            return; // Notes are asked for by the PdfViewer (a dialog); a view used alone handles TextInputRequested.
        CancelTextEditor();
        _textRequest = request;
        float size = (float)Math.Max(6, request.FontSize * 72 / Math.Max(1, DeviceDpi));
        _textEditor = new TextBox
        {
            Multiline = true,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Helvetica", size, GraphicsUnit.Point),
            ForeColor = ToColor(Controller.TextColor),
            AcceptsReturn = true,
        };
        _textEditor.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Escape)
            {
                CancelTextEditor();
                e.Handled = e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Enter && e.Control)
            {
                CommitTextEditor();
                e.Handled = e.SuppressKeyPress = true;
            }
        };
        _textEditor.TextChanged += (s, e) => PositionTextEditor();
        _textEditor.Leave += (s, e) => BeginInvoke(CommitTextEditor);
        Controls.Add(_textEditor);
        PositionTextEditor();
        _textEditor.BringToFront();
        _textEditor.Focus();
    }

    private void PositionTextEditor()
    {
        if (_textEditor == null || _textRequest == null)
            return;
        ViewPoint p = Controller.PageToView(_textRequest.PageIndex, _textRequest.Point);
        int lines = Math.Max(1, _textEditor.Lines.Length);
        int lineHeight = _textEditor.Font.Height;
        int width = Math.Max((int)_textRequest.Bounds.Width, TextRenderer.MeasureText(_textEditor.Text + "MM", _textEditor.Font).Width);
        _textEditor.SetBounds((int)p.X - 3, (int)p.Y - 3, width, lines * lineHeight + 8);
    }

    private void CommitTextEditor()
    {
        if (_textEditor == null || _textRequest == null)
            return;
        string text = _textEditor.Text;
        PdfTextInputRequest request = _textRequest;
        RemoveTextEditor();
        Controller.CompleteTextInput(request, text);
    }

    private void CancelTextEditor()
    {
        if (_textRequest is PdfTextInputRequest request)
        {
            RemoveTextEditor();
            Controller.CompleteTextInput(request, null);
        }
    }

    private void RemoveTextEditor()
    {
        TextBox? editor = _textEditor;
        _textEditor = null;
        _textRequest = null;
        if (editor != null)
        {
            Controls.Remove(editor);
            editor.Dispose();
            Focus();
        }
    }

    private static Color ToColor(PdfColor c) => Color.FromArgb(c.A, c.R, c.G, c.B);

    // ---- on-screen keyboard for form fields (touch devices) ----

    private void OnTextFieldFocusChanged(PdfTextFieldFocusEventArgs e)
    {
        if (SystemInformation.MousePresent)
            return;
        // Touch platforms show their keyboard for a focused TextBox: a hidden one forwards what is typed to the field.
        if (e.Focused)
        {
            if (_keyboardProxy == null)
            {
                _keyboardProxy = new TextBox { Bounds = new Rectangle(0, 0, 1, 1), BorderStyle = BorderStyle.None, TabStop = false };
                // The keyboard edits the proxy's text in place (composing words, autocorrect, suggestions): the proxy
                // keeps it while the field has the focus, and only the differences go to the field. Clearing the proxy
                // after each change made the keyboard's later edits land nowhere: characters were lost.
                _keyboardProxy.TextChanged += (s, a) =>
                {
                    if (_proxyResetting)
                        return;
                    string now = _keyboardProxy.Text;
                    int common = 0;
                    while (common < now.Length && common < _proxyText.Length && now[common] == _proxyText[common])
                        common++;
                    for (int i = common; i < _proxyText.Length; i++)
                        Controller.Char('\b', PdfKeyModifiers.None);
                    if (now.Length > common)
                        Controller.InputText(now.Substring(common));
                    _proxyText = now;
                };
                _keyboardProxy.KeyDown += (s, a) =>
                {
                    // Backspace with nothing typed through the proxy deletes text the field had: PDFium takes it as
                    // a character. Other editing keys go to the field as keys.
                    if (a.KeyCode == Keys.Back && _keyboardProxy.Text.Length == 0)
                    {
                        Controller.Char('\b', Modifiers);
                        a.Handled = a.SuppressKeyPress = true;
                    }
                    else if (a.KeyCode is Keys.Delete or Keys.Left or Keys.Right or Keys.Home or Keys.End or Keys.Tab or Keys.Escape)
                    {
                        Controller.KeyDown((int)a.KeyCode, Modifiers);
                        a.Handled = a.SuppressKeyPress = true;
                    }
                    else if (a.KeyCode == Keys.Enter)
                    {
                        Controller.Char('\r', Modifiers);
                        a.Handled = a.SuppressKeyPress = true;
                    }
                };
                Controls.Add(_keyboardProxy);
            }
            // A new field: the proxy starts empty.
            _proxyResetting = true;
            _keyboardProxy.Text = string.Empty;
            _proxyResetting = false;
            _proxyText = string.Empty;
            _keyboardProxy.Focus();
        }
        else if (_keyboardProxy?.Focused == true)
        {
            Focus();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Controller.Dispose();
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }
}
