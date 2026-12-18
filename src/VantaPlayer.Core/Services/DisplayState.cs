using VantaPlayer.Core.Models;

namespace VantaPlayer.Core.Services;

/// <summary>
/// The single source of truth for how the picture is shown. Rules (so settings can never fight each other):
///  - Aspect-ratio and crop presets exist only in Fit mode, and only one of them can be active at a time.
///  - Choosing another display mode clears both presets.
///  - Zoom is not available in Stretch mode (switching to Stretch resets it).
///  - Rotation is independent and kept until the video changes.
/// </summary>
public sealed class DisplayState
{
    public const string DefaultAspect = "Default";
    public const string NoCrop = "None";

    public DisplayMode Mode { get; private set; }
    public double Zoom { get; private set; } = 1.0;
    public string AspectPreset { get; private set; } = DefaultAspect;
    public string CropPreset { get; private set; } = NoCrop;
    public int Rotation { get; private set; }

    public DisplayState(DisplayMode initial = DisplayMode.Fit) => Mode = initial;

    public bool ZoomAvailable => Mode != DisplayMode.Stretch;

    public void SetMode(DisplayMode mode)
    {
        if (mode != DisplayMode.Fit)
        {
            AspectPreset = DefaultAspect;
            CropPreset = NoCrop;
        }
        else if (mode != Mode)
        {
            AspectPreset = DefaultAspect;
            CropPreset = NoCrop;
        }
        Mode = mode;
        if (mode == DisplayMode.Stretch) Zoom = 1.0;
    }

    /// <summary>Selecting an aspect ratio switches to Fit and clears any crop preset. "Default" clears the ratio.</summary>
    public void SetAspect(string preset)
    {
        Mode = DisplayMode.Fit;
        CropPreset = NoCrop;
        AspectPreset = Normalize(preset, DefaultAspect);
    }

    /// <summary>Selecting a crop preset switches to Fit and clears any aspect-ratio preset. "None" clears the crop.</summary>
    public void SetCrop(string preset)
    {
        Mode = DisplayMode.Fit;
        AspectPreset = DefaultAspect;
        CropPreset = Normalize(preset, NoCrop);
    }

    /// <summary>Returns false (and changes nothing) when zoom is unavailable.</summary>
    public bool ZoomBy(double factor)
    {
        if (!ZoomAvailable) return false;
        Zoom = Math.Round(Math.Clamp(Zoom * factor, DisplayMath.MinZoom, DisplayMath.MaxZoom), 3);
        return true;
    }

    public void ResetZoom() => Zoom = 1.0;

    public int Rotate()
    {
        Rotation = (Rotation + 90) % 360;
        return Rotation;
    }

    public void ResetAll(DisplayMode mode)
    {
        Mode = mode;
        Zoom = 1.0;
        AspectPreset = DefaultAspect;
        CropPreset = NoCrop;
        Rotation = 0;
    }

    public DisplayPlan ToPlan(int videoWidth, int videoHeight, int viewWidth, int viewHeight)
    {
        if (Rotation == 90 || Rotation == 270) (videoWidth, videoHeight) = (videoHeight, videoWidth);
        return DisplayMath.Compute(Mode, videoWidth, videoHeight, viewWidth, viewHeight, Zoom, AspectPreset, CropPreset);
    }

    private static string Normalize(string? preset, string neutral)
        => string.IsNullOrWhiteSpace(preset) ? neutral : preset;
}
