// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using PowerSharp.Imaging;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Agents.Tests.Canvas;

/// <summary>Compares an image with a PNG file next to the tests that somebody has looked at. It is written like a snapshot, with POWERSHARP_UPDATE_SNAPSHOTS=1.</summary>
internal static class ImageBaseline
{
    // Floating point can round differently on another processor.
    private const int Tolerance = 2;

    internal static void Match(SlideImage image, string name, [CallerFilePath] string callerFilePath = "")
    {
        string path = Path.ChangeExtension(Snapshot.GetGoldenPath(callerFilePath, name), ".png");
        if (SnapshotMode.IsUpdateMode())
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, image.Data.ToArray());
            return;
        }

        Assert.IsTrue(File.Exists(path), "The image '" + path + "' does not exist. Look at the output and create it with " + SnapshotMode.UpdateEnvironmentVariable + "=1.");
        using RasterImage actual = CanvasDeck.Decode(image);
        using var expected = RasterImage.Decode(File.ReadAllBytes(path), new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
        Assert.AreEqual((expected.Width, expected.Height), (actual.Width, actual.Height));
        for (int y = 0; y < expected.Height; y++)
        {
            for (int x = 0; x < expected.Width; x++)
            {
                (int r, int g, int b) = CanvasDeck.Pixel(expected, x, y);
                (int r2, int g2, int b2) = CanvasDeck.Pixel(actual, x, y);
                Assert.IsTrue(Math.Abs(r - r2) <= Tolerance && Math.Abs(g - g2) <= Tolerance && Math.Abs(b - b2) <= Tolerance, $"{name}: the pixel {x}, {y} is {r2}, {g2}, {b2} and not {r}, {g}, {b}.");
            }
        }
    }
}
