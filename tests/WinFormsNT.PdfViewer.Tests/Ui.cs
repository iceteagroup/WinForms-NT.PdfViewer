// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Drawing.Imaging;
using System.Runtime.ExceptionServices;
using System.Windows.Forms.Platform.Headless;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace WinFormsNT.PdfViewer.Tests;

/// <summary>
/// The UI thread of the tests: WinForms-NT has one UI thread per process, on the headless platform (no screen; the
/// presented frames are kept as bitmaps). Every test body runs there through <see cref="Run"/>.
/// </summary>
internal static class Ui
{
    private static readonly BlockingCollection<(Action Body, TaskCompletionSource Done)> s_work = new();
    private static readonly HeadlessPlatform s_platform = new(new Size(1600, 1000));

    static Ui()
    {
        var thread = new Thread(() =>
        {
            Application.SetPlatform(s_platform);
            foreach ((Action body, TaskCompletionSource done) in s_work.GetConsumingEnumerable())
            {
                try
                {
                    body();
                    done.SetResult();
                }
                catch (Exception e)
                {
                    done.SetException(e);
                }
            }
        }) { IsBackground = true, Name = "UI" };
        thread.SetApartmentState(ApartmentState.Unknown);
        thread.Start();
    }

    public static HeadlessPlatform Platform => s_platform;

    public static void Run(Action body)
    {
        var done = new TaskCompletionSource();
        s_work.Add((body, done));
        try
        {
            done.Task.Wait(TimeSpan.FromSeconds(120));
        }
        catch (AggregateException e) when (e.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(e.InnerException).Throw();
        }
        if (!done.Task.IsCompleted)
            throw new TimeoutException("The test did not end.");
    }

    /// <summary>Processes pending work until <paramref name="done"/> (or a timeout), then a little more.</summary>
    public static void Pump(Func<bool>? done = null, int timeoutMs = 10000)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < timeoutMs && (done == null || !done()))
        {
            Application.DoEvents();
            Thread.Sleep(10);
            if (done == null && watch.ElapsedMilliseconds > 200)
                break;
        }
        for (int i = 0; i < 5; i++)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
    }

    public static HeadlessWindow WindowOf(Form form) =>
        s_platform.Windows.Last(w => w.Title == form.Text);

    /// <summary>A point of a control in the coordinates of its window.</summary>
    public static Point ToWindow(Control control, Point point)
    {
        Form form = control.FindForm()!;
        Point screen = control.PointToScreen(point);
        return new Point(screen.X - form.Left, screen.Y - form.Top);
    }

    /// <summary>Saves the last presented frame of a form under bin/.../screenshots.</summary>
    public static Bitmap Snapshot(Form form, string name)
    {
        Pump();
        Bitmap surface = WindowOf(form).Surface ?? throw new InvalidOperationException("Nothing was presented.");
        string directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(directory);
        surface.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
        return surface;
    }

    /// <summary>
    /// Saves the last frame of a form with the popups shown over it (menus, drop-downs) drawn where they are on the
    /// screen.
    /// </summary>
    public static Bitmap SnapshotWithPopups(Form form, string name)
    {
        Pump();
        HeadlessWindow main = WindowOf(form);
        Bitmap surface = main.Surface ?? throw new InvalidOperationException("Nothing was presented.");
        var result = new Bitmap(surface);
        using (Graphics g = Graphics.FromImage(result))
        {
            foreach (HeadlessWindow w in s_platform.Windows)
            {
                if (w == main || !w.Visible || w.Surface == null || !w.Bounds.IntersectsWith(main.Bounds))
                    continue;
                g.DrawImage(w.Surface, w.Bounds.X - main.Bounds.X, w.Bounds.Y - main.Bounds.Y, w.Bounds.Width, w.Bounds.Height);
            }
        }
        string directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(directory);
        result.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
        return result;
    }
}
