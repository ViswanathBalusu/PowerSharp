// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.CorpusGen;

/// <summary>The size classes of spec 35 section 3.3.</summary>
public enum SizeClass
{
    XS,
    S,
    M,
    L,
    XL,
}

/// <summary>What a deck of a size class holds.</summary>
/// <param name="Size">The class.</param>
/// <param name="Slides">The number of slides.</param>
/// <param name="Pictures">The number of different JPEG pictures.</param>
/// <param name="PictureWidth">The width of each picture in pixels.</param>
/// <param name="PictureHeight">The height of each picture in pixels.</param>
/// <param name="Noise">The amplitude of the noise of the pictures, which sets how many bytes a picture takes.</param>
/// <param name="Tables">The slides with a table.</param>
/// <param name="Charts">The slides with a chart.</param>
/// <param name="SmartArt">The slides with a SmartArt diagram.</param>
/// <param name="Videos">The number of videos.</param>
/// <param name="VideoBytes">The size of each video.</param>
/// <param name="Notes">Whether every slide has notes.</param>
/// <param name="ApproximateBytes">The approximate size of the PPTX file.</param>
public sealed record SizeClassSpec(
    SizeClass Size,
    int Slides,
    int Pictures,
    int PictureWidth,
    int PictureHeight,
    int Noise,
    int Tables,
    int Charts,
    int SmartArt,
    int Videos,
    int VideoBytes,
    bool Notes,
    long ApproximateBytes);

/// <summary>The table of spec 35 section 3.3.</summary>
public static class SizeClasses
{
    private const int TwentyMegabytes = 20 * 1000 * 1000;

    public static IReadOnlyList<SizeClassSpec> All { get; } =
    [
        new(SizeClass.XS, 1, 2, 816, 612, 40, 1, 1, 0, 0, 0, false, 300_000),
        new(SizeClass.S, 10, 10, 1152, 870, 29, 1, 1, 0, 0, 0, false, 2_000_000),
        new(SizeClass.M, 50, 30, 1632, 1224, 47, 5, 5, 3, 1, TwentyMegabytes, true, 40_000_000),
        new(SizeClass.L, 300, 200, 1632, 1224, 78, 30, 30, 18, 3, TwentyMegabytes, true, 250_000_000),
        new(SizeClass.XL, 2000, 500, 1632, 1224, 100, 0, 0, 0, 0, 0, false, 600_000_000),
    ];

    public static SizeClassSpec For(SizeClass size)
    {
        return All[(int)size];
    }
}
