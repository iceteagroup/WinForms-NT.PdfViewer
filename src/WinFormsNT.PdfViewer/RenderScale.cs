// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Reflection;

namespace WinFormsNT.PdfViewer;

/// <summary>
/// Device pixels per logical unit of a control's screen. WinForms-NT lays out in logical units and draws its back
/// buffer at the screen's scale where the platform has one (Android and iOS: the display density; high-DPI macOS and
/// SDL screens), with a scale transform on the Graphics of OnPaint. Pages and thumbnails are rendered at that scale,
/// or they are stretched (blurred). Win32 lays out in pixels: the scale is 1 there.
/// </summary>
internal static class RenderScale
{
    // Screen.Scale is internal in WinForms-NT (PlatformScreen.Scale): read once, by reflection.
    private static readonly PropertyInfo? s_scale =
        typeof(Screen).GetProperty("Scale", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    public static float Of(Control control)
    {
        try
        {
            if (s_scale?.GetValue(Screen.FromControl(control)) is float scale && scale > 0.1f && scale < 16f)
                return scale;
        }
        catch (Exception e) when (e is TargetInvocationException or InvalidOperationException or NotSupportedException)
        {
        }
        return 1f;
    }
}
