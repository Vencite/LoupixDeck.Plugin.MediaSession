using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.MediaSession;

/// <summary>Picks the main saturated color of an artwork, readable on a dark strip.</summary>
internal static class ArtworkColor
{
    private const int Bins = 24;
    private const double MinimumShare = 0.03;
    private const double MinimumContrast = 4.5;
    private static readonly double Background = Luminance(0x22, 0x22, 0x1C);

    /// <summary>Null when the artwork is black and white or has too little color.</summary>
    public static PluginColor? Pick(uint[] pixels, int width, int height)
    {
        if (width <= 0 || height <= 0 || pixels.Length < (long)width * height) return null;
        var weight = new double[Bins];
        var sum = new (double R, double G, double B)[Bins];
        int step = Math.Max(1, Math.Max(width, height) / 48), samples = 0, colored = 0;
        for (int y = step / 2; y < height; y += step)
        for (int x = step / 2; x < width; x += step)
        {
            uint pixel = pixels[y * width + x];
            samples++;
            if (pixel >> 24 < 128) continue;
            double r = (pixel >> 16) & 255, g = (pixel >> 8) & 255, b = pixel & 255;
            double max = Math.Max(r, Math.Max(g, b)), range = max - Math.Min(r, Math.Min(g, b));
            if (max < 50 || range / max < 0.3) continue;
            double hue = max == r ? (g - b) / range : max == g ? 2 + (b - r) / range : 4 + (r - g) / range;
            int bin = (int)((hue + 6) % 6 / 6 * Bins) % Bins;
            double strength = range / 255;
            colored++;
            weight[bin] += strength;
            sum[bin] = (sum[bin].R + r * strength, sum[bin].G + g * strength, sum[bin].B + b * strength);
        }
        if (samples == 0 || colored < samples * MinimumShare) return null;

        // Neighbours count too, so one color split between two bins is not beaten by a smaller one.
        int best = Enumerable.Range(0, Bins).MaxBy(i => weight[i] + weight[(i + 1) % Bins] + weight[(i + Bins - 1) % Bins]);
        int[] group = [best, (best + 1) % Bins, (best + Bins - 1) % Bins];
        double total = group.Sum(i => weight[i]);
        return Brighten(group.Sum(i => sum[i].R) / total, group.Sum(i => sum[i].G) / total, group.Sum(i => sum[i].B) / total);
    }

    private static PluginColor Brighten(double r, double g, double b)
    {
        // First raise the brightness at the same hue, then mix in white if that is not enough.
        for (int i = 0; i < 60 && (Luminance(r, g, b) + 0.05) / (Background + 0.05) < MinimumContrast; i++)
        {
            double max = Math.Max(r, Math.Max(g, b));
            if (max < 254)
            {
                double scale = Math.Min(1.1, 255 / max);
                (r, g, b) = (r * scale, g * scale, b * scale);
            }
            else (r, g, b) = (r + (255 - r) * 0.08, g + (255 - g) * 0.08, b + (255 - b) * 0.08);
        }
        return new((byte)Math.Round(Math.Min(r, 255)), (byte)Math.Round(Math.Min(g, 255)), (byte)Math.Round(Math.Min(b, 255)));
    }

    internal static double Contrast(PluginColor color) =>
        (Luminance(color.R, color.G, color.B) + 0.05) / (Background + 0.05);

    private static double Luminance(double r, double g, double b)
    {
        static double Linear(double c) => (c /= 255) <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        return 0.2126 * Linear(r) + 0.7152 * Linear(g) + 0.0722 * Linear(b);
    }
}
