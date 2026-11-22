// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using PdfEngine;

namespace WinFormsNT.PdfViewer;

/// <summary>
/// The search panel of <see cref="PdfViewer"/>: the search field (previous and next result, "2 of 9"), Match case and
/// Whole words, and the results (page and the text around the hit); a click on a result shows it.
/// </summary>
public sealed class PdfSearchPanel : Control
{
    private readonly PdfViewer _viewer;
    private readonly ChromeBar _header;
    private readonly ChromeLabel _title;
    private readonly ChromeButton _close;
    private readonly ChromeField _field;
    private readonly ChromeLabel _count;
    private readonly ChromeButton _prev, _next;
    private readonly ChromeBar _options;
    private readonly ChromeTextButton _matchCase, _wholeWords;
    private readonly ChromeList _results;
    private readonly System.Windows.Forms.Timer _typing = new() { Interval = 350 };
    private int _shownCount = -1;

    internal PdfSearchPanel(PdfViewer viewer)
    {
        _viewer = viewer;
        PdfViewController c = viewer.Controller;
        PdfViewerStrings s = c.Strings;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

        _header = new ChromeBar(c, 48) { Dock = DockStyle.Top, CenterOnBar = false, SidePadding = 8 };
        _title = _header.Add(new ChromeLabel(s["Search"]) { Strong = true }, ChromeZone.Left);
        _close = _header.Add(new ChromeButton(() => c.Icons[PdfIcon.Close], s["Close"], _ => viewer.RightPanel = PdfRightPanel.None), ChromeZone.Right);

        _field = new ChromeField(c, PdfIcon.Search) { Dock = DockStyle.Fill };
        _field.TextBox.PlaceholderText = s["Search.Placeholder"];
        _count = _field.Buttons.Add(new ChromeLabel(string.Empty), ChromeZone.Right);
        _prev = _field.Buttons.Add(new ChromeButton(() => c.Icons[PdfIcon.Up], s["Search.Previous"] + " (Shift+F3)", _ => Find(false)) { Size = 28 }, ChromeZone.Right);
        _next = _field.Buttons.Add(new ChromeButton(() => c.Icons[PdfIcon.Down], s["Search.Next"] + " (F3)", _ => Find(true)) { Size = 28 }, ChromeZone.Right);
        var fieldHost = new Panel { Dock = DockStyle.Top, Height = Scale(56), Padding = new Padding(Scale(12), Scale(10), Scale(12), Scale(6)) };
        fieldHost.Controls.Add(_field);

        _options = new ChromeBar(c, 40) { Dock = DockStyle.Top, CenterOnBar = false, SidePadding = 12 };
        _matchCase = _options.Add(new ChromeTextButton(s["Search.MatchCase"], () => Toggle(_matchCase!)) { Chip = true }, ChromeZone.Left);
        _wholeWords = _options.Add(new ChromeTextButton(s["Search.WholeWords"], () => Toggle(_wholeWords!)) { Chip = true }, ChromeZone.Left);

        _results = new ChromeList(c) { Dock = DockStyle.Fill };
        _results.ItemClicked += (_, item) =>
        {
            if (item is ResultItem r)
                c.ShowSearchResult(r.Index);
        };

        Controls.Add(_results);
        Controls.Add(_options);
        Controls.Add(fieldHost);
        Controls.Add(_header);

        _field.TextBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                _typing.Stop();
                Find(!e.Shift);
                e.Handled = e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                viewer.RightPanel = PdfRightPanel.None;
                e.Handled = e.SuppressKeyPress = true;
            }
        };
        _field.TextBox.TextChanged += (_, _) =>
        {
            _typing.Stop();
            _typing.Start();
        };
        _typing.Tick += (_, _) =>
        {
            _typing.Stop();
            if (_field.TextBox.Text != c.SearchText)
                viewer.Find(_field.TextBox.Text);
        };
        c.SearchChanged += (_, _) => UpdateResults();
        c.DocumentChanged += (_, _) => UpdateResults();
        c.Strings.Changed += (_, _) => UpdateTexts();
        c.Theme.Changed += (_, _) => ApplyTheme();
        ApplyTheme();
        UpdateResults();
    }

    /// <summary>The search field.</summary>
    public TextBox SearchBox => _field.TextBox;

    /// <summary>Only whole-case matches.</summary>
    public bool MatchCase
    {
        get => _matchCase.Checked;
        set
        {
            _matchCase.Checked = value;
            _options.Invalidate();
            Restart();
        }
    }

    /// <summary>Only whole words.</summary>
    public bool WholeWords
    {
        get => _wholeWords.Checked;
        set
        {
            _wholeWords.Checked = value;
            _options.Invalidate();
            Restart();
        }
    }

    internal ChromeList Results => _results;

    private int Scale(int logical) => (int)Math.Round(logical * DeviceDpi / 96.0);

    private void ApplyTheme()
    {
        PdfViewerTheme t = _viewer.Controller.Theme;
        BackColor = ChromePainter.ToColor(t.Background);
        foreach (Control child in Controls)
            child.BackColor = BackColor;
        Invalidate(true);
    }

    private void UpdateTexts()
    {
        PdfViewerStrings s = _viewer.Controller.Strings;
        _title.Text = s["Search"];
        _close.ToolTip = s["Close"];
        _field.TextBox.PlaceholderText = s["Search.Placeholder"];
        _prev.ToolTip = s["Search.Previous"] + " (Shift+F3)";
        _next.ToolTip = s["Search.Next"] + " (F3)";
        _matchCase.Text = s["Search.MatchCase"];
        _wholeWords.Text = s["Search.WholeWords"];
        _results.EmptyText = EmptyText;
        _header.Relayout();
        _options.Relayout();
        UpdateCount();
    }

    private void Toggle(ChromeTextButton chip)
    {
        chip.Checked = !chip.Checked;
        _options.Invalidate();
        Restart();
    }

    private void Restart()
    {
        if (_field.TextBox.Text.Length > 0)
            _viewer.Controller.Search(_field.TextBox.Text, MatchCase, WholeWords);
    }

    private void Find(bool forward) => _viewer.Find(_field.TextBox.Text, forward);

    /// <summary>Puts the text in the field (without searching).</summary>
    internal void SetText(string text)
    {
        if (_field.TextBox.Text == text)
            return;
        _field.TextBox.Text = text;
        _typing.Stop();
    }

    /// <summary>Focuses the field and selects its text.</summary>
    public void FocusSearchBox()
    {
        _field.TextBox.Focus();
        _field.TextBox.SelectAll();
    }

    private string EmptyText
    {
        get
        {
            PdfViewController c = _viewer.Controller;
            return c.SearchText.Length == 0 ? string.Empty : c.IsSearching ? "…" : c.Strings["Search.None"];
        }
    }

    private void UpdateCount()
    {
        PdfViewController c = _viewer.Controller;
        int count = c.SearchResults.Count;
        _count.Text = count == 0 ? string.Empty
            : string.Format(c.Strings["Search.Count"], Math.Max(0, c.CurrentSearchIndex) + 1, count) + (c.IsSearching ? "+" : string.Empty);
        _prev.Enabled = _next.Enabled = count > 0;
        _field.PerformLayout();
        _field.Buttons.Relayout();
    }

    private void UpdateResults()
    {
        PdfViewController c = _viewer.Controller;
        UpdateCount();
        _results.EmptyText = EmptyText;
        IReadOnlyList<PdfSearchResult> results = c.SearchResults;
        if (results.Count != _shownCount)
        {
            _shownCount = results.Count;
            var items = new List<ChromeListItem>();
            for (int i = 0; i < results.Count; i++)
                items.Add(new ResultItem(c, results[i], i));
            _results.SetItems(items, keepScroll: true);
        }
        if (c.CurrentSearchIndex >= 0 && c.CurrentSearchIndex < _results.Items.Count)
            _results.Select(_results.Items[c.CurrentSearchIndex]);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(ChromePainter.ToColor(_viewer.Controller.Theme.Background));
        using var line = new Pen(ChromePainter.ToColor(_viewer.Controller.Theme.Line));
        e.Graphics.DrawLine(line, 0, 0, 0, ClientSize.Height);
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        // A hairline on the left, between the pages and the panel.
        Padding = new Padding(1, 0, 0, 0);
        base.OnLayout(levent);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _typing.Dispose();
        base.Dispose(disposing);
    }

    /// <summary>A result: its page and the text around it, the hit marked.</summary>
    private sealed class ResultItem : ChromeListItem
    {
        private readonly PdfViewController _controller;
        private readonly PdfSearchResult _result;
        private (string Before, string Hit, string After)? _snippet;

        public ResultItem(PdfViewController controller, PdfSearchResult result, int index)
        {
            _controller = controller;
            _result = result;
            Index = index;
        }

        public int Index { get; }

        private (string Before, string Hit, string After) Snippet => _snippet ??= ReadSnippet();

        private (string, string, string) ReadSnippet()
        {
            try
            {
                PdfPage page = _controller.Document!.GetPage(_result.PageIndex);
                int from = Math.Max(0, _result.Start - 48);
                string before = page.GetText(from, _result.Start - from);
                string hit = page.GetText(_result.Start, _result.Count);
                string after = page.GetText(_result.Start + _result.Count, 96);
                static string Clean(string s) => Regex.Replace(s, @"\s+", " ");
                before = Clean(before);
                after = Clean(after);
                // Whole words at the ends.
                int space = before.IndexOf(' ');
                if (from > 0 && space >= 0 && space < before.Length - 1)
                    before = "…" + before[(space + 1)..];
                return (before, Clean(hit), after);
            }
            catch (Exception e) when (e is PdfException or ObjectDisposedException or NullReferenceException)
            {
                return (string.Empty, _controller.SearchText, string.Empty);
            }
        }

        public override int Measure(ChromeList list, Graphics g, int width)
        {
            using Font font = list.TextFont(9.4f);
            using Font small = list.TextFont(8.4f);
            int lines = SnippetLayout(list, g, width - list.Scale(20), out _);
            return list.Scale(14) + small.Height + list.Scale(4) + lines * font.Height + list.Scale(4);
        }

        private int SnippetLayout(ChromeList list, Graphics g, int width, out List<(string Text, Rectangle Bounds, bool Hit)> words)
        {
            using Font font = list.TextFont(9.4f);
            using Font bold = list.TextFont(9.4f, FontStyle.Bold);
            words = new();
            (string before, string hit, string after) = Snippet;
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            int space = TextRenderer.MeasureText(g, "a a", font, Size.Empty, flags).Width - TextRenderer.MeasureText(g, "aa", font, Size.Empty, flags).Width;
            int x = 0, line = 0, lineHeight = font.Height;
            const int maxLines = 2;
            bool full = false;
            foreach ((string text, bool isHit) in new[] { (before, false), (hit, true), (after, false) })
            {
                foreach (string word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (full)
                        break;
                    int w = TextRenderer.MeasureText(g, word, isHit ? bold : font, Size.Empty, flags).Width;
                    if (x > 0 && x + space + w > width)
                    {
                        if (line + 1 >= maxLines)
                        {
                            full = true;
                            break;
                        }
                        line++;
                        x = 0;
                    }
                    if (x > 0)
                        x += space;
                    words.Add((word, new Rectangle(x, line * lineHeight, Math.Min(w, width), lineHeight), isHit));
                    x += w;
                }
            }
            if (full && words.Count > 0)
            {
                var last = words[^1];
                words[^1] = (last.Text + "…", last.Bounds with { Width = last.Bounds.Width + space * 2 }, last.Hit);
            }
            return line + 1;
        }

        public override void Paint(ChromeList list, Graphics g, Rectangle bounds, bool hover, bool selected)
        {
            PdfViewerTheme t = list.Theme;
            var card = new Rectangle(bounds.X, bounds.Y + list.Scale(2), bounds.Width, bounds.Height - list.Scale(4));
            list.PaintRowBack(g, card, hover, selected);
            using Font font = list.TextFont(9.4f);
            using Font bold = list.TextFont(9.4f, FontStyle.Bold);
            using Font small = list.TextFont(8.4f);
            int x = card.X + list.Scale(10), y = card.Y + list.Scale(6);
            string page = _controller.Document is { } doc && _result.PageIndex < doc.PageCount ? doc.GetPage(_result.PageIndex).Label : (_result.PageIndex + 1).ToString();
            list.DrawLine(g, string.Format(CultureInfo.CurrentCulture, _controller.Strings["Search.Page"], page), small, ChromePainter.ToColor(selected ? t.Accent : t.Muted),
                new Rectangle(x, y, card.Width - list.Scale(20), small.Height));
            y += small.Height + list.Scale(4);
            SnippetLayout(list, g, card.Width - list.Scale(20), out var words);
            Color mark = t.IsDark ? Color.FromArgb(120, 98, 26) : Color.FromArgb(253, 230, 138);
            foreach ((string text, Rectangle r, bool hit) in words)
            {
                var wr = new Rectangle(x + r.X, y + r.Y, r.Width, r.Height);
                if (hit)
                    ChromePainter.FillRounded(g, mark, Rectangle.Inflate(wr, list.Scale(2), 0), list.Scale(3));
                TextRenderer.DrawText(g, text, hit ? bold : font, new Point(wr.X, wr.Y), ChromePainter.ToColor(t.Foreground), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }
        }
    }
}
