// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Imaging;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Testing.Visual;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Visual;

/// <summary>
/// Pictures that are committed beside a test, in its folder <c>Expected</c>. They are PowerSharp's own and show that a page did not change since somebody looked at it, not that it looks
/// as in PowerPoint. <c>POWERSHARP_UPDATE_SNAPSHOTS=1</c> writes them anew; look at each one before you commit it.
/// </summary>
internal static class ExpectedPictures
{
    /// <summary>The share of the pixels that may be more than 16 of 255 off: smooth edges can differ a little between processors, but not that much.</summary>
    private const double MostChangedPixels = 0.0001;

    /// <summary>Compares a page with <c>Visual/&lt;folder&gt;/Expected/&lt;name&gt;.png</c>, with the limits of a regression baseline (FR-TST-144) and one for small changes.</summary>
    public static void AssertMatches(string folder, string name, RgbaImage actual)
    {
        string path = RepositoryFiles.Path($"tests/PowerSharp.Rendering.Tests/Visual/{folder}/Expected/{name}.png");
        if (SnapshotMode.IsUpdateMode())
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, Encode(actual));
            return;
        }

        Assert.IsTrue(File.Exists(path), $"{path} is missing; run the test with POWERSHARP_UPDATE_SNAPSHOTS=1 and look at the picture.");
        IReadOnlyList<string> faults = Compare(Decode(File.ReadAllBytes(path)), actual);
        Assert.IsEmpty(faults, $"{folder}/{name}: {string.Join(' ', faults)}");
    }

    /// <summary>Says how a page differs from an expected one by more than its limits.</summary>
    public static IReadOnlyList<string> Compare(RgbaImage expected, RgbaImage actual)
    {
        if ((expected.Width, expected.Height) != (actual.Width, actual.Height))
        {
            return [$"The page has {actual.Width} x {actual.Height} pixels and not {expected.Width} x {expected.Height}."];
        }

        ImageComparison comparison = ImageComparer.Compare(expected, actual);
        Thresholds limits = Thresholds.Milestone2;
        return comparison.Ssim >= limits.RegressionSsim && comparison.Pixels.ShareAbove2 <= limits.RegressionShareAbove2 && comparison.Pixels.ShareAbove16 <= MostChangedPixels
            ? []
            : [comparison.ToString()];
    }

    /// <summary>Encodes an opaque page as a small PNG file.</summary>
    public static byte[] Encode(RgbaImage source)
    {
        using var image = RasterImage.Create(source.Width, source.Height, PixelFormat.Rgba32);
        for (int y = 0; y < source.Height; y++)
        {
            source.Pixels.AsSpan(y * source.Width * 4, source.Width * 4).CopyTo(image.GetRowSpan(y));
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions(PngColorMode.Rgb, Level: CompressionLevel.SmallestSize));
        return stream.ToArray();
    }

    /// <summary>Decodes a PNG file.</summary>
    public static RgbaImage Decode(byte[] png)
    {
        using var image = RasterImage.Decode(png, new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
        byte[] pixels = new byte[image.Width * image.Height * 4];
        for (int y = 0; y < image.Height; y++)
        {
            image.GetRowSpan(y)[..(image.Width * 4)].CopyTo(pixels.AsSpan(y * image.Width * 4));
        }

        return new RgbaImage(image.Width, image.Height, pixels);
    }
}
