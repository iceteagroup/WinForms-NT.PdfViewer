// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using WinFormsNT.PdfViewer;
using PdfEngine;

namespace WinFormsNT.PdfViewer.Tests;

public class ViewerTests
{
    private static string SamplePath => Path.Combine(AppContext.BaseDirectory, "files", "sample.pdf");
    private static int s_forms;

    private static (Form Form, PdfViewer Viewer) Show(Size? size = null, Action<PdfViewer>? configure = null)
    {
        var form = new Form { Text = $"Viewer test {++s_forms}", FormBorderStyle = FormBorderStyle.None, ClientSize = size ?? new Size(1280, 800), StartPosition = FormStartPosition.Manual, Location = new Point(0, 0) };
        var viewer = new PdfViewer { Dock = DockStyle.Fill, ConfirmExternalLinks = false, OpenLinksExternally = false };
        // The tests draw the light preset whatever the machine's color mode.
        viewer.Theme.CopyFrom(PdfViewerTheme.Light);
        configure?.Invoke(viewer);
        form.Controls.Add(viewer);
        form.Show();
        Assert.True(viewer.Open(SamplePath));
        WaitForRendering(viewer);
        return (form, viewer);
    }

    /// <summary>Pumps until the visible pages are rendered at the current zoom.</summary>
    private static void WaitForRendering(PdfViewer viewer)
    {
        Ui.Pump(() => viewer.Controller.GetPaintPages().All(p => p.IsComplete));
        // The thumbnails render after the pages.
        Ui.Pump(() => Enumerable.Range(0, viewer.Controller.PageCount).All(i => viewer.Controller.GetThumbnail(i, 120) != null), 5000);
        viewer.PageView.Invalidate();
        viewer.Sidebar.Thumbnails.Invalidate();
        Ui.Pump();
    }

    private static ChromeItem Item(ChromeBar bar, string name) => bar.Items.First(i => i.Name == name);

    private static bool Has(ChromeBar bar, string name) => bar.Items.Any(i => i.Name == name && i.Visible);

    /// <summary>Clicks an item of a bar with the mouse (as a user does).</summary>
    private static void ClickItem(Form form, ChromeBar bar, ChromeItem item, int dx = 0)
    {
        Assert.True(item.Visible && item.Bounds.Width > 0, $"{item.Name} is shown");
        Point p = Ui.ToWindow(bar, new Point(item.Bounds.X + item.Bounds.Width / 2 + dx, item.Bounds.Y + item.Bounds.Height / 2));
        Ui.WindowOf(form).Click(p.X, p.Y);
        Ui.Pump();
    }

    private static void ClickItem(Form form, ChromeBar bar, string name) => ClickItem(form, bar, Item(bar, name));

    private static void Drag(PdfViewer viewer, Form form, Point from, Point to)
    {
        var window = Ui.WindowOf(form);
        Point a = Ui.ToWindow(viewer.PageView, from), b = Ui.ToWindow(viewer.PageView, to);
        window.MouseMove(a.X, a.Y);
        window.MouseDown(a.X, a.Y);
        for (int i = 1; i <= 8; i++)
            window.MouseMove(a.X + (b.X - a.X) * i / 8, a.Y + (b.Y - a.Y) * i / 8 + (i % 2) * 6);
        window.MouseUp(b.X, b.Y);
        Ui.Pump();
    }

    private static void Click(Form form, Control control, Point at)
    {
        Point p = Ui.ToWindow(control, at);
        Ui.WindowOf(form).Click(p.X, p.Y);
        Ui.Pump();
    }

    private static void Click(PdfViewer viewer, Form form, Point at) => Click(form, viewer.PageView, at);

    private static Point ToView(PdfViewer viewer, int page, PdfPoint point)
    {
        ViewPoint v = viewer.Controller.PageToView(page, point);
        return new Point((int)v.X, (int)v.Y);
    }

    private static Point Center(Rectangle r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    /// <summary>A pixel of a control in a screenshot.</summary>
    private static Color Pixel(Bitmap shot, Control control, Point p)
    {
        Point w = Ui.ToWindow(control, p);
        return shot.GetPixel(w.X, w.Y);
    }

    private static bool Near(Color a, PdfColor b, int tolerance = 12) =>
        Math.Abs(a.R - b.R) <= tolerance && Math.Abs(a.G - b.G) <= tolerance && Math.Abs(a.B - b.B) <= tolerance;

    /// <summary>True when some pixel of an area of a control is near a color.</summary>
    private static bool AnyPixel(Bitmap shot, Control control, Rectangle area, PdfColor color, int tolerance = 12)
    {
        for (int y = area.Top; y < area.Bottom; y++)
            for (int x = area.Left; x < area.Right; x++)
                if (Near(Pixel(shot, control, new Point(x, y)), color, tolerance))
                    return true;
        return false;
    }

    [Fact]
    public void View_mode_shows_the_bar_the_pages_and_the_navigator()
    {
        Ui.Run(() =>
        {
            (Form form, PdfViewer viewer) = Show();
            using (form)
            {
                Assert.Equal(4, viewer.Controller.PageCount);
                Assert.Equal(PdfViewerMode.View, viewer.Mode);
                ChromeBar bar = viewer.Bar;
                Assert.Equal(48, bar.Height);
                foreach (string name in new[] { "Menu", "Sidebar", "Zoom", "Tool.Hand", "Tool.Select", "Tab.View", "Tab.Annotate", "Tab.FillAndSign", "Tab.Redact", "Search", "Comments" })
                    Assert.True(Has(bar, name), name);
                Assert.False(viewer.ToolRow.Visible);
                // Three zones: menu on the left, tabs in the middle, search and comments on the right.
                Assert.True(Item(bar, "Menu").Bounds.X < 20);
                Rectangle tabs = Rectangle.Union(Item(bar, "Tab.View").Bounds, Item(bar, "Tab.Redact").Bounds);
                Assert.InRange(tabs.X + tabs.Width / 2, bar.Width / 2 - 40, bar.Width / 2 + 40);
                Assert.True(Item(bar, "Comments").Bounds.Right > bar.Width - 20);
                Assert.True(((ChromeTab)Item(bar, "Tab.View")).Checked);
                Assert.True(((ChromeButton)Item(bar, "Tool.Select")).Checked);
                Assert.Equal("1", viewer.PageView.PageBox.Text);
                Assert.False(viewer.PageView.NavigatorBounds.IsEmpty);

                Bitmap shot = Ui.Snapshot(form, "01-view");
                // The bar is white, its hairline gray; the View tab is underlined in the accent color.
                Assert.True(Near(Pixel(shot, bar, new Point(bar.Width / 2, 4)), PdfViewerTheme.Light.Background));
                Rectangle view = Item(bar, "Tab.View").Bounds;
                Assert.True(AnyPixel(shot, bar, new Rectangle(view.X, view.Bottom - 10, view.Width, 6), PdfViewerTheme.Light.Accent));
                // The first page is drawn: its title is dark, its background white.
                Rectangle page = Rectangle.Round(new RectangleF(
                    (float)viewer.Controller.GetPageBounds(0).X, (float)viewer.Controller.GetPageBounds(0).Y,
                    (float)viewer.Controller.GetPageBounds(0).Width, (float)viewer.Controller.GetPageBounds(0).Height));
                Color background = Pixel(shot, viewer.PageView, new Point(page.X + 10, page.Y + 10));
                Assert.True(background.R > 245 && background.G > 245 && background.B > 245, $"page background {background}");
                int dark = 0;
                for (int y = page.Y; y < page.Y + page.Height / 8; y++)
                    for (int x = page.X; x < page.X + page.Width / 2; x += 2)
                        if (Pixel(shot, viewer.PageView, new Point(x, y)).GetBrightness() < 0.3f)
                            dark++;
                Assert.True(dark > 50, "the title is drawn");
                // The navigator card is drawn over the pages (white on the canvas).
                Rectangle nav = viewer.PageView.NavigatorBounds;
                Assert.True(Near(Pixel(shot, viewer.PageView, new Point(nav.X + nav.Width / 2, nav.Y + 3)), PdfViewerTheme.Light.Background));
            }
        });
    }

    [Fact]
    public void Navigator_fit_button_and_slider_navigate_and_zoom()
    {
        Ui.Run(() =>
        {
            (Form form, PdfViewer viewer) = Show();
            using (form)
            {
                PdfPageView view = viewer.PageView;
                Click(form, view, Center(view.NextBounds));
                Assert.Equal(1, viewer.Controller.CurrentPageIndex);
                Assert.Equal("2", view.PageBox.Text);
                Click(form, view, Center(view.PrevBounds));
                Assert.Equal(0, viewer.Controller.CurrentPageIndex);
                // The page box: a page number (or label) and Enter.
                view.PageBox.Focus();
                view.PageBox.Text = "4";
                Ui.WindowOf(form).KeyPress(Keys.Enter);
                Ui.Pump();
                Assert.Equal(3, viewer.Controller.CurrentPageIndex);

                // The fit button: fit width and fit page in turn, accent while fitting.
                var zoom = (ChromeZoom)Item(viewer.Bar, "Zoom");
                viewer.Controller.SetZoom(1.5, null);
                Assert.Equal(PdfZoomMode.Custom, viewer.Controller.ZoomMode);
                ClickItem(form, viewer.Bar, zoom, dx: -zoom.Bounds.Width / 2 + 12);
                Assert.Equal(PdfZoomMode.FitWidth, viewer.Controller.ZoomMode);
                ClickItem(form, viewer.Bar, zoom, dx: -zoom.Bounds.Width / 2 + 12);
                Assert.Equal(PdfZoomMode.FitPage, viewer.Controller.ZoomMode);
                Assert.True(viewer.Controller.GetPageBounds(viewer.Controller.CurrentPageIndex).Height <= view.ClientSize.Height);
                ClickItem(form, viewer.Bar, zoom, dx: -zoom.Bounds.Width / 2 + 12);
                Assert.Equal(PdfZoomMode.FitWidth, viewer.Controller.ZoomMode);

                // The slider: a log scale from 10% to 800%, snapping to 100% and the fits; a double click gives 100%.
                Assert.Equal(0.1, ChromeZoom.ToZoom(0), 6);
                Assert.Equal(8, ChromeZoom.ToZoom(1), 6);
                Assert.Equal(2, ChromeZoom.ToZoom(ChromeZoom.ToValue(2)), 6);
                Assert.Equal((1.0, PdfZoomMode.Custom), zoom.Snap(ChromeZoom.ToValue(1.03)));
                Assert.Equal(PdfZoomMode.FitPage, zoom.Snap(ChromeZoom.ToValue(viewer.Controller.GetFitZoom(PdfZoomMode.FitPage))).Mode);
                Rectangle track = zoom.Bounds;
                var window = Ui.WindowOf(form);
                Point end = Ui.ToWindow(viewer.Bar, new Point(track.Right - 6, track.Y + track.Height / 2));
                Point start = Ui.ToWindow(viewer.Bar, new Point(track.X + 52, track.Y + track.Height / 2));
                window.MouseMove(start.X, start.Y);
                window.MouseDown(start.X, start.Y);
                window.MouseMove((start.X + end.X) / 2, start.Y);
                window.MouseMove(end.X, end.Y);
                window.MouseUp(end.X, end.Y);
                Ui.Pump();
                Assert.Equal(PdfZoomMode.Custom, viewer.Controller.ZoomMode);
                Assert.True(viewer.Controller.Zoom > 5, $"zoom {viewer.Controller.Zoom}");
                window.DoubleClick(start.X, start.Y);
                Ui.Pump();
                Assert.Equal(1, viewer.Controller.Zoom, 3);

                // Rotate view (menu).
                viewer.Controller.RotateClockwise();
                Assert.Equal(90, viewer.Controller.Rotation);
            }
        });
    }

    [Fact]
    public void Annotate_mode_highlights_text()
    {
        Ui.Run(() =>
        {
            (Form form, PdfViewer viewer) = Show();
            using (form)
            {
                ClickItem(form, viewer.Bar, "Tab.Annotate");
                Assert.Equal(PdfViewerMode.Annotate, viewer.Mode);
                Assert.True(viewer.ToolRow.Visible);
                Assert.Equal(44, viewer.ToolRow.Height);
                foreach (string name in new[] { "Tool.Highlight", "Tool.Underline", "Tool.StrikeOut", "Tool.Draw", "Tool.Text", "Tool.Note", "Color", "Undo", "Redo", "Delete" })
                    Assert.True(Has(viewer.ToolRow, name), name);
                Assert.False(Has(viewer.ToolRow, "Thickness"));
                Assert.False(Item(viewer.ToolRow, "Undo").Enabled);
                Assert.False(Item(viewer.ToolRow, "Delete").Enabled);

                viewer.Controller.ZoomMode = PdfZoomMode.FitWidth;
                Ui.Pump();
                PdfPage page = viewer.Document!.GetPage(0);
                var hit = page.Find("PDFium renders this page")[0];
                PdfRect line = page.GetTextRects(hit.Start, hit.Count)[0];
                ClickItem(form, viewer.ToolRow, "Tool.Highlight");
                Assert.Equal(PdfTool.Highlight, viewer.Controller.Tool);
                Assert.True(((ChromeButton)Item(viewer.ToolRow, "Tool.Highlight")).Checked);
                double mid = (line.Top + line.Bottom) / 2;
                Drag(viewer, form, ToView(viewer, 0, new PdfPoint(line.Left + 1, mid)), ToView(viewer, 0, new PdfPoint(line.Right - 1, mid)));
                Assert.Equal(PdfAnnotationType.Highlight, page.Annotations[^1].Type);
                Assert.True(Item(viewer.ToolRow, "Undo").Enabled);

                // Draw shows the thickness; a drawing.
                ClickItem(form, viewer.ToolRow, "Tool.Draw");
                Assert.True(Has(viewer.ToolRow, "Thickness"));
                Drag(viewer, form, ToView(viewer, 0, new PdfPoint(80, 250)), ToView(viewer, 0, new PdfPoint(250, 230)));
                Assert.Equal(PdfAnnotationType.Ink, page.Annotations[^1].Type);
                ClickItem(form, viewer.ToolRow, "Tool.Highlight");
                WaitForRendering(viewer);
                Ui.Snapshot(form, "02-annotate");

                // Back to View: the tool row goes, the tool goes back to Select.
                ClickItem(form, viewer.Bar, "Tab.View");
                Assert.False(viewer.ToolRow.Visible);
                Assert.Equal(PdfTool.Select, viewer.Controller.Tool);
            }
        });
    }

    [Fact]
    public void Fill_and_sign_mode_signs_and_stamps()
    {
        Ui.Run(() =>
        {
            (Form form, PdfViewer viewer) = Show();
            using (form)
            {
                ClickItem(form, viewer.Bar, "Tab.FillAndSign");
                Assert.Equal(PdfViewerMode.FillAndSign, viewer.Mode);
                foreach (string name in new[] { "Tool.FormFields", "Tool.Signature", "Tool.Stamp", "Tool.Text", "ChangeSignature", "Undo" })
                    Assert.True(Has(viewer.ToolRow, name), name);
                viewer.Controller.ZoomMode = PdfZoomMode.FitPage;
                PdfPage page = viewer.Document!.GetPage(0);
                viewer.Controller.Signature = PdfSignature.FromName("Jane Doe");
                ClickItem(form, viewer.ToolRow, "Tool.Signature");
                Assert.Equal(PdfTool.Signature, viewer.Controller.Tool);
                Click(viewer, form, ToView(viewer, 0, new PdfPoint(160, 170)));
                Assert.Equal("Signature", page.Annotations[^1].Subject);
                viewer.Controller.StampKind = PdfStampKind.Approved;
                ClickItem(form, viewer.ToolRow, (ChromeButton)Item(viewer.ToolRow, "Tool.Stamp"), dx: -6);
                Assert.Equal(PdfTool.Stamp, viewer.Controller.Tool);
                Click(viewer, form, ToView(viewer, 0, new PdfPoint(420, 260)));
                Assert.Equal(PdfAnnotationType.Stamp, page.Annotations[^1].Type);

                // Form fields: the toggle switches their highlight.
                viewer.GoToPage(1);
                var fields = (ChromeButton)Item(viewer.ToolRow, "Tool.FormFields");
                Assert.True(viewer.Document.Form.HighlightFields);
                Assert.True(fields.Checked);
                ClickItem(form, viewer.ToolRow, fields);
                Assert.False(viewer.Document.Form.HighlightFields);
                Assert.False(fields.Checked);
                ClickItem(form, viewer.ToolRow, fields);
                Assert.True(viewer.Document.Form.HighlightFields);
                viewer.Controller.Tool = PdfTool.Select;
                WaitForRendering(viewer);
                Ui.Snapshot(form, "03-fill-and-sign");
            }
        });
    }

    [Fact]
    public void Redact_mode_marks_and_applies()
    {
        Ui.Run(() =>
        {
            (Form form, PdfViewer viewer) = Show();
            using (form)
            {
                ClickItem(form, viewer.Bar, "Tab.Redact");
                Assert.Equal(PdfTool.Redact, viewer.Controller.Tool);
                Assert.Equal("0 marked", ((ChromeLabel)Item(viewer.ToolRow, "Redact.Marked")).Text);
                Assert.False(Item(viewer.ToolRow, "Redact.Apply").Enabled);
                viewer.Controller.ZoomMode = PdfZoomMode.FitWidth;
                Ui.Pump();
                PdfPage page = viewer.Document!.GetPage(0);
                var secret = page.Find("4111-2222-3333-4444")[0];
                PdfRect r = page.GetTextRects(secret.Start, secret.Count)[0].Inflate(1);
                Drag(viewer, form, ToView(viewer, 0, new PdfPoint(r.Left, r.Top)), ToView(viewer, 0, new PdfPoint(r.Right, r.Bottom)));
                Assert.Single(viewer.Controller.PendingRedactions);

                // Mark text: the select tool, then the selection is marked.
                ClickItem(form, viewer.ToolRow, "Tool.RedactText");
                Assert.Equal(PdfTool.Select, viewer.Controller.Tool);
                Assert.True(((ChromeButton)Item(viewer.ToolRow, "Tool.RedactText")).Checked);
                var hit = page.Find("PDFium renders this page")[0];
                PdfRect line = page.GetTextRects(hit.Start, hit.Count)[0];
                double mid = (line.Top + line.Bottom) / 2;
                Drag(viewer, form, ToView(viewer, 0, new PdfPoint(line.Left + 1, mid)), ToView(viewer, 0, new PdfPoint(line.Right - 1, mid)));
                Assert.True(viewer.Controller.PendingRedactions.Count >= 2);
                Assert.Equal($"{viewer.Controller.PendingRedactions.Count} marked", ((ChromeLabel)Item(viewer.ToolRow, "Redact.Marked")).Text);
                Assert.True(Item(viewer.ToolRow, "Redact.Apply").Enabled);
                viewer.Controller.ClearSelection();
                WaitForRendering(viewer);
                Bitmap shot = Ui.Snapshot(form, "04-redact");
                // Apply redactions is the red button.
                Rectangle apply = Item(viewer.ToolRow, "Redact.Apply").Bounds;
                Assert.True(AnyPixel(shot, viewer.ToolRow, new Rectangle(apply.X + 4, apply.Y + 4, 10, 4), PdfViewerTheme.Light.Danger));

                viewer.Controller.ApplyRedactions();
                Assert.DoesNotContain("4111", page.GetText());
            }
        });
    }

    [Fact]
    public void Search_panel_lists_the_results()
    {
        Ui.Run(() =>
        {
            (Form form, PdfViewer viewer) = Show();
            using (form)
            {
                ClickItem(form, viewer.Bar, "Search");
                Assert.Equal(PdfRightPanel.Search, viewer.RightPanel);
                Assert.True(viewer.SearchPanel.Visible);
                Assert.True(viewer.SearchPanel.SearchBox.Focused);
                viewer.Find("viewer");
                Ui.Pump(() => !viewer.Controller.IsSearching);
                int count = viewer.Controller.SearchResults.Count;
                Assert.True(count >= 4);
                Assert.Equal(count, viewer.SearchPanel.Results.Items.Count);
                viewer.Find("viewer");
                Assert.Equal(1, viewer.Controller.CurrentSearchIndex);
                Assert.Same(viewer.SearchPanel.Results.Items[1], viewer.SearchPanel.Results.SelectedItem);
                // A click on a result shows it.
                ChromeListItem third = viewer.SearchPanel.Results.Items[2];
                Click(form, viewer.SearchPanel.Results, new Point(40, third.Top + third.Height / 2));
                Assert.Equal(2, viewer.Controller.CurrentSearchIndex);
                // The pages are narrower: the panel is on their right.
                Assert.Equal(viewer.SearchPanel.Left, viewer.PageView.Right);
                WaitForRendering(viewer);
                Ui.Snapshot(form, "05-search");

                // Escape closes it.
                viewer.SearchPanel.FocusSearchBox();
                Ui.WindowOf(form).KeyPress(Keys.Escape);
                Ui.Pump();
                Assert.Equal(PdfRightPanel.None, viewer.RightPanel);
            }
        });
    }

    [Fact]
    public void Comments_panel_shows_the_threads()
    {
        Ui.Run(() =>
        {
            (Form form, PdfViewer viewer) = Show();
            using (form)
            {
                ClickItem(form, viewer.Bar, "Comments");
                Assert.Equal(PdfRightPanel.Comments, viewer.RightPanel);
                PdfCommentsPanel panel = viewer.CommentsPanel;
                Assert.True(panel.Count >= 3);
                var items = panel.List.Items;
                Assert.IsType<ChromeListHeader>(items[0]);
                // The reply is under the note it answers, indented.
                int note = items.ToList().FindIndex(i => i.GetType().Name == "CommentItem");
                Assert.True(note > 0);
                ChromeListItem reply = items[note + 1];
                Assert.Equal(1, (int)reply.GetType().GetProperty("Depth")!.GetValue(reply)!);
                // A click shows the comment on its page and selects it.
                ChromeListItem highlight = items.First(i => i.GetType().Name == "CommentItem"
                    && ((PdfAnnotation)i.GetType().GetProperty("Annotation")!.GetValue(i)!).Type == PdfAnnotationType.Highlight);
                Click(form, panel.List, new Point(60, highlight.Top + 16 - 0));
                Assert.Equal(PdfAnnotationType.Highlight, viewer.Controller.SelectedAnnotation?.Type);
                Assert.Same(highlight, panel.List.SelectedItem);
                WaitForRendering(viewer);
                Ui.Snapshot(form, "06-comments");
            }
        });
    }

    [Fact]
    public void Menu_offers_the_document_commands()
    {
        Ui.Run(() =>
        {
            (Form form, PdfViewer viewer) = Show();
            using (form)
            {
                ClickItem(form, viewer.Bar, "Menu");
                ContextMenuStrip? menu = viewer.Bar.LastMenu;
                Assert.NotNull(menu);
                string[] texts = menu!.Items.OfType<ToolStripMenuItem>().Select(i => i.Text!).ToArray();
                Assert.Equal(["Open…", "Save", "Save as…", "Print…", "Page layout", "Rotate view", "Flatten annotations", "Document properties"], texts);
                Assert.False(menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "Save").Enabled);
                var layout = menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "Page layout");
                Assert.Equal(["Single page", "Continuous", "Two pages", "Two pages, continuous", "Cover page"],
                    layout.DropDownItems.OfType<ToolStripMenuItem>().Select(i => i.Text));
                Ui.SnapshotWithPopups(form, "07-menu");
                menu.Close();
                Ui.Pump();

                // Document properties.
                var rows = DocumentPropertiesDialog.GetRows(viewer.Document!, viewer.Strings);
                Assert.Contains(rows, r => r.Name == "Pages" && r.Value == "4");
                Assert.Contains(rows, r => r.Name == "File" && r.Value == "sample.pdf");
                Assert.Contains(rows, r => r.Name == "PDF version" && r.Value.Contains('.'));
                Assert.Contains(rows, r => r.Name == "Page size" && r.Value.Contains("mm"));
            }
        });
    }

    [Fact]
    public void Toolbar_is_configurable()
    {
        Ui.Run(() =>
        {
            int clicks = 0;
            (Form form, PdfViewer viewer) = Show(configure: v =>
            {
                v.Toolbar.TabStyle = PdfTabStyle.Icons;
                v.Toolbar.Features = PdfFeatures.All & ~(PdfFeatures.Tools | PdfFeatures.Comments | PdfFeatures.Print | PdfFeatures.Rotate);
                v.Toolbar.Modes = PdfModes.Annotate | PdfModes.Redact;
                v.Toolbar.Items.Add(new PdfToolbarItem { Id = "share", Text = "Share", Icon = PdfIconSet.Default(PdfIcon.Forward), Zone = PdfToolbarZone.Right, Click = _ => clicks++ });
                v.Toolbar.AddMode("review", "Review", PdfIconSet.Default(PdfIcon.Apply),
                    PdfToolbarItem.ForTool(PdfTool.Highlight),
                    PdfToolbarItem.ForTool(PdfTool.Note),
                    new PdfToolbarItem { Id = "approve", Text = "Approve", Icon = PdfIconSet.Default(PdfIcon.Apply), Click = _ => clicks += 10 });
            });
            using (form)
            {
                ChromeBar bar = viewer.Bar;
                Assert.False(Has(bar, "Tool.Hand"));
                Assert.False(Has(bar, "Comments"));
                Assert.False(Has(bar, "Tab.FillAndSign"));
                Assert.True(((ChromeTab)Item(bar, "Tab.Annotate")).ShowIcon);
                Assert.True(Has(bar, "Tab.review"));
                ClickItem(form, bar, "share");
                Assert.Equal(1, clicks);
                // The application's mode: its tools and its button.
                ClickItem(form, bar, "Tab.review");
                Assert.Equal(PdfViewerMode.Custom, viewer.Mode);
                Assert.Equal("review", viewer.Controller.CustomModeId);
                Assert.True(viewer.ToolRow.Visible);
                ClickItem(form, viewer.ToolRow, "tool:Highlight");
                Assert.Equal(PdfTool.Highlight, viewer.Controller.Tool);
                ClickItem(form, viewer.ToolRow, "approve");
                Assert.Equal(11, clicks);
                // Translated texts.
                viewer.Strings["Mode.Annotate"] = "Kommentieren";
                Assert.Equal("Kommentieren", Item(viewer.Bar, "Tab.Annotate").ToolTip);
                WaitForRendering(viewer);
                Ui.Snapshot(form, "08-configured");

                // No editing: no tabs.
                viewer.AllowEditing = false;
                Assert.False(Has(viewer.Bar, "Tab.View"));
                Assert.Equal(PdfViewerMode.View, viewer.Mode);
                Assert.False(viewer.ToolRow.Visible);
#pragma warning disable CS0618
                viewer.AllowEditing = true;
                viewer.ShowEditToolbar = false;
                Assert.Equal(PdfModes.None, viewer.Toolbar.Modes);
                viewer.ShowEditToolbar = true;
                Assert.Equal(PdfModes.All, viewer.Toolbar.Modes);
#pragma warning restore CS0618
            }
        });
    }

    [Fact]
    public void Dark_theme_with_a_custom_accent()
    {
        Ui.Run(() =>
        {
            var orange = PdfColor.FromRgb(0xF9, 0x73, 0x16);
            (Form form, PdfViewer viewer) = Show(configure: v =>
            {
                v.Theme.CopyFrom(PdfViewerTheme.Dark);
                v.Theme.Accent = orange;
                v.Theme.AccentSoft = PdfColor.FromRgb(0x4A, 0x2C, 0x16);
            });
            using (form)
            {
                ClickItem(form, viewer.Bar, "Tab.Annotate");
                ClickItem(form, viewer.ToolRow, "Tool.Highlight");
                viewer.ShowSidebar = true;
                WaitForRendering(viewer);
                Bitmap shot = Ui.Snapshot(form, "09-dark-accent");
                Assert.True(Near(Pixel(shot, viewer.Bar, new Point(viewer.Bar.Width / 2 + 200, 4)), PdfViewerTheme.Dark.Background));
                Assert.True(Near(Pixel(shot, viewer.ToolRow, new Point(4, 4)), PdfViewerTheme.Dark.ToolRow));
                Rectangle tab = Item(viewer.Bar, "Tab.Annotate").Bounds;
                Assert.True(AnyPixel(shot, viewer.Bar, new Rectangle(tab.X, tab.Bottom - 10, tab.Width, 6), orange));
                Rectangle tool = Item(viewer.ToolRow, "Tool.Highlight").Bounds;
                Assert.True(AnyPixel(shot, viewer.ToolRow, tool, orange, 30));
            }
        });
    }

    [Fact]
    public void Phone_layout()
    {
        Ui.Run(() =>
        {
            (Form form, PdfViewer viewer) = Show(new Size(400, 760));
            using (form)
            {
                Assert.True(viewer.IsCompact);
                ChromeBar bar = viewer.Bar;
                Assert.True(Has(bar, "Menu"));
                Assert.True(Has(bar, "Sidebar"));
                Assert.True(Has(bar, "Modes"));
                Assert.True(Has(bar, "Search"));
                Assert.True(Has(bar, "More"));
                Assert.False(Has(bar, "Zoom"));
                Assert.False(Has(bar, "Tab.View"));
                Assert.False(Has(bar, "Comments"));
                Assert.False(viewer.SidebarVisible);
                // The modes are a drop-down; "&" is escaped so that it is shown, not taken as a mnemonic.
                ContextMenuStrip modes = viewer.BuildModeMenu();
                Assert.Equal(["View", "Annotate", "Fill && Sign", "Redact"], modes.Items.OfType<ToolStripMenuItem>().Select(i => i.Text));
                modes.Dispose();
                viewer.Mode = PdfViewerMode.Annotate;
                Ui.Pump();
                Assert.Equal("Annotate", ((ChromeSelector)Item(bar, "Modes")).Text());
                Assert.True(viewer.ToolRow.Visible);
                // Fit moves into the menu; the ⋯ menu has the comments and the tools.
                ContextMenuStrip main = viewer.BuildMainMenu();
                Assert.Contains(main.Items.OfType<ToolStripMenuItem>(), i => i.Text == "Fit width");
                main.Dispose();
                ContextMenuStrip more = viewer.BuildMoreMenu();
                Assert.Contains(more.Items.OfType<ToolStripMenuItem>(), i => i.Text == "Comments");
                more.Dispose();
                // The tool row scrolls sideways.
                Assert.True(viewer.ToolRow.Items.Last(i => i.Visible).Bounds.Right > viewer.ToolRow.Width);
                WaitForRendering(viewer);
                Ui.Snapshot(form, "10-phone");

                // The sidebar opens over the pages.
                ClickItem(form, bar, "Sidebar");
                Assert.True(viewer.SidebarVisible);
                Assert.Equal(viewer.PageView.Width, viewer.Width);
                WaitForRendering(viewer);
                Ui.Snapshot(form, "11-phone-sidebar");
                Click(viewer, form, new Point(viewer.PageView.Width - 20, 200));
                Assert.False(viewer.SidebarVisible);
            }
        });
    }

    [Fact]
    public void Sidebar_shows_the_outline_and_attachments()
    {
        Ui.Run(() =>
        {
            (Form form, PdfViewer viewer) = Show();
            using (form)
            {
                viewer.Sidebar.CurrentPanel = PdfSidebarPanel.Outline;
                Assert.Equal(5, viewer.Sidebar.Outline.Nodes.Count);
                Assert.Equal("Links", viewer.Sidebar.Outline.Nodes[0].Nodes[0].Text);
                Ui.Snapshot(form, "12-outline");

                viewer.Sidebar.CurrentPanel = PdfSidebarPanel.Attachments;
                Assert.Equal(["readme.txt", "customers.csv"], viewer.Sidebar.AttachmentList.Items.Select(i => ((PdfAttachment)i.GetType().GetProperty("Attachment")!.GetValue(i)!).Name));
                Ui.Snapshot(form, "13-attachments");

                // Without the outline feature, the switch offers pages and attachments.
                viewer.Toolbar.Features &= ~PdfFeatures.Outline;
                viewer.Sidebar.CurrentPanel = PdfSidebarPanel.Outline;
                Assert.NotEqual(PdfSidebarPanel.Outline, viewer.Sidebar.CurrentPanel);
            }
        });
    }

    [Fact]
    public void Form_fields_are_filled_with_clicks_and_typing()
    {
        Ui.Run(() =>
        {
            (Form form, PdfViewer viewer) = Show();
            using (form)
            {
                viewer.GoToPage(1);
                WaitForRendering(viewer);
                // Check box, then the e-mail field.
                Click(viewer, form, ToView(viewer, 1, new PdfPoint(89, 504)));
                Click(viewer, form, ToView(viewer, 1, new PdfPoint(200, 642)));
                Assert.True(viewer.Controller.IsTextFieldFocused);
                foreach (char c in "jane@example.com")
                    viewer.Controller.Char(c, PdfKeyModifiers.None);
                Ui.Pump();
                WaitForRendering(viewer);
                Ui.Snapshot(form, "14-form");
                viewer.Controller.KeyDown(0x1B, PdfKeyModifiers.None);
                PdfPage page = viewer.Document!.GetPage(1);
                Assert.Equal("jane@example.com", page.Annotations.Single(a => a.FieldName == "email").FieldValue);
                Assert.Equal("Yes", page.Annotations.Single(a => a.FieldName == "accept").FieldValue);
            }
        });
    }

    [Fact]
    public void Saves_the_changes()
    {
        Ui.Run(() =>
        {
            (Form form, PdfViewer viewer) = Show(new Size(900, 700));
            using (form)
            {
                viewer.Document!.GetPage(0).AddNote(new PdfPoint(300, 300), "Saved note");
                var stream = new MemoryStream();
                viewer.Save(stream);
                Assert.False(viewer.Document.IsModified);
                using PdfDocument again = PdfDocument.Load(stream.ToArray());
                Assert.Contains(again.GetPage(0).Annotations, a => a.Contents == "Saved note");
            }
        });
    }
}
