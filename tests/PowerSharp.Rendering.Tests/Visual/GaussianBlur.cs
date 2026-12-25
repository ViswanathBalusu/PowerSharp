// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Visual;

/// <summary>Smooths opaque pictures whose lines are drawn with other noise, so that the comparison sees where the ink is and not its course.</summary>
internal static class GaussianBlur
{
    public static RgbaImage Apply(RgbaImage image, double sigma)
    {
        int radius = (int)Math.Ceiling(3 * sigma);
        double[] kernel = [.. Enumerable.Range(-radius, (2 * radius) + 1).Select(x => Math.Exp(-(x * x) / (2 * sigma * sigma)))];
        double sum = kernel.Sum();
        double[] source = [.. image.Pixels.Select(static value => (double)value)];
        double[] across = Pass(source, image.Width, image.Height, 1, 0);
        double[] both = Pass(across, image.Width, image.Height, 0, 1);
        return new RgbaImage(image.Width, image.Height, [.. both.Select(static value => (byte)Math.Round(value))]);

        double[] Pass(double[] values, int width, int height, int stepX, int stepY)
        {
            double[] result = new double[values.Length];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    for (int channel = 0; channel < 4; channel++)
                    {
                        double total = 0;
                        for (int i = -radius; i <= radius; i++)
                        {
                            int nearX = Math.Clamp(x + (i * stepX), 0, width - 1);
                            int nearY = Math.Clamp(y + (i * stepY), 0, height - 1);
                            total += kernel[i + radius] * values[(((nearY * width) + nearX) * 4) + channel];
                        }

                        result[(((y * width) + x) * 4) + channel] = total / sum;
                    }
                }
            }

            return result;
        }
    }
}
