// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms;
using System.Windows.Forms.Platform.Android;
using Android.App;
using Android.Content.PM;

namespace PdfViewerDemo;

/// <summary>The Android entry point: an activity hosting the demo form, which opens the bundled sample.</summary>
[Activity(Label = "PDF Viewer", MainLauncher = true, Theme = "@android:style/Theme.Material.Light.NoActionBar",
    ConfigurationChanges = WinFormsActivity.HandledConfigurationChanges, LaunchMode = LaunchMode.SingleTop)]
public sealed class MainActivity : WinFormsActivity
{
    protected override void OnInitializeApplication() =>
        System.Windows.Forms.Application.SetColorMode(SystemColorMode.System);

    protected override Form CreateMainForm()
    {
        // The bundled sample is an asset (read-only): a copy in the app's files is opened, so that edits can be saved.
        string path = DemoForm.CopySample(() => Assets!.Open("sample.pdf"));
        return new DemoForm(path, edit: true, mobile: true);
    }
}
