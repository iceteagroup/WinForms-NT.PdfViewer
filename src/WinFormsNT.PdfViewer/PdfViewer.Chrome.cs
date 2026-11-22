// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using PdfEngine;

namespace WinFormsNT.PdfViewer;

// The bar, the tool rows and the menus, built from Controller.Toolbar (and rebuilt when it, the texts or the layout
// change); their states follow the controller.
public partial class PdfViewer
{
    private readonly ChromeBar _bar;
    private readonly ChromeBar _toolRow;
    private ChromeZoom? _zoom;
    private readonly List<Action> _updaters = new();
    private ChromeLabel? _redactCount;
    private bool _redactTextMode;
    private bool _rebuilding;

    private static class Palette
    {
        public static readonly (string Name, PdfColor Color)[] Markers =
        [
            ("Yellow", PdfColor.FromRgb(255, 226, 64)), ("Green", PdfColor.FromRgb(134, 239, 172)), ("Blue", PdfColor.FromRgb(147, 197, 253)),
            ("Pink", PdfColor.FromRgb(249, 168, 212)), ("Orange", PdfColor.FromRgb(253, 186, 116)),
        ];

        public static readonly (string Name, PdfColor Color)[] Pens =
        [
            ("Red", PdfColor.FromRgb(220, 38, 38)), ("Blue", PdfColor.FromRgb(37, 99, 235)), ("Green", PdfColor.FromRgb(22, 163, 74)), ("Black", PdfColor.Black),
            ("Orange", PdfColor.FromRgb(234, 88, 12)), ("Purple", PdfColor.FromRgb(126, 34, 206)),
        ];
    }

    /// <summary>The bar (for tests and screenshots).</summary>
    internal ChromeBar Bar => _bar;

    /// <summary>The tool row of the active mode.</summary>
    internal ChromeBar ToolRow => _toolRow;

    private bool HasDocument => _document != null;

    private PdfModes EffectiveModes => _allowEditing ? Toolbar.Modes : PdfModes.None;

    private IEnumerable<PdfCustomMode> EffectiveCustomModes => _allowEditing ? Toolbar.CustomModes : [];

    private bool HasTabs => EffectiveModes != PdfModes.None || EffectiveCustomModes.Any();

    /// <summary>The modes offered, in order: View, the built-in ones, the application's.</summary>
    private IEnumerable<(PdfViewerMode Mode, string? Id, string Text, PdfIconData Icon)> Tabs
    {
        get
        {
            yield return (PdfViewerMode.View, null, Strings["Mode.View"], Icons[PdfIcon.Select]);
            PdfModes modes = EffectiveModes;
            if (modes.HasFlag(PdfModes.Annotate))
                yield return (PdfViewerMode.Annotate, null, Strings["Mode.Annotate"], Icons[PdfIcon.Highlight]);
            if (modes.HasFlag(PdfModes.FillAndSign))
                yield return (PdfViewerMode.FillAndSign, null, Strings["Mode.FillAndSign"], Icons[PdfIcon.Signature]);
            if (modes.HasFlag(PdfModes.Redact))
                yield return (PdfViewerMode.Redact, null, Strings["Mode.Redact"], Icons[PdfIcon.RedactArea]);
            foreach (PdfCustomMode custom in EffectiveCustomModes)
                yield return (PdfViewerMode.Custom, custom.Id, custom.Header, custom.Icon ?? Icons[PdfIcon.More]);
        }
    }

    private bool IsCurrent(PdfViewerMode mode, string? id) => Controller.Mode == mode && (mode != PdfViewerMode.Custom || Controller.CustomModeId == id);

    private void SetMode(PdfViewerMode mode, string? id)
    {
        if (mode == PdfViewerMode.Custom && id != null)
            Controller.SetCustomMode(id);
        else
            Controller.Mode = mode;
    }

    private string CurrentModeText => Tabs.FirstOrDefault(t => IsCurrent(t.Mode, t.Id)).Text ?? Strings["Mode.View"];

    internal static PdfIcon IconOf(PdfTool tool) => tool switch
    {
        PdfTool.Pan => PdfIcon.Hand,
        PdfTool.Highlight => PdfIcon.Highlight,
        PdfTool.Underline => PdfIcon.Underline,
        PdfTool.StrikeOut => PdfIcon.StrikeOut,
        PdfTool.Ink => PdfIcon.Draw,
        PdfTool.Text => PdfIcon.Text,
        PdfTool.Note => PdfIcon.Note,
        PdfTool.Stamp => PdfIcon.Stamp,
        PdfTool.Signature => PdfIcon.Signature,
        PdfTool.Redact => PdfIcon.RedactArea,
        _ => PdfIcon.Select,
    };

    private static string KeyOf(PdfTool tool) => tool switch
    {
        PdfTool.Pan => "Tool.Hand",
        PdfTool.Ink => "Tool.Draw",
        PdfTool.Redact => "Tool.RedactArea",
        _ => "Tool." + tool,
    };

    // ---- building ----

    /// <summary>Builds the bar and the tool row again (options, texts, layout or editing changed).</summary>
    private void RebuildChrome()
    {
        if (_rebuilding)
            return;
        _rebuilding = true;
        try
        {
            // A mode that is no longer offered goes back to View.
            if (!Tabs.Any(t => IsCurrent(t.Mode, t.Id)))
                Controller.Mode = PdfViewerMode.View;
            _updaters.Clear();
            BuildBar();
            BuildToolRow();
            PageView.ShowPageNavigator = Toolbar.Has(PdfFeatures.PageNavigator);
            _body.PerformLayout();
            UpdateStates();
        }
        finally
        {
            _rebuilding = false;
        }
    }

    private ChromeButton Button(PdfIcon icon, string key, Action click, Func<bool>? isChecked = null, Func<bool>? isEnabled = null, string? shortcut = null)
    {
        var button = new ChromeButton(() => Icons[icon], Strings[key] + (shortcut != null ? $" ({shortcut})" : string.Empty), _ => click()) { Name = key };
        _updaters.Add(() =>
        {
            if (isChecked != null)
                button.Checked = isChecked();
            if (isEnabled != null)
                button.Enabled = isEnabled();
        });
        return button;
    }

    private ChromeButton ToolButton(PdfTool tool, Func<PdfIconData>? icon = null, string? text = null)
    {
        var button = new ChromeButton(icon ?? (() => Icons[IconOf(tool)]), text ?? Strings[KeyOf(tool)], _ =>
        {
            _redactTextMode = false;
            Controller.Tool = Controller.Tool == tool && tool != PdfTool.Select ? PdfTool.Select : tool;
        }) { Name = KeyOf(tool) };
        _updaters.Add(() =>
        {
            button.Checked = Controller.Tool == tool && !(_redactTextMode && tool == PdfTool.Select);
            button.Enabled = HasDocument;
        });
        return button;
    }

    private ChromeButton AppButton(PdfToolbarItem item)
    {
        if (item.Tool is PdfTool tool)
        {
            ChromeButton b = ToolButton(tool, item.Icon != null ? () => item.Icon : null, item.Text.Length > 0 ? item.Text : null);
            b.Name = item.Id;
            return b;
        }
        var button = new ChromeButton(() => item.Icon ?? Icons[PdfIcon.More], item.Text, _ => item.Click?.Invoke(Controller)) { Name = item.Id };
        _updaters.Add(() => button.Enabled = item.IsEnabled);
        return button;
    }

    /// <summary>Adds groups of items to a zone with separators between the non-empty ones.</summary>
    private static void AddGroups(ChromeBar bar, ChromeZone zone, params IEnumerable<ChromeItem>[] groups)
    {
        bool first = true;
        foreach (IEnumerable<ChromeItem> group in groups)
        {
            var items = group.ToList();
            if (items.Count == 0)
                continue;
            if (!first)
                bar.Add(new ChromeSeparator(), zone);
            first = false;
            foreach (ChromeItem item in items)
                bar.Add(item, zone);
        }
    }

    private void BuildBar()
    {
        _bar.Clear();
        _zoom?.Dispose();
        _zoom = null;
        PdfToolbarOptions o = Toolbar;
        var nav = new List<ChromeItem>();
        if (o.Has(PdfFeatures.Menu))
            nav.Add(Button(PdfIcon.Menu, "Menu", () => ShowMainMenu()));
        if (o.Has(PdfFeatures.Sidebar) && _sidebar.HasPanels)
            nav.Add(Button(PdfIcon.Sidebar, "Sidebar", () => ShowSidebar = !SidebarVisible, () => SidebarVisible));
        var appLeft = o.Items.Where(i => i.Zone == PdfToolbarZone.Left).Select(AppButton).Cast<ChromeItem>().ToList();
        var appRight = o.Items.Where(i => i.Zone == PdfToolbarZone.Right).Select(AppButton).Cast<ChromeItem>().ToList();
        var right = new List<ChromeItem>();
        if (o.Has(PdfFeatures.Search))
            right.Add(Button(PdfIcon.Search, "Search", () => ToggleRightPanel(PdfRightPanel.Search), () => _rightPanel == PdfRightPanel.Search, () => HasDocument, "Ctrl+F"));

        if (IsCompact)
        {
            AddGroups(_bar, ChromeZone.Left, nav);
            if (HasTabs)
                _bar.Add(new ChromeSelector(() => CurrentModeText, s => ShowModeMenu(s)) { Name = "Modes" }, ChromeZone.Center);
            bool more = o.Has(PdfFeatures.Comments) || o.Has(PdfFeatures.Tools) || appLeft.Count > 0 || appRight.Count > 0;
            if (more)
                right.Add(Button(PdfIcon.More, "More", () => ShowMoreMenu()));
            AddGroups(_bar, ChromeZone.Right, right);
            return;
        }

        var zoom = new List<ChromeItem>();
        if (o.Has(PdfFeatures.Zoom))
        {
            _zoom = new ChromeZoom(Controller) { Name = "Zoom" };
            _updaters.Add(() => _zoom.Enabled = HasDocument);
            zoom.Add(_zoom);
        }
        var tools = new List<ChromeItem>();
        if (o.Has(PdfFeatures.Tools))
        {
            tools.Add(ToolButton(PdfTool.Pan));
            tools.Add(ToolButton(PdfTool.Select));
        }
        AddGroups(_bar, ChromeZone.Left, nav, zoom, tools, appLeft);
        if (HasTabs)
        {
            foreach ((PdfViewerMode mode, string? id, string text, PdfIconData icon) in Tabs)
            {
                var tab = new ChromeTab(text, () => icon, () => SetMode(mode, id)) { ShowIcon = o.TabStyle == PdfTabStyle.Icons, Name = "Tab." + (id ?? mode.ToString()) };
                if (tab.ShowIcon)
                    tab.ToolTip = text;
                _updaters.Add(() =>
                {
                    tab.Checked = IsCurrent(mode, id);
                    tab.Enabled = mode == PdfViewerMode.View || HasDocument;
                });
                _bar.Add(tab, ChromeZone.Center);
            }
        }
        if (o.Has(PdfFeatures.Comments))
            right.Add(Button(PdfIcon.Comments, "Comments", () => ToggleRightPanel(PdfRightPanel.Comments), () => _rightPanel == PdfRightPanel.Comments, () => HasDocument));
        AddGroups(_bar, ChromeZone.Right, appRight, right);
    }

    private void ToggleRightPanel(PdfRightPanel panel)
    {
        if (_rightPanel == panel)
            RightPanel = PdfRightPanel.None;
        else if (panel == PdfRightPanel.Search)
            ShowSearch();
        else
            RightPanel = panel;
    }

    private void BuildToolRow()
    {
        _toolRow.Clear();
        _redactCount = null;
        PdfViewController c = Controller;
        var appItems = Toolbar.Items.Where(i => i.Zone == PdfToolbarZone.ToolRow && i.Mode == c.Mode && c.Mode != PdfViewerMode.Custom).Select(AppButton).Cast<ChromeItem>().ToList();
        var history = new List<ChromeItem>
        {
            Button(PdfIcon.Undo, "Undo", c.Undo, isEnabled: () => c.CanUndo, shortcut: "Ctrl+Z"),
            Button(PdfIcon.Redo, "Redo", c.Redo, isEnabled: () => c.CanRedo, shortcut: "Ctrl+Y"),
            Button(PdfIcon.Delete, "Delete", c.DeleteSelectedAnnotation, isEnabled: () => c.SelectedAnnotation != null, shortcut: "Del"),
        };
        foreach (ChromeButton b in history.Cast<ChromeButton>())
        {
            string key = b.Name;
            _updaters.Add(() =>
            {
                if (key == "Undo")
                    b.ToolTip = (c.CanUndo ? $"{Strings["Undo"]} {c.UndoDescription}" : Strings["Undo"]) + " (Ctrl+Z)";
                else if (key == "Redo")
                    b.ToolTip = (c.CanRedo ? $"{Strings["Redo"]} {c.RedoDescription}" : Strings["Redo"]) + " (Ctrl+Y)";
            });
        }
        switch (c.Mode)
        {
            case PdfViewerMode.Annotate:
            {
                PdfAnnotateTools t = Toolbar.AnnotateTools;
                var marks = new List<ChromeItem>();
                if (t.HasFlag(PdfAnnotateTools.Highlight)) marks.Add(ToolButton(PdfTool.Highlight));
                if (t.HasFlag(PdfAnnotateTools.Underline)) marks.Add(ToolButton(PdfTool.Underline));
                if (t.HasFlag(PdfAnnotateTools.StrikeOut)) marks.Add(ToolButton(PdfTool.StrikeOut));
                var shapes = new List<ChromeItem>();
                if (t.HasFlag(PdfAnnotateTools.Draw)) shapes.Add(ToolButton(PdfTool.Ink));
                if (t.HasFlag(PdfAnnotateTools.Text)) shapes.Add(ToolButton(PdfTool.Text));
                if (t.HasFlag(PdfAnnotateTools.Note)) shapes.Add(ToolButton(PdfTool.Note));
                var style = new List<ChromeItem>();
                if (marks.Count + shapes.Count > 0)
                {
                    var swatch = new ChromeSwatch(() => ChromePainter.ToColor(StyleColor), s => ShowColorMenu(s), Strings["Tool.Color"]) { Name = "Color" };
                    var width = new ChromeChip(() => $"{c.InkWidth:0.#} pt", chip => ShowSizeMenu(chip, [1, 2, 3, 5, 8], () => c.InkWidth, v => c.InkWidth = v), Strings["Tool.Thickness"], line: true) { Name = "Thickness" };
                    var size = new ChromeChip(() => $"{c.TextSize:0.#} pt", chip => ShowSizeMenu(chip, [8, 10, 12, 14, 18, 24, 36], () => c.TextSize, v => c.TextSize = v), Strings["Tool.FontSize"], line: false) { Name = "FontSize" };
                    _updaters.Add(() =>
                    {
                        swatch.Enabled = HasDocument;
                        width.Visible = c.Tool == PdfTool.Ink;
                        size.Visible = c.Tool == PdfTool.Text;
                    });
                    style.AddRange([swatch, width, size]);
                }
                AddGroups(_toolRow, ChromeZone.Center, marks, shapes, style, history, appItems);
                break;
            }
            case PdfViewerMode.FillAndSign:
            {
                PdfSignTools t = Toolbar.SignTools;
                var fields = new List<ChromeItem>();
                if (t.HasFlag(PdfSignTools.FormFieldHighlight))
                    fields.Add(Button(PdfIcon.FormFields, "Tool.FormFields", () =>
                    {
                        if (_document != null)
                            _document.Form.HighlightFields = !_document.Form.HighlightFields;
                        PageView.Invalidate();
                        UpdateStates();
                    }, () => _document?.Form.HighlightFields == true, () => HasDocument));
                var sign = new List<ChromeItem>();
                if (t.HasFlag(PdfSignTools.Signature))
                {
                    ChromeButton signature = ToolButton(PdfTool.Signature);
                    signature.Click = _ =>
                    {
                        if (c.Tool == PdfTool.Signature)
                            c.Tool = PdfTool.Select;
                        else if (c.Signature != null || AskSignature())
                            c.Tool = PdfTool.Signature;
                    };
                    sign.Add(signature);
                }
                if (t.HasFlag(PdfSignTools.Stamp))
                {
                    ChromeButton stamp = ToolButton(PdfTool.Stamp);
                    stamp.DropDown = b => ShowStampMenu(b);
                    sign.Add(stamp);
                }
                if (t.HasFlag(PdfSignTools.Text))
                    sign.Add(ToolButton(PdfTool.Text));
                var change = new List<ChromeItem>();
                if (t.HasFlag(PdfSignTools.Signature))
                {
                    var b = new ChromeTextButton(Strings["Tool.ChangeSignature"], () =>
                    {
                        if (AskSignature())
                            c.Tool = PdfTool.Signature;
                    }) { Name = "ChangeSignature" };
                    _updaters.Add(() => b.Enabled = HasDocument);
                    change.Add(b);
                }
                AddGroups(_toolRow, ChromeZone.Center, fields, sign, change, history, appItems);
                break;
            }
            case PdfViewerMode.Redact:
            {
                ChromeButton area = ToolButton(PdfTool.Redact);
                var text = new ChromeButton(() => Icons[PdfIcon.RedactText], Strings["Tool.RedactText"], _ =>
                {
                    if (c.HasSelection)
                        c.MarkSelectionForRedaction();
                    else
                    {
                        _redactTextMode = !(_redactTextMode && c.Tool == PdfTool.Select);
                        c.Tool = _redactTextMode ? PdfTool.Select : PdfTool.Redact;
                    }
                    UpdateStates();
                }) { Name = "Tool.RedactText" };
                _updaters.Add(() =>
                {
                    text.Checked = _redactTextMode && c.Tool == PdfTool.Select;
                    text.Enabled = HasDocument;
                });
                _redactCount = new ChromeLabel(string.Empty) { Name = "Redact.Marked" };
                var clear = new ChromeTextButton(Strings["Redact.Clear"], c.ClearPendingRedactions) { Name = "Redact.Clear" };
                var apply = new ChromeTextButton(Strings["Redact.Apply"], ApplyRedactions, danger: true, icon: () => Icons[PdfIcon.Apply]) { Name = "Redact.Apply" };
                _updaters.Add(() => clear.Enabled = apply.Enabled = c.PendingRedactions.Count > 0);
                AddGroups(_toolRow, ChromeZone.Center, [area, text], [_redactCount, clear, apply], appItems);
                break;
            }
            case PdfViewerMode.Custom:
            {
                PdfCustomMode? mode = Toolbar.CustomModes.FirstOrDefault(m => m.Id == c.CustomModeId);
                if (mode != null)
                    AddGroups(_toolRow, ChromeZone.Center, mode.Items.Select(AppButton).Cast<ChromeItem>().ToList());
                break;
            }
        }
        UpdateToolRowTexts();
        UpdateToolRowVisibility();
    }

    private bool AskSignature()
    {
        if (SignatureDialog.Ask(this) is not PdfSignature sig)
            return false;
        Controller.Signature = sig;
        return true;
    }

    /// <summary>The color the swatch shows and sets: the active tool's (highlight when no colored tool is active).</summary>
    private PdfColor StyleColor
    {
        get
        {
            PdfViewController c = Controller;
            return c.Tool switch
            {
                PdfTool.Underline => c.UnderlineColor,
                PdfTool.StrikeOut => c.StrikeOutColor,
                PdfTool.Ink => c.InkColor,
                PdfTool.Text => c.TextColor,
                _ => c.HighlightColor,
            };
        }
        set
        {
            PdfViewController c = Controller;
            switch (c.Tool)
            {
                case PdfTool.Underline: c.UnderlineColor = value; break;
                case PdfTool.StrikeOut: c.StrikeOutColor = value; break;
                case PdfTool.Ink: c.InkColor = value; break;
                case PdfTool.Text: c.TextColor = value; break;
                default: c.HighlightColor = value; break;
            }
            _toolRow.Invalidate();
        }
    }

    private void UpdateToolRowVisibility()
    {
        bool visible = _showToolbar && Controller.Mode != PdfViewerMode.View && _toolRow.Items.Any();
        if (_toolRow.Visible != visible)
            _toolRow.Visible = visible;
    }

    private void UpdateToolRowTexts()
    {
        if (_redactCount != null)
        {
            _redactCount.Text = string.Format(Strings["Redact.Marked"], Controller.PendingRedactions.Count);
            _redactCount.Strong = Controller.PendingRedactions.Count > 0;
            _toolRow.Relayout();
        }
        UpdateStates();
    }

    /// <summary>Updates the checked and enabled states of the bar and the tool row.</summary>
    private void UpdateStates()
    {
        foreach (Action update in _updaters)
            update();
        _bar.Relayout();
        _toolRow.Relayout();
    }

    private void OnToolChanged()
    {
        if (Controller.Tool != PdfTool.Select)
            _redactTextMode = false;
        UpdateStates();
    }

    private void OnModeChanged()
    {
        if (Controller.Mode != PdfViewerMode.Redact)
            _redactTextMode = false;
        _updaters.Clear();
        BuildBar();
        BuildToolRow();
        UpdateStates();
    }

    // ---- menus ----

    private ContextMenuStrip NewMenu()
    {
        var menu = new ContextMenuStrip
        {
            Renderer = new ChromeMenuRenderer(() => Theme),
            ShowImageMargin = true,
            ImageScalingSize = new Size(Scale(18), Scale(18)),
            Padding = new Padding(Scale(4)),
        };
        menu.Closed += (s, e) => BeginInvoke(menu.Dispose);
        return menu;
    }

    private Image? MenuIcon(PdfIconData? icon) =>
        icon == null ? null : ChromePainter.IconBitmap(icon, 18, ChromePainter.ToColor(Theme.Foreground), DeviceDpi / 96f * RenderScale.Of(this));

    private ToolStripMenuItem MenuItem(string text, PdfIconData? icon, Action? click, string? shortcut = null, bool isChecked = false, bool enabled = true)
    {
        // Texts come from Strings, not with mnemonics: "Fill & Sign" keeps its "&".
        var item = new ToolStripMenuItem(text.Replace("&", "&&"), MenuIcon(icon)) { Checked = isChecked, Enabled = enabled, Padding = new Padding(0, Scale(3), 0, Scale(3)) };
        if (shortcut != null)
            item.ShortcutKeyDisplayString = shortcut;
        if (click != null)
            item.Click += (s, e) => click();
        return item;
    }

    private static void AddSection(ContextMenuStrip menu, IEnumerable<ToolStripItem> items)
    {
        var list = items.ToList();
        if (list.Count == 0)
            return;
        if (menu.Items.Count > 0)
            menu.Items.Add(new ToolStripSeparator());
        menu.Items.AddRange(list.ToArray());
    }

    /// <summary>The main menu: file commands, page layout, rotation, fit (phone), flatten, properties, the application's items.</summary>
    internal ContextMenuStrip BuildMainMenu()
    {
        PdfToolbarOptions o = Toolbar;
        PdfViewController c = Controller;
        ContextMenuStrip menu = NewMenu();
        var file = new List<ToolStripItem>();
        if (o.Has(PdfFeatures.Open))
            file.Add(MenuItem(Strings["Menu.Open"], Icons[PdfIcon.Open], () => ShowOpenDialog(), "Ctrl+O"));
        if (o.Has(PdfFeatures.Save))
        {
            file.Add(MenuItem(Strings["Menu.Save"], Icons[PdfIcon.Save], () => Save(), "Ctrl+S", enabled: _document?.IsModified == true));
            file.Add(MenuItem(Strings["Menu.SaveAs"], Icons[PdfIcon.SaveAs], () => SaveAs(), "Ctrl+Shift+S", enabled: HasDocument));
        }
        if (o.Has(PdfFeatures.Print))
            file.Add(MenuItem(Strings["Menu.Print"], Icons[PdfIcon.Print], Print, "Ctrl+P", enabled: HasDocument));
        AddSection(menu, file);

        var view = new List<ToolStripItem>();
        if (IsCompact && o.Has(PdfFeatures.Zoom))
        {
            view.Add(MenuItem(Strings["Zoom.FitWidth"], Icons[PdfIcon.FitWidth], () => c.ZoomMode = PdfZoomMode.FitWidth, isChecked: c.ZoomMode == PdfZoomMode.FitWidth, enabled: HasDocument));
            view.Add(MenuItem(Strings["Zoom.FitPage"], Icons[PdfIcon.FitPage], () => c.ZoomMode = PdfZoomMode.FitPage, isChecked: c.ZoomMode == PdfZoomMode.FitPage, enabled: HasDocument));
        }
        if (o.Has(PdfFeatures.PageLayout))
        {
            ToolStripMenuItem layout = MenuItem(Strings["Menu.PageLayout"], Icons[PdfIcon.TwoPages], null, enabled: HasDocument);
            foreach ((PdfPageLayout l, string key) in new[] { (PdfPageLayout.SinglePage, "Menu.SinglePage"), (PdfPageLayout.Continuous, "Menu.Continuous"),
                         (PdfPageLayout.TwoPage, "Menu.TwoPages"), (PdfPageLayout.TwoPageContinuous, "Menu.TwoPagesContinuous") })
                layout.DropDownItems.Add(MenuItem(Strings[key], null, () => c.Layout = l, isChecked: c.Layout == l));
            layout.DropDownItems.Add(new ToolStripSeparator());
            layout.DropDownItems.Add(MenuItem(Strings["Menu.CoverPage"], null, () => c.ShowCoverPage = !c.ShowCoverPage, isChecked: c.ShowCoverPage));
            if (layout.DropDown is ToolStripDropDownMenu dd)
            {
                dd.Renderer = new ChromeMenuRenderer(() => Theme);
                dd.Padding = new Padding(Scale(4));
            }
            view.Add(layout);
        }
        if (o.Has(PdfFeatures.Rotate))
            view.Add(MenuItem(Strings["Menu.RotateView"], Icons[PdfIcon.Rotate], c.RotateClockwise, enabled: HasDocument));
        AddSection(menu, view);

        var doc = new List<ToolStripItem>();
        if (CanEdit)
            doc.Add(MenuItem(Strings["Menu.Flatten"], Icons[PdfIcon.Flatten], Flatten));
        if (o.Has(PdfFeatures.Properties))
            doc.Add(MenuItem(Strings["Menu.Properties"], Icons[PdfIcon.Properties], ShowDocumentProperties, enabled: HasDocument));
        AddSection(menu, doc);
        AddSection(menu, o.Items.Where(i => i.Zone == PdfToolbarZone.Menu)
            .Select(i => (ToolStripItem)MenuItem(i.Text, i.Icon, () => i.Click?.Invoke(c), enabled: i.IsEnabled)));
        return menu;
    }

    private void ShowMainMenu()
    {
        ChromeItem? anchor = _bar.Items.FirstOrDefault(i => i.Name == "Menu");
        if (anchor != null)
            _bar.ShowMenu(BuildMainMenu(), anchor);
    }

    /// <summary>The phone layout's ⋯ menu: comments, the tools, the application's bar items.</summary>
    internal ContextMenuStrip BuildMoreMenu()
    {
        PdfToolbarOptions o = Toolbar;
        PdfViewController c = Controller;
        ContextMenuStrip menu = NewMenu();
        if (o.Has(PdfFeatures.Comments))
            AddSection(menu, [MenuItem(Strings["Comments"], Icons[PdfIcon.Comments], () => ToggleRightPanel(PdfRightPanel.Comments), isChecked: _rightPanel == PdfRightPanel.Comments, enabled: HasDocument)]);
        if (o.Has(PdfFeatures.Tools))
            AddSection(menu,
            [
                MenuItem(Strings["Tool.Hand"], Icons[PdfIcon.Hand], () => c.Tool = PdfTool.Pan, isChecked: c.Tool == PdfTool.Pan),
                MenuItem(Strings["Tool.Select"], Icons[PdfIcon.Select], () => c.Tool = PdfTool.Select, isChecked: c.Tool == PdfTool.Select),
            ]);
        AddSection(menu, o.Items.Where(i => i.Zone is PdfToolbarZone.Left or PdfToolbarZone.Right)
            .Select(i => (ToolStripItem)MenuItem(i.Text, i.Icon, () =>
            {
                if (i.Tool is PdfTool t)
                    c.Tool = t;
                else
                    i.Click?.Invoke(c);
            }, enabled: i.IsEnabled)));
        return menu;
    }

    private void ShowMoreMenu()
    {
        ChromeItem? anchor = _bar.Items.FirstOrDefault(i => i.Name == "More");
        if (anchor != null)
        {
            ContextMenuStrip menu = BuildMoreMenu();
            menu.Renderer = new ChromeMenuRenderer(() => Theme);
            menu.Show(_bar, new Point(anchor.Bounds.Right - menu.PreferredSize.Width, anchor.Bounds.Bottom + Scale(4)));
        }
    }

    /// <summary>The phone layout's mode drop-down.</summary>
    internal ContextMenuStrip BuildModeMenu()
    {
        ContextMenuStrip menu = NewMenu();
        foreach ((PdfViewerMode mode, string? id, string text, PdfIconData icon) in Tabs)
            menu.Items.Add(MenuItem(text, icon, () => SetMode(mode, id), isChecked: IsCurrent(mode, id), enabled: mode == PdfViewerMode.View || HasDocument));
        return menu;
    }

    private void ShowModeMenu(ChromeSelector selector) => _bar.ShowMenu(BuildModeMenu(), selector);

    private void ShowColorMenu(ChromeItem under)
    {
        PdfViewController c = Controller;
        ContextMenuStrip menu = NewMenu();
        var colors = c.Tool is PdfTool.Underline or PdfTool.StrikeOut or PdfTool.Ink or PdfTool.Text ? Palette.Pens : Palette.Markers;
        PdfColor current = StyleColor;
        foreach ((string name, PdfColor color) in colors)
        {
            var image = new Bitmap(Scale(18), Scale(18));
            using (Graphics g = Graphics.FromImage(image))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var brush = new SolidBrush(ChromePainter.ToColor(color));
                g.FillEllipse(brush, 1, 1, image.Width - 2, image.Height - 2);
            }
            var item = new ToolStripMenuItem(Strings.Get("Color." + name, name), image) { Checked = current.R == color.R && current.G == color.G && current.B == color.B };
            item.Click += (s, e) => StyleColor = color;
            menu.Items.Add(item);
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuItem(Strings.Get("Color.More", "More colors…"), null, () =>
        {
            PdfColor now = StyleColor;
            using var dialog = new ColorDialog { Color = Color.FromArgb(now.R, now.G, now.B), FullOpen = true };
            if (dialog.ShowDialog(this) == DialogResult.OK)
                StyleColor = PdfColor.FromRgb(dialog.Color.R, dialog.Color.G, dialog.Color.B);
        }));
        _toolRow.ShowMenu(menu, under);
    }

    private void ShowSizeMenu(ChromeItem under, double[] sizes, Func<double> get, Action<double> set)
    {
        ContextMenuStrip menu = NewMenu();
        foreach (double size in sizes)
            menu.Items.Add(MenuItem($"{size:0.#} pt", null, () =>
            {
                set(size);
                _toolRow.Relayout();
            }, isChecked: Math.Abs(get() - size) < 0.01));
        _toolRow.ShowMenu(menu, under);
    }

    private void ShowStampMenu(ChromeItem under)
    {
        PdfViewController c = Controller;
        ContextMenuStrip menu = NewMenu();
        foreach (PdfStampKind kind in Enum.GetValues<PdfStampKind>())
        {
            string text = kind == PdfStampKind.Custom ? Strings.Get("Stamp.Custom", "Custom…") : PdfPage.GetStampText(kind);
            menu.Items.Add(MenuItem(text, null, () =>
            {
                if (kind == PdfStampKind.Custom)
                {
                    string? custom = TextPromptDialog.Ask(this, Strings.Get("Stamp.CustomTitle", "Custom stamp"), Strings.Get("Stamp.CustomPrompt", "Text of the stamp:"), c.CustomStampText);
                    if (string.IsNullOrWhiteSpace(custom))
                        return;
                    c.CustomStampText = custom.Trim().ToUpperInvariant();
                }
                c.StampKind = kind;
                c.Tool = PdfTool.Stamp;
            }, isChecked: kind == c.StampKind));
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuItem(Strings.Get("Stamp.WithDate", "With name and date"), null, () => c.StampWithDate = !c.StampWithDate, isChecked: c.StampWithDate));
        _toolRow.ShowMenu(menu, under);
    }
}
