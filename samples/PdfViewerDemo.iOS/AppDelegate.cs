// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.IO;
using System.Windows.Forms;
using System.Windows.Forms.Platform.iOS;
using Foundation;
using UIKit;

namespace PdfViewerDemo;

/// <summary>The iOS entry point: an application delegate hosting the demo form, which opens the bundled sample.</summary>
[Register("AppDelegate")]
public sealed class AppDelegate : WinFormsApplicationDelegate
{
    private static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));

    protected override void OnInitializeApplication() =>
        System.Windows.Forms.Application.SetColorMode(SystemColorMode.System);

    protected override Form CreateMainForm()
    {
        // The app bundle is read-only: a copy in the app's data folder is opened, so that edits can be saved.
        string bundled = NSBundle.MainBundle.PathForResource("sample", "pdf");
        string? path = bundled == null ? null : DemoForm.CopySample(() => File.OpenRead(bundled));
        return new DemoForm(path, edit: true, mobile: true);
    }
}
