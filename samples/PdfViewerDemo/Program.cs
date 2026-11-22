// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace PdfViewerDemo;

internal static class Program
{
    /// <summary>
    /// Opens the file given on the command line, or the sample. <c>--view-only</c> hides the editing modes.
    /// </summary>
    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        string path = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal))
            ?? Path.Combine(AppContext.BaseDirectory, "sample.pdf");
        Application.Run(new DemoForm(path, !args.Contains("--view-only")));
    }
}
