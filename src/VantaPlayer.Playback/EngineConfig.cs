using System.Globalization;
using VantaPlayer.Core.Models;

namespace VantaPlayer.Playback;

/// <summary>
/// Settings that LibVLC only reads when the engine is created (subtitle appearance).
/// When they change, the engine is rebuilt the next time a video is about to be opened.
/// </summary>
public sealed record EngineConfig(
    int FontScalePercent,
    string FontFamily,
    string TextColor,
    string OutlineColor,
    int OutlineThickness,
    bool Shadow,
    int BackgroundOpacityPercent,
    int BottomMargin)
{
    public static EngineConfig FromSettings(AppSettings s) => new(
        s.SubtitleSizePercent, s.SubtitleFont ?? "", s.SubtitleColor, s.SubtitleOutlineColor,
        s.SubtitleOutlineThickness, s.SubtitleShadow, s.SubtitleBackgroundOpacity, s.SubtitleBottomMargin);

    public string[] BuildOptions()
    {
        var o = new List<string>
        {
            "--no-video-title-show",
            "--no-osd",
            "--no-snapshot-preview",
            "--no-stats"
        };

        // LibVLC's "relative font size" is a divisor of the video height: a smaller number means bigger text.
        int rel = Math.Clamp((int)Math.Round(16.0 * 100.0 / Math.Max(25, FontScalePercent)), 4, 40);
        o.Add($"--freetype-rel-fontsize={rel}");
        o.Add($"--freetype-color={ParseRgb(TextColor, 0xFFFFFF)}");
        o.Add($"--freetype-outline-color={ParseRgb(OutlineColor, 0x000000)}");
        int[] thickness = { 0, 2, 4, 6 };
        o.Add($"--freetype-outline-thickness={thickness[Math.Clamp(OutlineThickness, 0, 3)]}");
        o.Add($"--freetype-shadow-opacity={(Shadow ? 128 : 0)}");
        if (BackgroundOpacityPercent > 0)
        {
            o.Add($"--freetype-background-opacity={Math.Clamp(BackgroundOpacityPercent, 0, 100) * 255 / 100}");
            o.Add("--freetype-background-color=0");
        }
        if (!string.IsNullOrWhiteSpace(FontFamily)) o.Add($"--freetype-font={FontFamily}");
        if (BottomMargin != 0) o.Add($"--sub-margin={BottomMargin}");
        return o.ToArray();
    }

    public string Signature => string.Join("|", BuildOptions());

    public static int ParseRgb(string? hex, int fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        var h = hex.Trim().TrimStart('#');
        if (h.Length == 8) h = h.Substring(2); // ignore alpha (AARRGGBB)
        return int.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v & 0xFFFFFF : fallback;
    }
}

public sealed record EngineOpenOptions(DecodingMode Decoding, int Rotation = 0, bool DisableVlcSubtitleAutodetect = true, bool AudioOnly = false, int SubtitlePercent = 0);

public readonly record struct AudioDeviceInfo(string Id, string Name);
