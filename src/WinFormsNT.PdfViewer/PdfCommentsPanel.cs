// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using PdfEngine;

namespace WinFormsNT.PdfViewer;

/// <summary>
/// The comments panel of <see cref="PdfViewer"/>: the comments (annotations) grouped by page, replies indented, with
/// their author, date, type and text; a click shows the comment on its page; edit and delete when editing is allowed.
/// </summary>
public sealed class PdfCommentsPanel : Control
{
    private readonly PdfViewer _viewer;
    private readonly ChromeBar _header;
    private readonly ChromeLabel _title, _count;
    private readonly ChromeButton _close;
    private readonly ChromeList _list;
    private bool _selecting;

    internal PdfCommentsPanel(PdfViewer viewer)
    {
        _viewer = viewer;
        PdfViewController c = viewer.Controller;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        _header = new ChromeBar(c, 48) { Dock = DockStyle.Top, CenterOnBar = false, SidePadding = 8 };
        _title = _header.Add(new ChromeLabel(c.Strings["Comments"]) { Strong = true }, ChromeZone.Left);
        _count = _header.Add(new ChromeLabel(string.Empty), ChromeZone.Left);
        _close = _header.Add(new ChromeButton(() => c.Icons[PdfIcon.Close], c.Strings["Close"], _ => viewer.RightPanel = PdfRightPanel.None), ChromeZone.Right);
        _list = new ChromeList(c) { Dock = DockStyle.Fill, EmptyText = c.Strings["Comments.None"] };
        _list.ItemClicked += (_, item) =>
        {
            if (item is CommentItem ci)
            {
                _selecting = true;
                try
                {
                    c.ShowAnnotation(ci.Annotation);
                }
                finally
                {
                    _selecting = false;
                }
            }
        };
        _list.ItemDoubleClicked += (_, item) =>
        {
            if (item is CommentItem ci && viewer.CanEdit)
                viewer.EditAnnotation(ci.Annotation);
        };
        Controls.Add(_list);
        Controls.Add(_header);
        Padding = new Padding(1, 0, 0, 0);

        c.DocumentChanged += (_, _) => Reload();
        c.AnnotationsChanged += (_, _) => Reload();
        c.SelectedAnnotationChanged += (_, _) => SelectComment(c.SelectedAnnotation);
        c.Strings.Changed += (_, _) =>
        {
            _title.Text = c.Strings["Comments"];
            _close.ToolTip = c.Strings["Close"];
            _list.EmptyText = c.Strings["Comments.None"];
            _header.Relayout();
            _list.Measure();
            _list.Invalidate();
        };
        c.Theme.Changed += (_, _) => Invalidate(true);
        Reload();
    }

    internal ChromeList List => _list;

    /// <summary>The number of comments.</summary>
    public int Count { get; private set; }

    /// <summary>Reads the comments again.</summary>
    public void Reload()
    {
        PdfDocument? document = _viewer.Controller.Document;
        var items = new List<ChromeListItem>();
        int total = 0;
        if (document != null)
        {
            for (int i = 0; i < document.PageCount; i++)
            {
                var comments = document.GetPage(i).Annotations.Where(a => a.IsComment).ToList();
                if (comments.Count == 0)
                    continue;
                items.Add(new ChromeListHeader(string.Format(CultureInfo.CurrentCulture, _viewer.Controller.Strings["Search.Page"], document.GetPage(i).Label), comments.Count.ToString(CultureInfo.CurrentCulture)));
                // Replies under the comment they answer, in order.
                var byIndex = comments.ToDictionary(a => a.Index);
                int Depth(PdfAnnotation a)
                {
                    int depth = 0;
                    while (a.InReplyToIndex >= 0 && byIndex.TryGetValue(a.InReplyToIndex, out PdfAnnotation? parent) && depth < 4)
                    {
                        a = parent;
                        depth++;
                    }
                    return depth;
                }
                void AddThread(PdfAnnotation a)
                {
                    items.Add(new CommentItem(this, a, Depth(a)));
                    foreach (PdfAnnotation reply in comments.Where(r => r.InReplyToIndex == a.Index && r != a))
                        AddThread(reply);
                }
                foreach (PdfAnnotation a in comments.Where(a => a.InReplyToIndex < 0 || !byIndex.ContainsKey(a.InReplyToIndex)))
                    AddThread(a);
                total += comments.Count;
            }
        }
        Count = total;
        _count.Text = total > 0 ? total.ToString(CultureInfo.CurrentCulture) : string.Empty;
        _header.Relayout();
        _list.SetItems(items, keepScroll: true);
        SelectComment(_viewer.Controller.SelectedAnnotation);
    }

    private void SelectComment(PdfAnnotation? annotation)
    {
        if (annotation == null)
        {
            _list.Select(null, false);
            return;
        }
        ChromeListItem? item = _list.Items.FirstOrDefault(i => i is CommentItem c && c.Annotation.PageIndex == annotation.PageIndex && c.Annotation.Index == annotation.Index);
        _list.Select(item, !_selecting);
    }

    private void Delete(PdfAnnotation a)
    {
        _viewer.Controller.SelectedAnnotation = a;
        _viewer.Controller.DeleteSelectedAnnotation();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(ChromePainter.ToColor(_viewer.Controller.Theme.Background));
        using var line = new Pen(ChromePainter.ToColor(_viewer.Controller.Theme.Line));
        e.Graphics.DrawLine(line, 0, 0, 0, ClientSize.Height);
    }

    internal static PdfIcon IconOf(PdfAnnotationType type) => type switch
    {
        PdfAnnotationType.Highlight => PdfIcon.Highlight,
        PdfAnnotationType.Underline or PdfAnnotationType.Squiggly => PdfIcon.Underline,
        PdfAnnotationType.StrikeOut => PdfIcon.StrikeOut,
        PdfAnnotationType.Ink => PdfIcon.Draw,
        PdfAnnotationType.FreeText => PdfIcon.Text,
        PdfAnnotationType.Stamp => PdfIcon.Stamp,
        PdfAnnotationType.FileAttachment => PdfIcon.Attachment,
        PdfAnnotationType.Redact => PdfIcon.RedactArea,
        _ => PdfIcon.Note,
    };

    /// <summary>A comment: its type icon, author, date, type and text; Edit and Delete under the selected one.</summary>
    private sealed class CommentItem : ChromeListItem
    {
        private readonly PdfCommentsPanel _panel;
        private Rectangle _edit, _delete;

        public CommentItem(PdfCommentsPanel panel, PdfAnnotation annotation, int depth)
        {
            _panel = panel;
            Annotation = annotation;
            Depth = depth;
        }

        public PdfAnnotation Annotation { get; }
        public int Depth { get; }

        private bool Selected => _panel._list.SelectedItem == this;

        private bool ShowActions => Selected && _panel._viewer.CanEdit;

        private int Indent(ChromeList list) => list.Scale(Depth * 22);

        private string Header => string.IsNullOrEmpty(Annotation.Author) ? Annotation.TypeName : Annotation.Author;

        private string Date => Annotation.ModificationDate?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? string.Empty;

        public override int Measure(ChromeList list, Graphics g, int width)
        {
            using Font font = list.TextFont(9.4f);
            using Font small = list.TextFont(8.4f);
            int textWidth = width - Indent(list) - list.Scale(48);
            int h = list.Scale(10) + font.Height + small.Height + list.Scale(2);
            if (Annotation.Contents.Length > 0)
                h += list.Scale(4) + list.TextHeight(g, Annotation.Contents, font, textWidth, 6);
            h += list.Scale(10);
            // Room for the actions of the selected comment.
            if (ShowActions)
                h += list.Scale(26);
            return h + list.Scale(4);
        }

        public override void Paint(ChromeList list, Graphics g, Rectangle bounds, bool hover, bool selected)
        {
            PdfViewerTheme t = list.Theme;
            int indent = Indent(list);
            var card = new Rectangle(bounds.X + indent, bounds.Y + list.Scale(2), bounds.Width - indent, bounds.Height - list.Scale(4));
            list.PaintRowBack(g, card, hover, selected);
            if (Depth > 0)
            {
                using var pen = new Pen(ChromePainter.ToColor(t.Line), Math.Max(1, list.Scale(2)));
                g.DrawLine(pen, card.X - list.Scale(10), card.Y + list.Scale(4), card.X - list.Scale(10), card.Bottom - list.Scale(4));
            }
            using Font font = list.TextFont(9.4f);
            using Font bold = list.TextFont(9.4f, FontStyle.Bold);
            using Font small = list.TextFont(8.4f);

            // The type icon in a circle of the annotation's color.
            int d = list.Scale(28);
            var circle = new Rectangle(card.X + list.Scale(8), card.Y + list.Scale(8), d, d);
            Color color = Annotation.Color is PdfColor pc ? ChromePainter.ToColor(PdfColor.FromRgb(pc.R, pc.G, pc.B)) : ChromePainter.ToColor(t.Accent);
            ChromePainter.FillRounded(g, ChromePainter.Mix(ChromePainter.ToColor(t.Background), color, t.IsDark ? 0.35 : 0.3), circle, d / 2f);
            float s = list.Scale(16);
            ChromePainter.DrawIcon(g, list.Controller.Icons[IconOf(Annotation.Type)],
                new RectangleF(circle.X + (d - s) / 2, circle.Y + (d - s) / 2, s, s), ChromePainter.ToColor(t.Foreground));

            int x = circle.Right + list.Scale(10), y = card.Y + list.Scale(8);
            int w = card.Right - x - list.Scale(10);
            int dateWidth = TextRenderer.MeasureText(g, Date, small, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
            list.DrawLine(g, Header, bold, ChromePainter.ToColor(t.Foreground), new Rectangle(x, y, Math.Max(10, w - dateWidth - list.Scale(6)), font.Height));
            list.DrawLine(g, Date, small, ChromePainter.ToColor(t.Muted), new Rectangle(x, y, w, font.Height), TextFormatFlags.Right);
            y += font.Height;
            list.DrawLine(g, Annotation.TypeName, small, ChromePainter.ToColor(t.Muted), new Rectangle(x, y, w, small.Height));
            y += small.Height + list.Scale(2);
            if (Annotation.Contents.Length > 0)
            {
                y += list.Scale(4);
                int h = list.TextHeight(g, Annotation.Contents, font, w, 6);
                list.DrawWrapped(g, Annotation.Contents, font, ChromePainter.ToColor(t.Foreground), new Rectangle(x, y, w, h));
                y += h;
            }
            _edit = _delete = Rectangle.Empty;
            if (ShowActions)
            {
                y += list.Scale(8);
                string edit = list.Controller.Strings["Comments.Edit"], delete = list.Controller.Strings["Delete"];
                int ew = TextRenderer.MeasureText(g, edit, bold, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
                int dw = TextRenderer.MeasureText(g, delete, bold, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
                _edit = new Rectangle(x, y, ew, font.Height);
                _delete = new Rectangle(x + ew + list.Scale(16), y, dw, font.Height);
                list.DrawLine(g, edit, bold, ChromePainter.ToColor(t.Accent), _edit);
                list.DrawLine(g, delete, bold, ChromePainter.ToColor(t.Danger), _delete);
                // In list coordinates relative to the row (the list scrolls).
                _edit.Offset(0, -bounds.Y);
                _delete.Offset(0, -bounds.Y);
            }
        }

        public override bool Click(ChromeList list, Point p, Rectangle bounds)
        {
            if (!ShowActions)
                return false;
            var local = new Point(p.X, p.Y - bounds.Y);
            if (Rectangle.Inflate(_edit, list.Scale(4), list.Scale(4)).Contains(local))
            {
                _panel._viewer.EditAnnotation(Annotation);
                return true;
            }
            if (Rectangle.Inflate(_delete, list.Scale(4), list.Scale(4)).Contains(local))
            {
                _panel.Delete(Annotation);
                return true;
            }
            return false;
        }
    }
}
