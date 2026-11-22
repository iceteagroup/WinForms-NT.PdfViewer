// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using PdfEngine;

namespace WinFormsNT.PdfViewer;

/// <summary>A small dialog asking for a text (a note, a password, a stamp text).</summary>
internal sealed class TextPromptDialog : Form
{
    private readonly TextBox _text;

    public TextPromptDialog(string title, string prompt, string? initial = null, bool multiline = false, bool password = false)
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(380, multiline ? 220 : 130);
        Padding = new Padding(12);
        var label = new Label { Text = prompt, AutoSize = true, Location = new Point(12, 12) };
        _text = new TextBox
        {
            Text = initial ?? string.Empty,
            Multiline = multiline,
            AcceptsReturn = multiline,
            ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
            UseSystemPasswordChar = password,
            Bounds = new Rectangle(12, 36, 356, multiline ? 130 : 24),
            Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top | AnchorStyles.Bottom,
        };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Bounds = new Rectangle(212, ClientSize.Height - 38, 75, 26), Anchor = AnchorStyles.Right | AnchorStyles.Bottom };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(293, ClientSize.Height - 38, 75, 26), Anchor = AnchorStyles.Right | AnchorStyles.Bottom };
        Controls.AddRange([label, _text, ok, cancel]);
        AcceptButton = multiline ? null : ok;
        CancelButton = cancel;
    }

    public string Value => _text.Text;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _text.Focus();
        _text.SelectAll();
    }

    /// <summary>Asks for a text; null when canceled.</summary>
    public static string? Ask(IWin32Window? owner, string title, string prompt, string? initial = null, bool multiline = false, bool password = false)
    {
        using var dialog = new TextPromptDialog(title, prompt, initial, multiline, password);
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.Value : null;
    }
}

/// <summary>Asks for a signature: drawn with the mouse, a pen or a finger, or typed.</summary>
public sealed class SignatureDialog : Form
{
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly SignaturePad _pad = new() { Dock = DockStyle.Fill };
    private readonly TextBox _name = new() { Dock = DockStyle.Top };
    private readonly Label _preview = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, BackColor = Color.White };

    public SignatureDialog()
    {
        Text = "Signature";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(480, 300);

        var draw = new TabPage("Draw") { Padding = new Padding(8) };
        var clear = new Button { Text = "Clear", Dock = DockStyle.Bottom, Height = 28 };
        clear.Click += (s, e) => _pad.Clear();
        var hint = new Label { Text = "Sign in the box with the mouse, a pen or a finger.", Dock = DockStyle.Top, Height = 22 };
        draw.Controls.Add(_pad);
        draw.Controls.Add(clear);
        draw.Controls.Add(hint);

        var type = new TabPage("Type") { Padding = new Padding(8) };
        _preview.Font = new Font(FontFamily.GenericSerif, 28, FontStyle.Italic | FontStyle.Bold);
        _preview.ForeColor = Color.FromArgb(23, 37, 84);
        _name.TextChanged += (s, e) => _preview.Text = _name.Text;
        _name.Text = Environment.UserName;
        type.Controls.Add(_preview);
        type.Controls.Add(_name);
        type.Controls.Add(new Label { Text = "Your name:", Dock = DockStyle.Top, Height = 22 });

        _tabs.TabPages.Add(draw);
        _tabs.TabPages.Add(type);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 40, Padding = new Padding(4) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 80 };
        var ok = new Button { Text = "OK", Width = 80 };
        ok.Click += (s, e) =>
        {
            if (Result != null)
                DialogResult = DialogResult.OK;
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        Controls.Add(_tabs);
        Controls.Add(buttons);
        AcceptButton = ok;
        CancelButton = cancel;
    }

    /// <summary>The signature: the strokes drawn, or the name typed (null when there is neither).</summary>
    public PdfSignature? Result
    {
        get
        {
            if (_tabs.SelectedIndex == 0)
                return _pad.Strokes.Count == 0 ? null : PdfSignature.FromStrokes(_pad.Strokes);
            return string.IsNullOrWhiteSpace(_name.Text) ? null : PdfSignature.FromName(_name.Text);
        }
    }

    /// <summary>Shows the dialog; null when canceled.</summary>
    public static PdfSignature? Ask(IWin32Window? owner)
    {
        using var dialog = new SignatureDialog();
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.Result : null;
    }

    /// <summary>The drawing area.</summary>
    private sealed class SignaturePad : Control
    {
        private readonly List<List<PdfPoint>> _strokes = new();
        private List<PdfPoint>? _current;

        public SignaturePad()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Cursor = Cursors.Cross;
        }

        public IReadOnlyList<IReadOnlyList<PdfPoint>> Strokes => _strokes;

        public void Clear()
        {
            _strokes.Clear();
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Capture = true;
            _current = [new PdfPoint(e.X, e.Y)];
            _strokes.Add(_current);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_current != null)
            {
                _current.Add(new PdfPoint(e.X, e.Y));
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Capture = false;
            _current = null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            using var line = new Pen(Color.Silver) { DashStyle = DashStyle.Dash };
            g.DrawLine(line, 16, Height * 3 / 4, Width - 16, Height * 3 / 4);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(Color.FromArgb(23, 37, 84), 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            foreach (List<PdfPoint> stroke in _strokes)
            {
                if (stroke.Count == 1)
                    g.FillEllipse(Brushes.Black, (float)stroke[0].X - 1.5f, (float)stroke[0].Y - 1.5f, 3, 3);
                else
                    g.DrawLines(pen, stroke.Select(p => new PointF((float)p.X, (float)p.Y)).ToArray());
            }
        }
    }
}

/// <summary>The document properties: title, author, subject, keywords, creator, producer, dates, PDF version, pages, page size, file.</summary>
public sealed class DocumentPropertiesDialog : Form
{
    public DocumentPropertiesDialog(PdfDocument document, PdfViewerStrings strings, int pageIndex = 0)
    {
        Text = strings["Menu.Properties"];
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Font;
        Rows = GetRows(document, strings, pageIndex);
        var table = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Location = new Point(16, 16), AutoSizeMode = AutoSizeMode.GrowAndShrink };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300));
        foreach ((string name, string value) in Rows)
        {
            table.Controls.Add(new Label { Text = name, AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(0, 4, 16, 4) });
            table.Controls.Add(new Label { Text = value.Length == 0 ? "—" : value, AutoSize = true, MaximumSize = new Size(300, 0), Margin = new Padding(0, 4, 0, 4) });
        }
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Size = new Size(75, 26) };
        Controls.Add(table);
        Controls.Add(ok);
        AcceptButton = CancelButton = ok;
        Size preferred = table.PreferredSize;
        ClientSize = new Size(Math.Max(preferred.Width + 32, 360), preferred.Height + 76);
        ok.Location = new Point(ClientSize.Width - 91, ClientSize.Height - 42);
    }

    /// <summary>The names and values shown.</summary>
    public IReadOnlyList<(string Name, string Value)> Rows { get; }

    /// <summary>The properties of a document, with their names.</summary>
    public static IReadOnlyList<(string Name, string Value)> GetRows(PdfDocument document, PdfViewerStrings strings, int pageIndex = 0)
    {
        static string Date(string raw) => ParseDate(raw)?.ToString("g", System.Globalization.CultureInfo.CurrentCulture) ?? raw;
        string size = string.Empty;
        if (document.PageCount > 0)
        {
            PdfSize s = document.GetPageSize(Math.Clamp(pageIndex, 0, document.PageCount - 1));
            size = $"{s.Width / 72 * 25.4:0} × {s.Height / 72 * 25.4:0} mm ({s.Width / 72:0.##} × {s.Height / 72:0.##} in)";
        }
        int version = document.Version;
        return
        [
            (strings.Get("Properties.Title", "Title"), document.GetMetadata("Title")),
            (strings.Get("Properties.Author", "Author"), document.GetMetadata("Author")),
            (strings.Get("Properties.Subject", "Subject"), document.GetMetadata("Subject")),
            (strings.Get("Properties.Keywords", "Keywords"), document.GetMetadata("Keywords")),
            (strings.Get("Properties.Creator", "Creator"), document.GetMetadata("Creator")),
            (strings.Get("Properties.Producer", "Producer"), document.GetMetadata("Producer")),
            (strings.Get("Properties.Created", "Created"), Date(document.GetMetadata("CreationDate"))),
            (strings.Get("Properties.Modified", "Modified"), Date(document.GetMetadata("ModDate"))),
            (strings.Get("Properties.Version", "PDF version"), version > 0 ? $"{version / 10}.{version % 10}" : string.Empty),
            (strings.Get("Properties.Pages", "Pages"), document.PageCount.ToString(System.Globalization.CultureInfo.CurrentCulture)),
            (strings.Get("Properties.PageSize", "Page size"), size),
            (strings.Get("Properties.File", "File"), document.FileName is { Length: > 0 } f ? Path.GetFileName(f) : string.Empty),
        ];
    }

    /// <summary>A PDF date ("D:YYYYMMDDHHmmSS+HH'mm'") in local time.</summary>
    internal static DateTime? ParseDate(string raw)
    {
        string s = raw.StartsWith("D:", StringComparison.Ordinal) ? raw[2..] : raw;
        int Part(int start, int length, int fallback) => s.Length >= start + length && int.TryParse(s.AsSpan(start, length), out int v) ? v : fallback;
        int year = Part(0, 4, 0);
        if (year == 0)
            return null;
        try
        {
            int month = Math.Clamp(Part(4, 2, 1), 1, 12);
            var time = new DateTime(year, month, Math.Clamp(Part(6, 2, 1), 1, DateTime.DaysInMonth(year, month)),
                Math.Clamp(Part(8, 2, 0), 0, 23), Math.Clamp(Part(10, 2, 0), 0, 59), Math.Clamp(Part(12, 2, 0), 0, 59));
            if (s.Length > 14 && s[14] is '+' or '-' or 'Z')
            {
                int sign = s[14] == '-' ? -1 : 1;
                var offset = s[14] == 'Z' ? TimeSpan.Zero : new TimeSpan(Part(15, 2, 0), Part(18, 2, 0), 0);
                return DateTime.SpecifyKind(time - sign * offset, DateTimeKind.Utc).ToLocalTime();
            }
            return time;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
