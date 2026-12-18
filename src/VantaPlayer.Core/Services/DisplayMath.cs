using System.Globalization;
using VantaPlayer.Core.Models;

namespace VantaPlayer.Core.Services;

/// <summary>What the playback engine should apply for a display mode.</summary>
public readonly record struct DisplayPlan(string? AspectRatio, string? CropGeometry, float Scale);

public static class DisplayMath
{
    public static readonly string[] AspectPresets = { "Default", "16:9", "4:3", "21:9", "16:10", "1:1", "5:4", "2.35:1" };
    public static readonly string[] CropPresets = { "None", "16:9", "4:3", "21:9", "1:1", "2.35:1" };

    public const double MinZoom = 0.25;
    public const double MaxZoom = 4.0;

    public static DisplayPlan Compute(DisplayMode mode, int videoW, int videoH, int viewW, int viewH,
                                      double zoom = 1.0, string? aspectPreset = null, string? cropPreset = null)
    {
        string? aspect = IsPreset(aspectPreset, "Default") ? aspectPreset : null;
        string? crop = IsPreset(cropPreset, "None") ? cropPreset : null;
        if (crop != null) aspect = null;   // the two presets are mutually exclusive; a crop takes precedence
        zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        bool zoomed = Math.Abs(zoom - 1.0) > 0.001;

        if (mode != DisplayMode.Fit) { aspect = null; crop = null; }
        if (videoW <= 0 || videoH <= 0 || viewW <= 0 || viewH <= 0)
            return new DisplayPlan(aspect, crop, 0f);

        switch (mode)
        {
            case DisplayMode.Fit:
            {
                float scale = 0f;
                if (zoomed) scale = (float)(Math.Min((double)viewW / videoW, (double)viewH / videoH) * zoom);
                return new DisplayPlan(aspect, crop, scale);
            }
            case DisplayMode.Fill:
            {
                // Crop the video to the window's own shape, then fit: the window is completely filled.
                string cropGeo = Ratio(viewW, viewH);
                float scale = 0f;
                if (zoomed)
                {
                    double videoAspect = (double)videoW / videoH;
                    double viewAspect = (double)viewW / viewH;
                    double cw = videoAspect > viewAspect ? videoH * viewAspect : videoW;
                    scale = (float)((viewW / cw) * zoom);
                }
                return new DisplayPlan(null, cropGeo, scale);
            }
            case DisplayMode.Stretch:
                // Force the display shape to the window's shape. Zoom is not supported while stretched.
                return new DisplayPlan(Ratio(viewW, viewH), null, 0f);
            case DisplayMode.Original:
                // Presets belong to Fit only; Original is always native pixels.
                return new DisplayPlan(null, null, (float)(1.0 * zoom));
            default:
                return new DisplayPlan(null, null, 0f);
        }
    }

    public static string Ratio(int w, int h)
    {
        int g = Gcd(w, h);
        if (g < 1) g = 1;
        return $"{(w / g).ToString(CultureInfo.InvariantCulture)}:{(h / g).ToString(CultureInfo.InvariantCulture)}";
    }

    public static DisplayMode NextMode(DisplayMode mode) => mode switch
    {
        DisplayMode.Fit => DisplayMode.Fill,
        DisplayMode.Fill => DisplayMode.Stretch,
        DisplayMode.Stretch => DisplayMode.Original,
        _ => DisplayMode.Fit
    };

    private static bool IsPreset(string? value, string neutral)
        => !string.IsNullOrWhiteSpace(value) && !value.Equals(neutral, StringComparison.OrdinalIgnoreCase);

    private static int Gcd(int a, int b)
    {
        while (b != 0) { (a, b) = (b, a % b); }
        return Math.Abs(a);
    }
}
