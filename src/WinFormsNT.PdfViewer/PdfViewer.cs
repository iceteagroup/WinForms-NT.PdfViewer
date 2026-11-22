// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing.Printing;
using System.Globalization;
using PdfEngine;
using PdfEngine.Rendering;

namespace WinFormsNT.PdfViewer;

/// <summary>The panel on the right of the pages.</summary>
public enum PdfRightPanel
{
    None, Search, Comments,
}

/// <summary>
/// A PDF viewer for WinForms-NT on PDFium. A bar at the top (menu, sidebar, fit and zoom slider, hand and select; the
/// mode tabs View, Annotate, Fill &amp; Sign and Redact; search and comments), the tool row of the active mode, a
/// sidebar (page thumbnails, outline, attachments), the pages with a floating page navigator, and a search or
/// comments panel on the right. What the toolbar offers is set with <see cref="Toolbar"/>, its colors with
/// <see cref="Theme"/>, its icons with <see cref="Icons"/> and its texts with <see cref="Strings"/>. Below 600
/// logical pixels of width the viewer takes its phone layout.
/// </summary>
[ToolboxItem(true)]
public partial class PdfViewer : UserControl
{
    private readonly PdfSidebar _sidebar;
    private readonly PdfSearchPanel _searchPanel;
    private readonly PdfCommentsPanel _commentsPanel;
    private readonly Control _body;
    private PdfDocument? _document;
    private bool _ownsDocument;
    private bool _showToolbar = true, _showSidebar = true, _allowEditing = true;
    private int _sidebarWidth = 240;
    private PdfRightPanel _rightPanel;

    public PdfViewer()
    {
        Size = new Size(800, 600);
        PageView = new PdfPageView();
        PdfViewController c = Controller;
        ApplySystemTheme(force: true);

        _bar = new ChromeBar(c, 48) { Dock = DockStyle.Top };
        _toolRow = new ChromeBar(c, 44) { Dock = DockStyle.Top, BackgroundColor = () => c.Theme.ToolRow, Visible = false };
        _sidebar = new PdfSidebar(this);
        _searchPanel = new PdfSearchPanel(this) { Visible = false };
        _commentsPanel = new PdfCommentsPanel(this) { Visible = false };
        _body = new BodyPanel(this);
        _body.Controls.Add(PageView);
        _body.Controls.Add(_sidebar);
        _body.Controls.Add(_searchPanel);
        _body.Controls.Add(_commentsPanel);
        Controls.Add(_body);
        Controls.Add(_toolRow);
        Controls.Add(_bar);

        // ---- events ----
        c.CurrentPageChanged += (s, e) => UpdateStates();
        c.DocumentChanged += (s, e) => UpdateStates();
        c.ZoomChanged += (s, e) => _bar.Invalidate();
        c.LayoutChanged += (s, e) => _bar.Invalidate();
        c.HistoryChanged += (s, e) => UpdateStates();
        c.ToolChanged += (s, e) => OnToolChanged();
        c.UndoChanged += (s, e) => UpdateStates();
        c.SelectedAnnotationChanged += (s, e) => UpdateStates();
        c.PendingRedactionsChanged += (s, e) => UpdateToolRowTexts();
        c.ModeChanged += (s, e) => OnModeChanged();
        c.SearchChanged += (s, e) => _bar.Invalidate();
        c.LinkClicked += (s, e) => OnLinkClicked(e);
        c.TextInputRequested += (s, e) =>
        {
            if (e.Kind == PdfTextInputKind.Note)
                c.CompleteTextInput(e, TextPromptDialog.Ask(this, Strings["Tool.Note"], Strings.Get("Note.Prompt", "Comment:"), multiline: true));
        };
        c.SignatureRequested += (s, e) =>
        {
            if (SignatureDialog.Ask(this) is PdfSignature sig)
            {
                c.Signature = sig;
                c.PlaceSignature(e.PageIndex, e.Area);
            }
        };
        c.AnnotationActivated += (s, a) => EditAnnotation(a);
        c.ErrorOccurred += (s, e) => MessageBox.Show(this, e.Message, "PDF", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        c.NamedActionRequested += (s, action) =>
        {
            if (action == "Print")
                Print();
        };
        c.Toolbar.Changed += (s, e) => RebuildChrome();
        c.Strings.Changed += (s, e) => RebuildChrome();
        c.Icons.Changed += (s, e) => Invalidate(true);
        c.Theme.Changed += (s, e) =>
        {
            BackColor = ChromePainter.ToColor(Theme.Canvas);
            Invalidate(true);
        };
        PageView.PageEntered += (s, text) => GoToPageLabel(text);
        PageView.MouseDown += (s, e) =>
        {
            // Phone layout: a tap on the pages closes the sidebar and the panel shown over them.
            if (IsCompact && (SidebarVisible || _rightPanel != PdfRightPanel.None))
            {
                ShowSidebar = false;
                RightPanel = PdfRightPanel.None;
            }
        };
        PageView.MouseUp += (s, e) =>
        {
            // Redact: "Mark text" marks the selection made with the select tool.
            if (_redactTextMode && Controller.Mode == PdfViewerMode.Redact && Controller.HasSelection)
                Controller.MarkSelectionForRedaction();
        };
        BackColor = ChromePainter.ToColor(Theme.Canvas);
        RebuildChrome();
    }

    // ---- public API ----

    /// <summary>The pages.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PdfPageView PageView { get; }

    /// <summary>The view controller (zoom, layout, navigation, tools, search, editing, the chrome's model).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PdfViewController Controller => PageView.Controller;

    /// <summary>What the toolbar offers: modes, tools, features, tab style, application items and modes.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PdfToolbarOptions Toolbar => Controller.Toolbar;

    /// <summary>The colors of the chrome (from the light or dark preset after WinForms-NT's color mode; change any).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PdfViewerTheme Theme => Controller.Theme;

    /// <summary>The icons of the chrome (replace any).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PdfIconSet Icons => Controller.Icons;

    /// <summary>The texts of the chrome (translate any).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PdfViewerStrings Strings => Controller.Strings;

    /// <summary>The sidebar.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PdfSidebar Sidebar => _sidebar;

    /// <summary>The search panel.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PdfSearchPanel SearchPanel => _searchPanel;

    /// <summary>The comments panel.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PdfCommentsPanel CommentsPanel => _commentsPanel;

    /// <summary>The document shown. Setting it shows a document the caller keeps owning.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PdfDocument? Document
    {
        get => _document;
        set => SetDocument(value, owns: false);
    }

    /// <summary>The active mode (the tab, and the tool row under the bar).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PdfViewerMode Mode
    {
        get => Controller.Mode;
        set => Controller.Mode = value;
    }

    /// <summary>Shows the bar and the tool row. Default true.</summary>
    [DefaultValue(true)]
    public bool ShowToolbar
    {
        get => _showToolbar;
        set
        {
            _showToolbar = value;
            _bar.Visible = value;
            UpdateToolRowVisibility();
        }
    }

    /// <summary>Obsolete: the modes are tabs of the bar (<see cref="Toolbar"/>.Modes). True offers every mode, false none.</summary>
    [Obsolete("The editing tools are the mode tabs of the bar: set Toolbar.Modes (true: PdfModes.All, false: PdfModes.None).")]
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowEditToolbar
    {
        get => Toolbar.Modes != PdfModes.None;
        set => Toolbar.Modes = value ? PdfModes.All : PdfModes.None;
    }

    /// <summary>Allows editing: false shows no modes (a pure viewer) and no editing features (flatten, attachments). Default true.</summary>
    [DefaultValue(true)]
    public bool AllowEditing
    {
        get => _allowEditing;
        set
        {
            if (_allowEditing == value)
                return;
            _allowEditing = value;
            if (!value)
                Controller.Mode = PdfViewerMode.View;
            RebuildChrome();
            _sidebar.UpdateAttachmentButtons();
            _commentsPanel.Reload();
        }
    }

    /// <summary>True when editing is allowed and a document is shown.</summary>
    internal bool CanEdit => _allowEditing && _document != null;

    /// <summary>Shows the sidebar (when the toolbar allows it).</summary>
    [DefaultValue(true)]
    public bool ShowSidebar
    {
        get => _showSidebar;
        set
        {
            if (_showSidebar == value)
                return;
            _showSidebar = value;
            _body.PerformLayout();
            UpdateStates();
        }
    }

    internal bool SidebarVisible => _showSidebar && Toolbar.Has(PdfFeatures.Sidebar) && _sidebar.HasPanels;

    /// <summary>The width of the sidebar (logical pixels).</summary>
    [DefaultValue(240)]
    public int SidebarWidth
    {
        get => _sidebarWidth;
        set
        {
            _sidebarWidth = Math.Max(120, value);
            _body.PerformLayout();
        }
    }

    /// <summary>The panel on the right: search, comments or none.</summary>
    [DefaultValue(PdfRightPanel.None)]
    public PdfRightPanel RightPanel
    {
        get => _rightPanel;
        set
        {
            if (value == PdfRightPanel.Search && !Toolbar.Has(PdfFeatures.Search) || value == PdfRightPanel.Comments && !Toolbar.Has(PdfFeatures.Comments))
                value = PdfRightPanel.None;
            if (_rightPanel == value)
                return;
            bool hadFocus = _searchPanel.ContainsFocus || _commentsPanel.ContainsFocus;
            _rightPanel = value;
            if (IsCompact && value != PdfRightPanel.None)
                _showSidebar = false;
            _searchPanel.Visible = value == PdfRightPanel.Search;
            _commentsPanel.Visible = value == PdfRightPanel.Comments;
            _body.PerformLayout();
            if (value == PdfRightPanel.None && hadFocus)
                PageView.Focus();
            UpdateStates();
        }
    }

    /// <summary>True in the phone layout (narrower than 600 logical pixels).</summary>
    [Browsable(false)]
    public bool IsCompact { get; private set; }

    /// <summary>Opens web links (and the URIs of link actions) with the system when no LinkClicked handler did. Default true.</summary>
    [DefaultValue(true)]
    public bool OpenLinksExternally { get; set; } = true;

    /// <summary>Asks before opening a web link. Default true.</summary>
    [DefaultValue(true)]
    public bool ConfirmExternalLinks { get; set; } = true;

    /// <summary>A document was opened (or closed: Document is null).</summary>
    public event EventHandler? DocumentLoaded;

    /// <summary>A link to a web address or a file was clicked; set Handled to open it yourself (or not at all).</summary>
    public event EventHandler<PdfLinkClickedEventArgs>? LinkClicked;

    /// <summary>Opens a PDF file; asks for the password of an encrypted file. Returns false when canceled.</summary>
    public bool Open(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Open(stream, path);
    }

    /// <summary>Opens a PDF document from a stream (read to its end); asks for a password when needed.</summary>
    public bool Open(Stream stream, string? fileName = null)
    {
        var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        byte[] data = buffer.ToArray();
        string? password = null;
        while (true)
        {
            try
            {
                PdfDocument doc = PdfDocument.Load(data, password, fileName);
                SetDocument(doc, owns: true);
                return true;
            }
            catch (PdfPasswordException)
            {
                string name = Path.GetFileName(fileName ?? "The document");
                string prompt = password == null
                    ? string.Format(Strings.Get("Password.Prompt", "\"{0}\" is protected. Password:"), name)
                    : string.Format(Strings.Get("Password.Wrong", "Wrong password. \"{0}\" is protected. Password:"), name);
                password = TextPromptDialog.Ask(this, Strings.Get("Password", "Password"), prompt, password: true);
                if (password == null)
                    return false;
            }
        }
    }

    /// <summary>Shows the open file dialog.</summary>
    public bool ShowOpenDialog()
    {
        using var dialog = new OpenFileDialog { Filter = Strings.Get("Open.Filter", "PDF documents (*.pdf)|*.pdf|All files (*.*)|*.*"), Title = Strings["Menu.Open"].TrimEnd('…') };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return false;
        try
        {
            return Open(dialog.FileName);
        }
        catch (Exception e) when (e is PdfException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, e.Message, Path.GetFileName(dialog.FileName), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }

    /// <summary>Closes the document.</summary>
    public void Close() => SetDocument(null, owns: false);

    /// <summary>Saves the document to the file it came from (or asks for one).</summary>
    public bool Save()
    {
        if (_document == null)
            return false;
        if (string.IsNullOrEmpty(_document.FileName))
            return SaveAs();
        _document.Save(_document.FileName);
        UpdateStates();
        return true;
    }

    /// <summary>Asks for a file and saves the document there.</summary>
    public bool SaveAs()
    {
        if (_document == null)
            return false;
        using var dialog = new SaveFileDialog
        {
            Filter = Strings.Get("Save.Filter", "PDF documents (*.pdf)|*.pdf"),
            FileName = Path.GetFileName(_document.FileName ?? "document.pdf"),
            Title = Strings["Menu.SaveAs"].TrimEnd('…'),
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return false;
        _document.Save(dialog.FileName);
        UpdateStates();
        return true;
    }

    /// <summary>Saves the document to a stream.</summary>
    public void Save(Stream stream) => _document?.Save(stream);

    /// <summary>Prints the document (shows the print dialog).</summary>
    public void Print()
    {
        if (_document == null)
            return;
        if (!_document.CanPrint)
        {
            MessageBox.Show(this, Strings.Get("Print.NotAllowed", "The document does not allow printing."), Strings["Menu.Print"].TrimEnd('…'), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using PrintDocument print = CreatePrintDocument();
        using var dialog = new PrintDialog { Document = print, AllowSomePages = true, UseEXDialog = true };
        dialog.PrinterSettings.MinimumPage = 1;
        dialog.PrinterSettings.MaximumPage = _document.PageCount;
        dialog.PrinterSettings.FromPage = 1;
        dialog.PrinterSettings.ToPage = _document.PageCount;
        if (dialog.ShowDialog(this) == DialogResult.OK)
            print.Print();
    }

    /// <summary>A PrintDocument printing the pages (with annotations and form values), each fitted on the paper.</summary>
    public PrintDocument CreatePrintDocument()
    {
        PdfDocument document = _document ?? throw new InvalidOperationException("No document.");
        var print = new PrintDocument { DocumentName = Path.GetFileName(document.FileName ?? document.Title) };
        int page = 0, last = 0;
        print.BeginPrint += (s, e) =>
        {
            PrinterSettings ps = print.PrinterSettings;
            bool range = ps.PrintRange == PrintRange.SomePages;
            page = range ? Math.Clamp(ps.FromPage - 1, 0, document.PageCount - 1) : 0;
            last = range ? Math.Clamp(ps.ToPage - 1, page, document.PageCount - 1) : document.PageCount - 1;
        };
        print.QueryPageSettings += (s, e) =>
        {
            PdfSize size = document.GetPageSize(page);
            e.PageSettings.Landscape = size.Width > size.Height;
        };
        print.PrintPage += (s, e) =>
        {
            PdfPage p = document.GetPage(page);
            Rectangle area = e.PageBounds;
            // Rendered at 200 DPI, fitted in the page (hundredths of an inch), centered.
            double scaleX = area.Width / (p.Size.Width / 72 * 100), scaleY = area.Height / (p.Size.Height / 72 * 100);
            double fit = Math.Min(scaleX, scaleY);
            double dpi = 200;
            (int w, int h) = PdfRenderer.GetPixelSize(p, dpi / 72 * fit, 0);
            PdfBitmap bitmap = PdfRenderer.Render(p, dpi / 72 * fit, 0, 0, 0, w, h, PdfRenderFlags.Default | PdfRenderFlags.Printing);
            using Bitmap image = PdfPageView.ToBitmap(bitmap);
            float width = (float)(p.Size.Width / 72 * 100 * fit), height = (float)(p.Size.Height / 72 * 100 * fit);
            e.Graphics!.DrawImage(image, area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height);
            page++;
            e.HasMorePages = page <= last;
        };
        return print;
    }

    /// <summary>Shows a page (zero based).</summary>
    public void GoToPage(int pageIndex) => Controller.GoToPage(pageIndex);

    /// <summary>Opens a web address the way links do (LinkClicked, then the system with a confirmation).</summary>
    public void OpenLink(string uri) => OnLinkClicked(new PdfLinkClickedEventArgs(uri));

    /// <summary>Shows the text of an annotation in a dialog, where it can be changed.</summary>
    public void EditAnnotation(PdfAnnotation annotation)
    {
        string title = string.IsNullOrEmpty(annotation.Author) ? annotation.TypeName : $"{annotation.TypeName} · {annotation.Author}";
        string? text = TextPromptDialog.Ask(this, title, Strings.Get("Note.Prompt", "Comment:"), annotation.Contents, multiline: true);
        if (text != null && text != annotation.Contents)
            Controller.SetAnnotationContents(annotation, text);
    }

    /// <summary>Applies the redaction marks, after a confirmation.</summary>
    public void ApplyRedactions()
    {
        if (Controller.PendingRedactions.Count == 0)
            return;
        if (MessageBox.Show(this, string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings["Redact.Confirm"], Controller.PendingRedactions.Count),
                Strings["Mode.Redact"], MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) == DialogResult.OK)
            Controller.ApplyRedactions();
    }

    /// <summary>Makes the annotations and form fields part of the pages, after a confirmation.</summary>
    public void Flatten()
    {
        if (_document == null)
            return;
        if (MessageBox.Show(this, Strings.Get("Flatten.Confirm", "The annotations and form fields of every page become part of the page content and can no longer be edited. Flatten the document?"),
                Strings["Menu.Flatten"], MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
            return;
        for (int i = 0; i < _document.PageCount; i++)
            _document.GetPage(i).Flatten();
        _sidebar.Reload();
        _commentsPanel.Reload();
    }

    /// <summary>Shows the document properties.</summary>
    public void ShowDocumentProperties()
    {
        if (_document == null)
            return;
        using var dialog = new DocumentPropertiesDialog(_document, Strings, Controller.CurrentPageIndex);
        dialog.ShowDialog(this);
    }

    /// <summary>Opens the search panel and focuses its field.</summary>
    public void ShowSearch()
    {
        RightPanel = PdfRightPanel.Search;
        if (_rightPanel == PdfRightPanel.Search)
            _searchPanel.FocusSearchBox();
    }

    /// <summary>
    /// Searches the document (as the search panel does): a new text starts a search, the same text moves to the next
    /// (or previous) result.
    /// </summary>
    public void Find(string text, bool forward = true)
    {
        _searchPanel.SetText(text);
        PdfViewController c = Controller;
        if (string.IsNullOrEmpty(text))
        {
            c.ClearSearch();
            return;
        }
        if (text != c.SearchText)
        {
            c.Search(text, _searchPanel.MatchCase, _searchPanel.WholeWords);
            return;
        }
        if (forward)
            c.FindNext();
        else
            c.FindPrevious();
    }

    // ---- implementation ----

    private void SetDocument(PdfDocument? document, bool owns)
    {
        if (document == _document)
            return;
        PdfDocument? old = _document;
        bool ownedOld = _ownsDocument;
        if (old != null)
        {
            old.ModifiedChanged -= OnModifiedChanged;
            old.AttachmentsChanged -= OnAttachmentsChanged;
        }
        _document = document;
        _ownsDocument = owns;
        Controller.Document = document;
        if (document != null)
        {
            document.ModifiedChanged += OnModifiedChanged;
            document.AttachmentsChanged += OnAttachmentsChanged;
        }
        if (ownedOld)
            old?.Dispose();
        _sidebar.Reload();
        _commentsPanel.Reload();
        RebuildChrome();
        DocumentLoaded?.Invoke(this, EventArgs.Empty);
    }

    private void OnModifiedChanged(object? sender, EventArgs e) => BeginInvokeIfNeeded(UpdateStates);

    private void OnAttachmentsChanged(object? sender, EventArgs e) => BeginInvokeIfNeeded(_sidebar.ReloadAttachments);

    private void BeginInvokeIfNeeded(Action action)
    {
        if (InvokeRequired)
            BeginInvoke(action);
        else
            action();
    }

    private void OnLinkClicked(PdfLinkClickedEventArgs e)
    {
        LinkClicked?.Invoke(this, e);
        if (e.Handled || !OpenLinksExternally)
            return;
        e.Handled = true;
        if (ConfirmExternalLinks && MessageBox.Show(this, string.Format(Strings.Get("Link.Confirm", "Open {0}?"), e.Uri), Strings.Get("Link", "Link"),
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
            return;
        try
        {
            _ = System.Windows.Forms.Devices.Device.Launcher.OpenAsync(e.Uri);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Strings.Get("Link", "Link"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.O when Toolbar.Has(PdfFeatures.Open):
                ShowOpenDialog();
                return true;
            case Keys.Control | Keys.S when Toolbar.Has(PdfFeatures.Save):
                Save();
                return true;
            case Keys.Control | Keys.Shift | Keys.S when Toolbar.Has(PdfFeatures.Save):
                SaveAs();
                return true;
            case Keys.Control | Keys.P when Toolbar.Has(PdfFeatures.Print):
                Print();
                return true;
            case Keys.Control | Keys.F when Toolbar.Has(PdfFeatures.Search):
            case Keys.F3 when Toolbar.Has(PdfFeatures.Search) && _searchPanel.SearchBox.Text.Length == 0:
                ShowSearch();
                return true;
            case Keys.F3 when Toolbar.Has(PdfFeatures.Search):
                Find(_searchPanel.SearchBox.Text, true);
                return true;
            case Keys.Shift | Keys.F3 when Toolbar.Has(PdfFeatures.Search):
                Find(_searchPanel.SearchBox.Text, false);
                return true;
            case Keys.Escape when _rightPanel != PdfRightPanel.None && (_searchPanel.ContainsFocus || _commentsPanel.ContainsFocus):
                RightPanel = PdfRightPanel.None;
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void GoToPageLabel(string text)
    {
        if (_document == null)
            return;
        text = text.Trim();
        // A page label ("iv", "A-3") first, then a page number.
        for (int i = 0; i < _document.PageCount; i++)
        {
            string label = _document.GetPageLabel(i);
            if (label.Length > 0 && string.Equals(label, text, StringComparison.OrdinalIgnoreCase))
            {
                Controller.GoToPage(i);
                return;
            }
        }
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int number))
            Controller.GoToPage(Math.Clamp(number - 1, 0, Math.Max(0, _document.PageCount - 1)));
    }

    // ---- theme ----

    private PdfViewerTheme? _preset;

    /// <summary>Takes the light or dark preset after WinForms-NT's color mode, unless the application changed the colors.</summary>
    private void ApplySystemTheme(bool force)
    {
        PdfViewerTheme preset = Application.IsDarkModeEnabled ? PdfViewerTheme.Dark : PdfViewerTheme.Light;
        if (!force && (_preset == null || !SameColors(Theme, _preset)))
            return;
        _preset = preset;
        if (!SameColors(Theme, preset))
            Theme.CopyFrom(preset);
    }

    private static bool SameColors(PdfViewerTheme a, PdfViewerTheme b) =>
        a.Background == b.Background && a.Foreground == b.Foreground && a.Muted == b.Muted && a.Line == b.Line && a.Hover == b.Hover
        && a.Accent == b.Accent && a.AccentSoft == b.AccentSoft && a.ToolRow == b.ToolRow && a.Canvas == b.Canvas && a.Danger == b.Danger
        && a.PageShadow == b.PageShadow;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplySystemTheme(force: false);
    }

    protected override void OnSystemColorsChanged(EventArgs e)
    {
        base.OnSystemColorsChanged(e);
        ApplySystemTheme(force: false);
    }

    // ---- layout ----

    private int Scale(int logical) => (int)Math.Round(logical * DeviceDpi / 96.0);

    /// <summary>The width below which the viewer takes its phone layout (logical pixels).</summary>
    public const int CompactWidth = 600;

    protected override void OnLayout(LayoutEventArgs e)
    {
        bool compact = ClientSize.Width > 0 && ClientSize.Width * 96 / Math.Max(1, DeviceDpi) < CompactWidth;
        if (compact != IsCompact)
        {
            IsCompact = compact;
            if (compact)
            {
                _showSidebar = false;
                if (_rightPanel != PdfRightPanel.None)
                    RightPanel = PdfRightPanel.None;
            }
            RebuildChrome();
        }
        base.OnLayout(e);
    }

    private void LayoutBody()
    {
        Rectangle r = _body.ClientRectangle;
        bool sidebar = SidebarVisible;
        bool right = _rightPanel != PdfRightPanel.None;
        Control? panel = _rightPanel == PdfRightPanel.Search ? _searchPanel : _rightPanel == PdfRightPanel.Comments ? _commentsPanel : null;
        _sidebar.Visible = sidebar;
        if (IsCompact)
        {
            // Over the pages.
            PageView.SetBounds(r.X, r.Y, r.Width, r.Height);
            if (sidebar)
            {
                _sidebar.SetBounds(r.X, r.Y, Math.Min(Scale(280), r.Width * 85 / 100), r.Height);
                _sidebar.BringToFront();
            }
            if (panel != null)
            {
                int w = Math.Min(Scale(340), r.Width);
                panel.SetBounds(r.Right - w, r.Y, w, r.Height);
                panel.BringToFront();
            }
            return;
        }
        int left = sidebar ? Math.Min(Scale(_sidebarWidth), r.Width / 2) : 0;
        int rightWidth = right ? Math.Min(Scale(320), r.Width / 2) : 0;
        if (sidebar)
            _sidebar.SetBounds(r.X, r.Y, left, r.Height);
        panel?.SetBounds(r.Right - rightWidth, r.Y, rightWidth, r.Height);
        PageView.SetBounds(r.X + left, r.Y, Math.Max(0, r.Width - left - rightWidth), r.Height);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _zoom?.Dispose();
            if (_ownsDocument)
            {
                PdfDocument? doc = _document;
                Controller.Document = null;
                doc?.Dispose();
                _document = null;
            }
        }
        base.Dispose(disposing);
    }

    /// <summary>The area under the bars: the pages, the sidebar and the panel (laid out by the viewer).</summary>
    private sealed class BodyPanel : Control
    {
        private readonly PdfViewer _viewer;

        public BodyPanel(PdfViewer viewer)
        {
            _viewer = viewer;
            Dock = DockStyle.Fill;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            _viewer.LayoutBody();
        }
    }
}
