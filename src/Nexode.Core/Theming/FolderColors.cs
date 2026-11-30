namespace Nexode.Core.Theming;

/// <summary>
/// Folder colors share lightness and chroma per theme; only the hue varies. New folders get the hue (golden angle
/// steps from the accent hue) farthest from their siblings, skipping the danger red and success green.
/// </summary>
public static class FolderColors
{
    public const double GoldenAngle = 137.50776405;
    private const double Excluded = 16;

    private static readonly double DangerHue = Oklch.FromRgb(Rgb.FromHex(Palette.Danger)).H;
    private static readonly double SuccessHue = Oklch.FromRgb(Rgb.FromHex(Palette.Success)).H;

    /// <summary>Swatch hues offered in the color menu.</summary>
    public static IReadOnlyList<double> Swatches { get; } = [255, 285, 310, 335, 55, 75, 95, 120, 185, 210, 230, 0];

    /// <summary>Strong fixed colors offered below the theme swatches (red, orange, yellow, green, blue, violet).</summary>
    public static IReadOnlyList<string> Vivid { get; } = ["#E5243B", "#F97316", "#FACC15", "#16A34A", "#2563EB", "#9333EA"];

    /// <summary>Values from this base up are exact RGB colors (base + 0xRRGGBB) instead of theme-adapted hues.</summary>
    public const double FixedBase = 1000;

    public static bool IsFixed(double value) => value >= FixedBase;

    public static double Fixed(Rgb rgb) => FixedBase + ((rgb.R8 << 16) | (rgb.G8 << 8) | rgb.B8);

    public static double Fixed(string hex) => Fixed(Rgb.FromHex(hex));

    public static Rgb FixedRgb(double value)
    {
        var v = (int)Math.Clamp(value - FixedBase, 0, 0xFFFFFF);
        return new Rgb(((v >> 16) & 0xFF) / 255d, ((v >> 8) & 0xFF) / 255d, (v & 0xFF) / 255d);
    }

    /// <summary>Hue of a stored color value (fixed colors: their own hue).</summary>
    public static double HueOf(double value) => IsFixed(value) ? Oklch.FromRgb(FixedRgb(value)).H : Normalize(value);

    public static Rgb ToRgb(double hue, bool dark) => IsFixed(hue) ? FixedRgb(hue) : new Oklch(dark ? 0.74 : 0.56, dark ? 0.12 : 0.14, Normalize(hue)).ToRgb();

    public static double Next(IEnumerable<double> siblingHues, double accentHue)
    {
        var used = siblingHues.Select(HueOf).ToList();
        var best = Normalize(accentHue);
        var bestDistance = -1d;
        for (var i = 0; i < 24; i++)
        {
            var candidate = Normalize(accentHue + i * GoldenAngle);
            if (IsExcluded(candidate)) continue;
            var distance = used.Count == 0 ? 360 : used.Min(u => Distance(u, candidate));
            if (distance > bestDistance + 0.01)
            {
                best = candidate;
                bestDistance = distance;
            }

            if (used.Count == 0) break;
        }

        return Math.Round(best, 1);
    }

    public static bool IsExcluded(double hue) => Distance(hue, DangerHue) < Excluded || Distance(hue, SuccessHue) < Excluded;

    public static double Distance(double a, double b)
    {
        var d = Math.Abs(HueOf(a) - HueOf(b));
        return Math.Min(d, 360 - d);
    }

    public static double Normalize(double hue) => ((hue % 360) + 360) % 360;
}
