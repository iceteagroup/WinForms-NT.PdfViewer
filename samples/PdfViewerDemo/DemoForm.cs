// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using WinFormsNT.PdfViewer;

namespace PdfViewerDemo;

/// <summary>
/// The demo's window: the viewer filling it, a document opened when it is shown. The same form runs on the desktop
/// (Program.cs), on Android (PdfViewerDemo.Android) and on iOS (PdfViewerDemo.iOS).
/// </summary>
public sealed class DemoForm : Form
{
    private readonly string? _path;

    /// <param name="path">The PDF file to open when the form is shown, or null.</param>
    /// <param name="edit">Allows editing: the mode tabs (Annotate, Fill &amp; Sign, Redact). False gives a pure viewer.</param>
    /// <param name="mobile">
    /// Android and iOS: the form fills the screen (no border or title bar, as WinForms-NT's mobile gallery), and the
    /// sidebar starts hidden (its toolbar button shows it); narrow screens get the viewer's phone layout.
    /// </param>
    public DemoForm(string? path, bool edit, bool mobile = false)
    {
        _path = path;
        Text = "PDF Viewer";
        ClientSize = new Size(1200, 800);
        StartPosition = FormStartPosition.CenterScreen;
        Viewer = new PdfViewer { Dock = DockStyle.Fill, AllowEditing = edit };
        Controls.Add(Viewer);
        if (mobile)
        {
            FormBorderStyle = FormBorderStyle.None;
            Viewer.ShowSidebar = false;
        }
        Viewer.DocumentLoaded += (s, e) =>
            Text = Viewer.Document == null ? "PDF Viewer" : $"{Path.GetFileName(Viewer.Document.FileName ?? "")} - PDF Viewer";
    }

    public PdfViewer Viewer { get; }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (_path != null && File.Exists(_path))
            Viewer.Open(_path);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (Viewer.Document?.IsModified != true)
            return;
        DialogResult answer = MessageBox.Show(this, "Save the changes?", Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        if (answer == DialogResult.Cancel || (answer == DialogResult.Yes && !Viewer.Save()))
            e.Cancel = true;
    }

    /// <summary>
    /// Copies a bundled sample into the application's data folder (once) and returns its path: on Android and iOS the
    /// bundled copy is read-only, and the demo saves edits back to the file it opened.
    /// </summary>
    public static string CopySample(Func<Stream> open, string fileName = "sample.pdf")
    {
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(folder))
            folder = Path.GetTempPath();
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, fileName);
        if (!File.Exists(path))
        {
            using Stream source = open();
            using FileStream target = File.Create(path);
            source.CopyTo(target);
        }
        return path;
    }
}
