[![WinForms-NT.PdfViewer: PDF in your WinForms app. View, sign, redact. Built on PDFium.](https://raw.githubusercontent.com/iceteagroup/WinForms-NT.PdfViewer/main/docs/images/banner/banner-dark.svg)](https://winforms-nt.org)

# WinFormsNT.PdfViewer

**A modern PDF viewer and editor control for [WinForms-NT](https://winforms-nt.org): one Windows Forms control for
Windows, macOS, Linux, Android and iOS, built on Google's PDFium.**

![The PDF viewer in Annotate mode, with page thumbnails and a highlight](../../docs/images/package-hero.png)

Everything is in the package, including the PDFium native library for each platform: nothing is downloaded at run time.

## Features

| | |
|---|---|
| **View** | Sharp tile rendering at any zoom, continuous and two-page layouts, rotation, zoom slider and fit, back and forward |
| **Navigate** | Page thumbnails, outline (bookmarks), attachments, links, page numbers and labels |
| **Search** | Find with match case and whole words; the results listed with their context |
| **Comments** | The annotations of the document in a panel: notes, replies, authors and dates; edit and delete |
| **Fill & Sign** | PDF forms (text, check boxes, radio buttons, combo and list boxes) and drawn or typed signatures |
| **Annotate** | Highlight, underline, strikeout, freehand drawing, typed text, sticky notes and stamps, with undo and redo |
| **Redact** | Mark text or areas, then remove the content for good: text, images and annotations under the marks |
| **Save & print** | Save or save as (full or incremental), flatten, print through `System.Drawing.Printing` |
| **Touch** | A phone layout under 600 pixels, touch scrolling, pinch zoom, the on-screen keyboard in form fields |
| **Your look** | Tabs, tools and features to choose, your own buttons and modes, theme colors, vector icons and texts |

## Get started

```shell
dotnet add package IceTeaGroup.WinForms-NT.PdfViewer --prerelease
```

```csharp
using WinFormsNT.PdfViewer;

var viewer = new PdfViewer { Dock = DockStyle.Fill };
form.Controls.Add(viewer);
viewer.Open("document.pdf");     // asks for the password of encrypted files
```

## Make it yours

```csharp
viewer.Toolbar.Modes = PdfModes.Annotate | PdfModes.FillAndSign;          // the tabs: no Redact
viewer.Toolbar.Features &= ~(PdfFeatures.Print | PdfFeatures.Attachments); // leave parts out
viewer.Toolbar.TabStyle = PdfTabStyle.Icons;                               // icon tabs

viewer.Theme.CopyFrom(PdfViewerTheme.Dark);                                // a preset...
viewer.Theme.Accent = PdfColor.FromRgb(0xF9, 0x73, 0x16);                  // ...and your accent

viewer.Icons[PdfIcon.Search] = PdfIconData.FromSvgPath("M11 4a7 7 0 1 0 0 14 7 7 0 0 0 0-14z M21 21l-5-5");
viewer.Strings["Mode.Annotate"] = "Kommentieren";                         // or Strings.Load(translation)
```

Your own buttons go on the bar, in a tool row or in the menu, and your own modes add tabs with their own tools.

![Dark theme with an orange accent, and the search panel](../../docs/images/package-desktop.png)

## On phones and tablets

The same control on Android and iOS: the mode tabs become a drop-down and the tools a row under the bar.

![The viewer on Android: the phone layout, and the Annotate tools](../../docs/images/package-mobile.png)

## Learn more

- [Documentation and samples](../../README.md): configuration, the engine, building for Android and iOS
- [WinForms-NT](https://winforms-nt.org): Windows Forms on every platform
- The same viewer for WPF-NT: [WpfNt.PdfViewer](https://github.com/iceteagroup/WPF-NT.PdfViewer)
- The engine underneath comes with the package (`PdfViewer.Core.dll`, the `PdfEngine` namespace) and works without the
  control too: load, render, extract text, fill forms, annotate, redact and save. Its source:
  [PdfViewer-NT.Core](https://github.com/iceteagroup/PdfViewer-NT.Core)

PDFium (BSD-3-Clause and Apache-2.0) and the `bblanchon.PDFium` packages (Apache-2.0) keep their own licenses.

Created by Gianluca Pivato (Ice Tea Group), developed together with Claude (Anthropic's AI model). Copyright (c) Ice Tea Group LLC, MIT license.
