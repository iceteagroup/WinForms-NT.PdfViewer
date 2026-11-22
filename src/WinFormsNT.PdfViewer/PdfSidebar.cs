// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using PdfEngine;

namespace WinFormsNT.PdfViewer;

/// <summary>The panels of the sidebar.</summary>
public enum PdfSidebarPanel
{
    /// <summary>The page thumbnails.</summary>
    Thumbnails,
    /// <summary>The outline (bookmarks).</summary>
    Outline,
    /// <summary>The embedded files.</summary>
    Attachments,
}

/// <summary>
/// The sidebar of <see cref="PdfViewer"/>: page thumbnails, the outline and the attachments, one at a time, chosen with
/// a segmented switch at its top (each panel follows its feature flag).
/// </summary>
public sealed class PdfSidebar : Control
{
    private readonly PdfViewer _viewer;
    private readonly ChromeBar _header;
    private readonly ChromeSegments _segments;
    private readonly Panel _content = new() { Dock = DockStyle.Fill };
    private readonly Panel _attachmentPanel = new() { Dock = DockStyle.Fill };
    private readonly Panel _outlinePanel = new() { Dock = DockStyle.Fill, Padding = new Padding(8, 4, 4, 4) };
    private readonly ChromeList _attachments;
    private readonly ChromeBar _attachmentBar;
    private readonly ChromeButton _addAttachment, _removeAttachment;
    private readonly ChromeSeparator _attachmentSeparator;
    private PdfSidebarPanel _current;

    internal PdfSidebar(PdfViewer viewer)
    {
        _viewer = viewer;
        PdfViewController c = viewer.Controller;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Thumbnails = new PdfThumbnailList(c) { Dock = DockStyle.Fill };

        Outline = new TreeView { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, HideSelection = false, ShowLines = false, FullRowSelect = true, ShowNodeToolTips = true };
        _outlinePanel.Controls.Add(Outline);
        Outline.NodeMouseClick += (s, e) => OpenBookmark(e.Node?.Tag as PdfBookmark);
        Outline.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)
                OpenBookmark(Outline.SelectedNode?.Tag as PdfBookmark);
        };

        _attachments = new ChromeList(c) { Dock = DockStyle.Fill };
        _attachments.ItemDoubleClicked += (_, _) => OpenAttachment();
        _attachments.ItemClicked += (_, _) => UpdateAttachmentButtons();
        _attachmentBar = new ChromeBar(c, 44) { Dock = DockStyle.Bottom, CenterOnBar = false, SidePadding = 8, BottomLine = false, TopLine = true };
        _attachmentBar.Add(new ChromeButton(() => c.Icons[PdfIcon.Open], c.Strings.Get("Attachments.Open", "Open"), _ => OpenAttachment()), ChromeZone.Left);
        _attachmentBar.Add(new ChromeButton(() => c.Icons[PdfIcon.SaveAs], c.Strings.Get("Attachments.SaveAs", "Save as…"), _ => SaveAttachment()), ChromeZone.Left);
        _attachmentSeparator = _attachmentBar.Add(new ChromeSeparator(), ChromeZone.Left);
        _addAttachment = _attachmentBar.Add(new ChromeButton(() => c.Icons[PdfIcon.Add], c.Strings.Get("Attachments.Add", "Attach a file…"), _ => AddAttachment()), ChromeZone.Left);
        _removeAttachment = _attachmentBar.Add(new ChromeButton(() => c.Icons[PdfIcon.Delete], c.Strings.Get("Attachments.Remove", "Remove"), _ => RemoveAttachment()), ChromeZone.Left);
        _attachmentPanel.Controls.Add(_attachments);
        _attachmentPanel.Controls.Add(_attachmentBar);

        _header = new ChromeBar(c, 52) { Dock = DockStyle.Top, CenterOnBar = false, SidePadding = 10, BottomLine = false };
        _segments = _header.Add(new ChromeSegments(i => CurrentPanel = (PdfSidebarPanel)i), ChromeZone.Left);
        _content.Controls.Add(Thumbnails);
        _content.Controls.Add(_outlinePanel);
        _content.Controls.Add(_attachmentPanel);
        Controls.Add(_content);
        Controls.Add(_header);
        Padding = new Padding(0, 0, 1, 0);

        c.DocumentChanged += (s, e) => Reload();
        c.Strings.Changed += (s, e) => UpdateSegments();
        c.Theme.Changed += (s, e) => ApplyTheme();
        c.Toolbar.Changed += (s, e) => UpdateSegments();
        ApplyTheme();
        UpdateSegments();
        CurrentPanel = PdfSidebarPanel.Thumbnails;
    }

    /// <summary>The page thumbnails.</summary>
    public PdfThumbnailList Thumbnails { get; }

    /// <summary>The outline.</summary>
    public TreeView Outline { get; }

    /// <summary>The attachment selected in the Attachments panel.</summary>
    public PdfAttachment? SelectedAttachment => (_attachments.SelectedItem as AttachmentItem)?.Attachment;

    internal ChromeList AttachmentList => _attachments;

    /// <summary>The panel shown.</summary>
    public PdfSidebarPanel CurrentPanel
    {
        get => _current;
        set
        {
            if (!IsAvailable(value))
                value = Enum.GetValues<PdfSidebarPanel>().FirstOrDefault(IsAvailable, value);
            _current = value;
            Thumbnails.Visible = value == PdfSidebarPanel.Thumbnails;
            _outlinePanel.Visible = value == PdfSidebarPanel.Outline;
            _attachmentPanel.Visible = value == PdfSidebarPanel.Attachments;
            _segments.Selected = _segments.Segments.FindIndex(s => s.Id == (int)value);
            _header.Invalidate();
        }
    }

    private bool IsAvailable(PdfSidebarPanel panel) => _viewer.Controller.Toolbar.Has(panel switch
    {
        PdfSidebarPanel.Thumbnails => PdfFeatures.Pages,
        PdfSidebarPanel.Outline => PdfFeatures.Outline,
        _ => PdfFeatures.Attachments,
    });

    /// <summary>True when at least one panel is available.</summary>
    internal bool HasPanels => Enum.GetValues<PdfSidebarPanel>().Any(IsAvailable);

    private void UpdateSegments()
    {
        PdfViewerStrings s = _viewer.Controller.Strings;
        _segments.Segments.Clear();
        foreach ((PdfSidebarPanel panel, string key) in new[] { (PdfSidebarPanel.Thumbnails, "Sidebar.Pages"), (PdfSidebarPanel.Outline, "Sidebar.Outline"), (PdfSidebarPanel.Attachments, "Sidebar.Attachments") })
        {
            if (IsAvailable(panel))
                _segments.Segments.Add(((int)panel, s[key]));
        }
        _header.Visible = _segments.Segments.Count > 1;
        _header.Relayout();
        UpdateAttachmentButtons();
        CurrentPanel = _current;
    }

    private void ApplyTheme()
    {
        PdfViewerTheme t = _viewer.Controller.Theme;
        Color back = ChromePainter.ToColor(t.Background);
        BackColor = _content.BackColor = _attachmentPanel.BackColor = _outlinePanel.BackColor = back;
        Outline.BackColor = back;
        Outline.ForeColor = ChromePainter.ToColor(t.Foreground);
        Invalidate(true);
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        Outline.ItemHeight = Math.Max(Outline.ItemHeight, (int)Math.Round(26 * DeviceDpi / 96.0));
        base.OnLayout(levent);
        // The switch spans the sidebar.
        _segments.Width = Math.Max(0, _header.ClientSize.Width - _header.Scale(20));
        _header.Relayout();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(ChromePainter.ToColor(_viewer.Controller.Theme.Background));
        using var line = new Pen(ChromePainter.ToColor(_viewer.Controller.Theme.Line));
        e.Graphics.DrawLine(line, ClientSize.Width - 1, 0, ClientSize.Width - 1, ClientSize.Height);
    }

    private PdfDocument? Document => _viewer.Controller.Document;

    internal void Reload()
    {
        ReloadOutline();
        ReloadAttachments();
    }

    // ---- outline ----

    private void ReloadOutline()
    {
        Outline.BeginUpdate();
        Outline.Nodes.Clear();
        if (Document != null)
        {
            void AddNodes(TreeNodeCollection nodes, IReadOnlyList<PdfBookmark> bookmarks)
            {
                foreach (PdfBookmark b in bookmarks)
                {
                    var node = new TreeNode(b.Title) { Tag = b, ToolTipText = b.Uri ?? b.Title };
                    nodes.Add(node);
                    AddNodes(node.Nodes, b.Children);
                    if (b.IsOpen)
                        node.Expand();
                }
            }
            AddNodes(Outline.Nodes, Document.Bookmarks);
        }
        Outline.EndUpdate();
    }

    private void OpenBookmark(PdfBookmark? bookmark)
    {
        if (bookmark == null)
            return;
        if (bookmark.Destination != null)
            _viewer.Controller.GoTo(bookmark.Destination);
        else if (bookmark.Uri != null)
            _viewer.OpenLink(bookmark.Uri);
    }

    // ---- attachments ----

    internal void ReloadAttachments()
    {
        var items = new List<ChromeListItem>();
        if (Document != null)
        {
            var all = new List<PdfAttachment>(Document.Attachments);
            for (int i = 0; i < Document.PageCount; i++)
            {
                foreach (PdfAnnotation a in Document.GetPage(i).Annotations)
                {
                    if (a.Attachment != null)
                        all.Add(a.Attachment);
                }
            }
            items.AddRange(all.Select(a => new AttachmentItem(a)));
        }
        _attachments.EmptyText = _viewer.Controller.Strings.Get("Attachments.None", "No attachments");
        _attachments.SetItems(items);
        UpdateAttachmentButtons();
    }

    internal void UpdateAttachmentButtons()
    {
        bool edit = _viewer.CanEdit;
        _attachmentSeparator.Visible = _addAttachment.Visible = _removeAttachment.Visible = edit;
        PdfAttachment? a = SelectedAttachment;
        foreach (ChromeItem item in _attachmentBar.Items)
            item.Enabled = item == _addAttachment ? Document != null : a != null;
        _removeAttachment.Enabled = a != null && a.PageIndex < 0;
        _attachmentBar.Relayout();
    }

    internal static string FormatSize(long bytes) =>
        bytes < 1024 ? $"{bytes} B" : bytes < 1024 * 1024 ? $"{bytes / 1024.0:0.#} KB" : $"{bytes / 1048576.0:0.#} MB";

    private void OpenAttachment()
    {
        if (SelectedAttachment is not { } a)
            return;
        try
        {
            System.Windows.Forms.Devices.Device.Launcher.Open(a.Name, a.Name, a.GetData());
        }
        catch (Exception e)
        {
            MessageBox.Show(this, e.Message, a.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void SaveAttachment()
    {
        if (SelectedAttachment is not { } a)
            return;
        using var dialog = new SaveFileDialog { FileName = a.Name, Title = _viewer.Controller.Strings.Get("Attachments.SaveAs", "Save as…") };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            a.SaveTo(dialog.FileName);
    }

    private void AddAttachment()
    {
        if (Document == null)
            return;
        string title = _viewer.Controller.Strings.Get("Attachments.Add", "Attach a file…");
        using var dialog = new OpenFileDialog { Title = title };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        try
        {
            Document.AddAttachment(Path.GetFileName(dialog.FileName), File.ReadAllBytes(dialog.FileName));
        }
        catch (Exception e)
        {
            MessageBox.Show(this, e.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        ReloadAttachments();
    }

    private void RemoveAttachment()
    {
        if (Document == null || SelectedAttachment is not { } a || a.PageIndex >= 0)
            return;
        string question = string.Format(_viewer.Controller.Strings.Get("Attachments.RemoveQuestion", "Remove \"{0}\" from the document?"), a.Name);
        if (MessageBox.Show(this, question, _viewer.Controller.Strings["Sidebar.Attachments"], MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        Document.RemoveAttachment(a);
        ReloadAttachments();
    }

    /// <summary>An attachment: its name, size and date, its description.</summary>
    private sealed class AttachmentItem : ChromeListItem
    {
        public AttachmentItem(PdfAttachment attachment) => Attachment = attachment;

        public PdfAttachment Attachment { get; }

        private string Details
        {
            get
            {
                string date = (Attachment.ModificationDate ?? Attachment.CreationDate)?.ToString("d", CultureInfo.CurrentCulture) ?? string.Empty;
                string page = Attachment.PageIndex >= 0 ? $"p. {Attachment.PageIndex + 1}" : string.Empty;
                return string.Join(" · ", new[] { FormatSize(Attachment.Size), date, page }.Where(x => x.Length > 0));
            }
        }

        public override int Measure(ChromeList list, Graphics g, int width)
        {
            using Font font = list.TextFont(9.4f);
            using Font small = list.TextFont(8.4f);
            int h = list.Scale(16) + font.Height + small.Height;
            if (Attachment.Description.Length > 0)
                h += list.TextHeight(g, Attachment.Description, small, width - list.Scale(52), 2) + list.Scale(2);
            return Math.Max(h, list.Scale(48));
        }

        public override void Paint(ChromeList list, Graphics g, Rectangle bounds, bool hover, bool selected)
        {
            PdfViewerTheme t = list.Theme;
            var card = new Rectangle(bounds.X, bounds.Y + list.Scale(2), bounds.Width, bounds.Height - list.Scale(4));
            list.PaintRowBack(g, card, hover, selected);
            float s = list.Scale(20);
            ChromePainter.DrawIcon(g, list.Controller.Icons[PdfIcon.Attachment], new RectangleF(card.X + list.Scale(10), card.Y + list.Scale(8), s, s),
                ChromePainter.ToColor(selected ? t.Accent : t.Muted));
            using Font bold = list.TextFont(9.4f, FontStyle.Bold);
            using Font small = list.TextFont(8.4f);
            int x = card.X + list.Scale(40), y = card.Y + list.Scale(6), w = card.Right - x - list.Scale(8);
            list.DrawLine(g, Attachment.Name, bold, ChromePainter.ToColor(t.Foreground), new Rectangle(x, y, w, bold.Height));
            y += bold.Height;
            list.DrawLine(g, Details, small, ChromePainter.ToColor(t.Muted), new Rectangle(x, y, w, small.Height));
            y += small.Height + list.Scale(2);
            if (Attachment.Description.Length > 0)
                list.DrawWrapped(g, Attachment.Description, small, ChromePainter.ToColor(t.Muted), new Rectangle(x, y, w, card.Bottom - y));
        }
    }
}

/// <summary>A segmented switch (the sidebar's Pages · Outline · Attachments).</summary>
internal sealed class ChromeSegments : ChromeItem
{
    private readonly Action<int> _select;

    public ChromeSegments(Action<int> select) => _select = select;

    /// <summary>The segments: an id and a text.</summary>
    public List<(int Id, string Text)> Segments { get; } = new();

    public int Selected { get; set; }

    /// <summary>The width (pixels; 0: the texts' width).</summary>
    public int Width { get; set; }

    public override int MeasureWidth(ChromeBar bar)
    {
        if (Width > 0)
            return Width;
        using Font font = bar.TextFont(9.4f);
        return Segments.Sum(s => bar.MeasureText(s.Text, font) + bar.Scale(20)) + bar.Scale(6);
    }

    public override int MeasureHeight(ChromeBar bar) => bar.Scale(32);

    private Rectangle SegmentBounds(ChromeBar bar, int index)
    {
        // Widths after the texts, spread over the switch.
        using Font font = bar.TextFont(9.4f);
        int[] widths = Segments.Select(s => bar.MeasureText(s.Text, font) + bar.Scale(12)).ToArray();
        int inner = Bounds.Width - bar.Scale(6), total = Math.Max(1, widths.Sum());
        int extra = (inner - total) / Math.Max(1, widths.Length);
        int x0 = Bounds.X + bar.Scale(3);
        for (int i = 0; i < index; i++)
            x0 += widths[i] + extra;
        int w = index == widths.Length - 1 ? Bounds.Right - bar.Scale(3) - x0 : widths[index] + extra;
        return new Rectangle(x0, Bounds.Y + bar.Scale(3), w, Bounds.Height - bar.Scale(6));
    }

    public override void Paint(Graphics g, ChromeBar bar, bool hover, bool pressed)
    {
        PdfViewerTheme t = bar.Theme;
        ChromePainter.FillRounded(g, C(t.Hover), Bounds, bar.ScaleF(8));
        using Font font = bar.TextFont(9.4f);
        for (int i = 0; i < Segments.Count; i++)
        {
            Rectangle r = SegmentBounds(bar, i);
            bool selected = i == Selected;
            if (selected)
            {
                ChromePainter.DrawShadow(g, r, bar.ScaleF(6), Color.FromArgb(t.IsDark ? 70 : 28, 0, 0, 0));
                ChromePainter.FillRounded(g, t.IsDark ? C(t.Line) : C(t.Background), r, bar.ScaleF(6));
            }
            bar.DrawText(g, Segments[i].Text, font, C(selected ? t.Foreground : t.Muted), r);
        }
    }

    public override void OnClick(ChromeBar bar, Point p)
    {
        for (int i = 0; i < Segments.Count; i++)
        {
            if (SegmentBounds(bar, i).Contains(p))
            {
                _select(Segments[i].Id);
                return;
            }
        }
    }
}
