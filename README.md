<p align="center">
<a href="https://winforms-nt.org"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/banner/banner-dark.svg"><img src="docs/images/banner/banner-light.svg" alt="WinForms-NT.PdfViewer: PDF in your WinForms app. View, sign, redact. Built on PDFium." width="100%"></picture></a>
</p>

# WinForms-NT.PdfViewer

A PDF viewer control for [WinForms-NT](https://github.com/iceteagroup/WinForms-NT) (Windows Forms on Windows, macOS,
Linux, Android and iOS), built on [PDFium](https://pdfium.googlesource.com/pdfium/) through the bblanchon.PDFium
packages. The same viewer for WPF-NT is in [WPF-NT.PdfViewer](https://github.com/iceteagroup/WPF-NT.PdfViewer); both
share the engine, PdfViewer.Core, from [PdfViewer-NT.Core](https://github.com/iceteagroup/PdfViewer-NT.Core) (the core/ submodule).

It is the PDF viewer used in [WinForms-NT](https://winforms-nt.org).

![The viewer in its Annotate mode](docs/images/viewer.png)

## Features

- **Bar** (48 px, three zones): the menu and the sidebar button, a fit button (fit width and fit page in turn) and a
  zoom slider (10% to 800%, snapping to 100% and the fits; no text to translate), the hand and select tools on the
  left; the **mode tabs** View · Annotate · Fill & Sign · Redact in the middle (text or icons; the application's own
  modes after them); search and comments on the right. Every part can be left out and the application adds its own
  buttons (see [Configuration](#configuration)).
- **Tool row** of the active mode, under the bar: *Annotate*: highlight, underline, strikeout, draw, text, note, the
  color (a palette), the thickness or the font size, undo, redo, delete. *Fill & Sign*: form field highlight,
  signature, stamps (APPROVED, DRAFT, CONFIDENTIAL... or custom, with name and date), text, "Change signature…".
  *Redact*: mark an area, mark text, "{n} marked", clear, **Apply redactions** (the content is removed, not covered;
  after a confirmation). See [EDITING.md](https://github.com/iceteagroup/PdfViewer-NT.Core/blob/main/docs/EDITING.md).
- **Menu**: open, save, save as, print; page layout (single page, continuous, two pages, two pages continuous, cover
  page); rotate view; flatten annotations; document properties (title, author, subject, keywords, creator, producer,
  dates, PDF version, pages, page size, file).
- **Sidebar** (a switch Pages · Outline · Attachments): page thumbnails, the outline, attachments (document
  attachments and file attachment annotations: open, save as; add and remove when editing is allowed).
- **Search panel**: match case, whole words, previous and next (F3, Shift+F3), "2 of 9", the results with the text
  around each hit; a click shows it.
- **Comments panel**: the comments by page, replies indented, with author, date, type and text; a click shows the
  comment; edit and delete.
- **Pages**: rendered in tiles on a background thread at the screen's resolution, sharp at any zoom; a floating page
  navigator (previous, the page box with page labels, "/ N", next); text selection (drag, double click a word, triple
  click a line, Ctrl+A) and copy; links inside the document and to web sites; tooltips with the text of comments.
- **Forms**: text fields, multi-line fields, check boxes, radio buttons, combo boxes and list boxes are filled in
  place (PDFium's form filler), with copy, cut, paste and undo; the values are saved with the document.
- **Themes**: light and dark (after WinForms-NT's color mode), every color replaceable; vector icons drawn at the
  screen's scale, every icon replaceable; every text translatable.
- **Phone layout** (narrower than 600 logical pixels): the modes become a drop-down, the zoom control goes (pinch to
  zoom; the fits are in the menu), a ⋯ menu holds the comments and the rest, the tool row scrolls sideways, the
  sidebar and the panels open over the pages.
- **Touch**: drag to scroll, pinch to zoom, the on-screen keyboard for form fields.

Keyboard: Ctrl+O, Ctrl+S, Ctrl+Shift+S, Ctrl+P, Ctrl+F, F3, Shift+F3, Ctrl+C/X/V, Ctrl+Z/Y, Ctrl+plus/minus/0,
Page Up/Down, Home/End, Delete (the selected annotation), Escape.

<p><img src="docs/images/viewer-search.png" width="430" alt="The search panel"> <img src="docs/images/viewer-dark.png" width="430" alt="The dark theme with an orange accent"> <img src="docs/images/viewer-phone.png" width="150" alt="The phone layout"></p>

## Using it

```csharp
using WinFormsNT.PdfViewer;

var viewer = new PdfViewer { Dock = DockStyle.Fill };
form.Controls.Add(viewer);
viewer.Open("document.pdf");     // asks for the password of encrypted files
```

| Member | |
|---|---|
| Open(path), Open(stream), ShowOpenDialog(), Close() | Opens a document (the file is read into memory) |
| Save(), SaveAs(), Save(stream) | Saves form values, annotations and edits |
| Print(), CreatePrintDocument() | Prints through System.Drawing.Printing (pages rendered at 200 DPI) |
| ShowToolbar, ShowSidebar, SidebarWidth, RightPanel | What is shown |
| AllowEditing | false: a pure viewer (no mode tabs, no flatten, no adding or removing attachments) |
| Mode | The active mode (PdfViewerMode.View, Annotate, FillAndSign, Redact, Custom) |
| Toolbar, Theme, Icons, Strings | What the toolbar offers, its colors, its icons, its texts (below) |
| Find(text), ShowSearch(), ShowDocumentProperties(), Flatten(), ApplyRedactions() | The commands of the chrome |
| OpenLinksExternally, ConfirmExternalLinks, LinkClicked | Web links: opened with the platform's launcher, after a confirmation, or handled by the application |
| Controller | The PdfViewController: zoom, layout, rotation, tool, search, selection, navigation, undo, redaction... |
| Controller.Document | The PdfDocument: pages, text, outline, attachments, annotations, form, editing, Save |
| Sidebar, SearchPanel, CommentsPanel, PageView | The parts (PageView can be used alone) |

ShowEditToolbar is obsolete: the editing tools are the mode tabs (true is Toolbar.Modes = PdfModes.All,
false is PdfModes.None). The tabs show by default.

## Configuration

Toolbar (PdfToolbarOptions, shared with the WPF-NT viewer: the same settings give the same viewer) says what the
toolbar offers; changes apply at once.

```csharp
viewer.Toolbar.Modes = PdfModes.Annotate | PdfModes.FillAndSign;          // no Redact tab
viewer.Toolbar.AnnotateTools = PdfAnnotateTools.Highlight | PdfAnnotateTools.Note;
viewer.Toolbar.Features &= ~(PdfFeatures.Print | PdfFeatures.Attachments); // leave parts out
viewer.Toolbar.TabStyle = PdfTabStyle.Icons;                               // icon tabs, no tab text

// A button of the application on the bar (Left, Right), in a mode's tool row (ToolRow) or in the menu (Menu).
viewer.Toolbar.Items.Add(new PdfToolbarItem
{
    Id = "share", Text = "Share", Icon = PdfIconData.FromSvgPath("M4 12v7h16v-7 M12 3v12 M7 8l5-5 5 5"),
    Zone = PdfToolbarZone.Right, Click = c => Share(c.Document),
});

// A mode of the application: a tab with its own tool row (built-in tools and buttons).
viewer.Toolbar.AddMode("review", "Review", PdfIconSet.Default(PdfIcon.Apply),
    PdfToolbarItem.ForTool(PdfTool.Highlight),
    PdfToolbarItem.ForTool(PdfTool.Note),
    new PdfToolbarItem { Id = "approve", Text = "Approve", Icon = PdfIconSet.Default(PdfIcon.Apply), Click = c => Approve() });
```

PdfFeatures: Menu, Open, Save, Print, Sidebar, Pages, Outline, Attachments, Zoom, Tools,
Search, Comments, PageNavigator, Rotate, PageLayout, Properties (All by default).

**Theme.** Theme starts from PdfViewerTheme.Light or .Dark after WinForms-NT's color mode (and follows it while
the application has not changed a color). Any color can be set; the control redraws:

```csharp
viewer.Theme.Accent = PdfColor.FromRgb(0xF9, 0x73, 0x16);     // the active tab, tool, slider, focus
viewer.Theme.AccentSoft = PdfColor.FromRgb(0xFF, 0xED, 0xD5); // the fill of the active tool
viewer.Theme.CopyFrom(PdfViewerTheme.Dark);                  // a whole preset
```

Colors: Background, Foreground, Muted, Line, Hover, Accent, AccentSoft, ToolRow, Canvas, Danger,
PageShadow.

**Icons.** The icons are vector paths on a 24-unit grid (PdfIcon names them), drawn at the screen's scale. Replace any
with SVG path data (strokes, or fills, several layers with their own colors):

```csharp
viewer.Icons[PdfIcon.Search] = PdfIconData.FromSvgPath("M11 4a7 7 0 1 0 0 14 7 7 0 0 0 0-14z M21 21l-5-5");
viewer.Icons.Reset(PdfIcon.Search);
```

**Texts.** Every text of the chrome has a key (PdfViewerStrings.English lists them with their English text):

```csharp
viewer.Strings["Mode.Annotate"] = "Kommentieren";
viewer.Strings.Load(germanTexts);   // a whole translation
```

The engine can be used without the control (PdfEngine namespace): PdfDocument.Load, PdfRenderer.Render,
PdfPage.GetText, PdfPage.AddMarkup, PdfPage.Redact, PdfDocument.Save...

<p><img src="docs/images/android-view.png" width="260" alt="The demo on Android, phone layout"> <img src="docs/images/android-annotate.png" width="260" alt="The Annotate tools on Android"></p>

## Building

The control references the IceTeaGroup.WinForms-NT package from nuget.org (`WinFormsNTVersion`, default the newest;
NuGet.config has nuget.org only).

The packages are published under the IceTeaGroup.* prefix on nuget.org: this control is IceTeaGroup.WinForms-NT.PdfViewer
(formerly WinFormsNT.PdfViewer) and depends on IceTeaGroup.WinForms-NT (formerly WinForms-NT).

The engine is the core/ submodule ([PdfViewer-NT.Core](https://github.com/iceteagroup/PdfViewer-NT.Core)): clone with --recursive, or run
git submodule update --init in an existing checkout.

```bash
git clone --recursive https://github.com/iceteagroup/WinForms-NT.PdfViewer
cd WinForms-NT.PdfViewer
dotnet test core/tests/PdfViewer.Tests            # the engine and the view controller (34 tests)
dotnet test tests/WinFormsNT.PdfViewer.Tests      # the control, headless; screenshots in bin/.../screenshots
dotnet run --project samples/PdfViewerDemo -- --edit [file.pdf]
dotnet pack src/WinFormsNT.PdfViewer -c Release   # the package IceTeaGroup.WinForms-NT.PdfViewer (WinFormsNT.PdfViewer.nuspec)
```

A release needs passing tests: run `tools/test-release.sh` on Linux with everything committed and merge the record it writes
(`tools/release-tests.txt`) with the pull request. The Publish workflow looks for the record of exactly this source and runs no
tests itself, so any later change needs a new run. A manual run can go without in an emergency ("Publish without
tests"); a tag can not. `--no-record` only runs the tests; `tools/release-tests.sh` lists them.

To move to the latest engine: git submodule update --remote core, then commit core.

PDFium comes from bblanchon.PDFium.Win32, .Linux and .macOS for desktop applications, bblanchon.PDFium.Android
and bblanchon.PDFium.iOS for mobile ones. The package carries the control and PdfViewer.Core.dll, and has a
dependency group per platform, so that each application gets the PDFium build of its platform (an Android application
must not get the Linux one); in iOS applications its build files embed the PDFium framework.

### Android and iOS

WinForms-NT.PdfViewer.Mobile.slnx holds the Android and iOS demos (samples/PdfViewerDemo.Android,
samples/PdfViewerDemo.iOS): the desktop demo's form hosted by WinForms-NT's Android and iOS backends, opening a copy
of the bundled sample.

```bash
dotnet workload install android
dotnet build samples/PdfViewerDemo.Android -p:AndroidSdkDirectory=<sdk>     # an APK for arm64 phones and x64 emulators
adb install -r samples/PdfViewerDemo.Android/bin/Debug/net10.0-android/org.winformsnt.pdfviewer-Signed.apk

dotnet build samples/PdfViewerDemo.iOS -r iossimulator-arm64               # macOS with Xcode and the ios workload
tools/ios-compile-check.sh                                                  # any OS: type-checks the iOS code
```

.github/workflows/ios.yml (started by hand: Actions > iOS > Run workflow) builds the iOS demo on a macOS runner, checks
that the app embeds the PDFium framework, runs it on an iPhone simulator and uploads screenshots and its log. It checks
out iceteagroup/WinForms-NT and the core/ submodule, both public: no token or secret is needed.

The demos reference the projects, not the package: core/build/PdfViewer.Pdfium.targets (imported by
Directory.Build.targets) gives them the PDFium build of their platform. Applications using the package need nothing.


WinForms-NT.PdfViewer.slnx holds the library, the engine (from core/), the demo and the tests: open it in Visual Studio 2026 or later or Rider, or dotnet build WinForms-NT.PdfViewer.slnx / dotnet test WinForms-NT.PdfViewer.slnx.

## Layout

| Path | |
|---|---|
| core | The engine, the [PdfViewer-NT.Core](https://github.com/iceteagroup/PdfViewer-NT.Core) submodule (shared with WPF-NT.PdfViewer): src/PdfViewer.Core (PDFium bindings, document model, tile rendering, view controller), its tests, samples/files/sample.pdf, the PDFium build files, the docs |
| src/WinFormsNT.PdfViewer | The control: PdfViewer, PdfPageView, PdfSidebar, PdfSearchPanel, PdfCommentsPanel, PdfThumbnailList, dialogs; Chrome/ draws the bars, lists and fields |
| samples/PdfViewerDemo | A form with the viewer (DemoForm.cs, shared with the mobile demos) |
| samples/PdfViewerDemo.Android, samples/PdfViewerDemo.iOS | The demo on Android and iOS |
| src/WinFormsNT.PdfViewer/WinFormsNT.PdfViewer.nuspec | The package: the control, PdfViewer.Core.dll, a PDFium dependency group per platform |
| tests | Headless control tests |
| tools/ios-compile-check.sh | Type-checks the iOS demo without macOS |

[ARCHITECTURE.md](https://github.com/iceteagroup/PdfViewer-NT.Core/blob/main/docs/ARCHITECTURE.md) (in PdfViewer-NT.Core) explains how it works.

## Status

Verified on Linux with WinForms-NT's headless platform: the bar and every mode, the menu, the sidebar, the search and
comments panels, the floating navigator, the zoom slider, a configured toolbar, a dark theme with another accent, the
phone layout, form filling, the editing tools, redaction and saving, with screenshots (clicks go through the window
like a user's). Android: the demo's APK builds (Debug and Release) and runs on an Android 14
emulator (x86_64, software emulation): pages rendered sharp at the screen's density, a tap on the toolbar turns the
page, the new toolbar shows its phone layout and the Annotate tools (screenshots above), a tap on a form field opens the on-screen keyboard, scrolls the field above it, and the typed text (and Backspace)
reaches the field. Not yet run on a phone. iOS: the demo's code is type-checked against
the iOS reference assembly, and the PDFium frameworks were checked (dynamic libraries for the device and both simulators,
every function the engine binds, the install name the engine loads); the app has not been built on macOS yet (.github/workflows/ios.yml does it, started by hand). Not yet run on
a real desktop display (Win32, AppKit, SDL3), nor printed on paper; touch and the on-screen keyboard are written but
untested.
Digital (certificate) signatures are planned, not done: see [EDITING.md](https://github.com/iceteagroup/PdfViewer-NT.Core/blob/main/docs/EDITING.md).

## Code of conduct

This project follows the [Contributor Covenant](CODE_OF_CONDUCT.md).

## The NT family

| Project | What it is | Website | Source |
|---|---|---|---|
| SystemDrawing-NT | System.Drawing, fully managed: the drawing engine under the other three | [systemdrawing-nt.org](https://systemdrawing-nt.org) | [iceteagroup/System.Drawing.Managed](https://github.com/iceteagroup/System.Drawing.Managed) |
| WinForms-NT | Windows Forms on every platform | [winforms-nt.org](https://winforms-nt.org) | [iceteagroup/WinForms-NT](https://github.com/iceteagroup/WinForms-NT) |
| WPF-NT | WPF on every platform | [wpf-nt.org](https://wpf-nt.org) | [iceteagroup/WPF-NT](https://github.com/iceteagroup/WPF-NT) |
| MAUI-NT | .NET MAUI on every platform, every control drawn | [maui-nt.org](https://maui-nt.org) | [iceteagroup/MAUI-NT](https://github.com/iceteagroup/MAUI-NT) |

Tools for each framework:

| | WinForms-NT | WPF-NT | MAUI-NT |
|---|---|---|---|
| Visual designer | [WinForms-NT-Designer](https://github.com/iceteagroup/WinForms-NT-Designer) | [WPF-NT-Designer](https://github.com/iceteagroup/WPF-NT-Designer) | [MAUI-NT-Designer](https://github.com/iceteagroup/MAUI-NT-Designer) |
| PDF viewer | **WinForms-NT.PdfViewer** (this repository) | [WPF-NT.PdfViewer](https://github.com/iceteagroup/WPF-NT.PdfViewer) | [MAUI-NT.PdfViewer](https://github.com/iceteagroup/MAUI-NT.PdfViewer) |

Benchmarks of the drawing engine: [SDM-Benchmarks](https://github.com/iceteagroup/SDM-Benchmarks).

## Authors

Created by **Gianluca Pivato** ([Ice Tea Group](https://iceteagroup.com)), developed together with **Claude**
(Anthropic's AI model). See [AUTHORS.md](AUTHORS.md).

## License

MIT, Copyright (c) Ice Tea Group LLC: see [LICENSE.txt](LICENSE.txt). PDFium (BSD-3-Clause and Apache-2.0) and the
bblanchon.PDFium packages (Apache-2.0): see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
