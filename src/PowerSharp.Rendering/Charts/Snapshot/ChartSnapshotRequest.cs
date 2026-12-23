// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Fonts;

namespace PowerSharp.Rendering.Charts;

/// <summary>The file format of a picture of a chart.</summary>
public enum ChartSnapshotFormat
{
    /// <summary>PNG with 8 bits for each of red, green, blue and opacity.</summary>
    Png = 0,

    /// <summary>EMF, which the package PowerSharp.Export.Svg writes.</summary>
    Emf = 1,

    /// <summary>SVG, which the package PowerSharp.Export.Svg writes.</summary>
    Svg = 2,
}

/// <summary>What <see cref="ChartSnapshotService.Render"/> makes.</summary>
/// <param name="Format">The format.</param>
/// <param name="Dpi">The pixels per inch of a PNG picture, 1 to 4,800. It does not change EMF and SVG pictures.</param>
/// <param name="TransparentBackground">
/// Whether a PNG picture is transparent where the chart draws nothing, instead of white. EMF and SVG pictures have no background besides that of the chart.
/// </param>
/// <param name="Fonts">The fonts, or <see langword="null"/> for those of the service.</param>
#pragma warning disable PSR003 // Pixels per inch, no length.
public sealed record ChartSnapshotRequest(ChartSnapshotFormat Format = ChartSnapshotFormat.Png, double Dpi = 192, bool TransparentBackground = false, FontOptions? Fonts = null)
#pragma warning restore PSR003
{
    private const double MaxDpi = 4_800;

    /// <summary>Gets the format.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a member of the enumeration.</exception>
    public ChartSnapshotFormat Format
    {
        get;
        init => field = CheckFormat(value, nameof(Format));
    } = CheckFormat(Format, nameof(Format));

    /// <summary>Gets the pixels per inch of a PNG picture, 1 to 4,800. It does not change EMF and SVG pictures.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is outside 1 to 4,800.</exception>
#pragma warning disable PSR003 // Pixels per inch, no length.
    public double Dpi
#pragma warning restore PSR003
    {
        get;
        init => field = CheckDpi(value, nameof(Dpi));
    } = CheckDpi(Dpi, nameof(Dpi));

    /// <summary>Gets the most content of the chart; more of it fails the snapshot.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public ChartRenderLimits Limits
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Limits));
    } = ChartRenderLimits.Default;

    private static ChartSnapshotFormat CheckFormat(ChartSnapshotFormat value, string name)
    {
        return Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(name, value, "The format is not defined.");
    }

    private static double CheckDpi(double value, string name)
    {
        return value is >= 1 and <= MaxDpi ? value : throw new ArgumentOutOfRangeException(name, value, "The resolution is 1 to 4,800 dots per inch.");
    }
}

/// <summary>A picture of a chart.</summary>
/// <param name="Format">The format.</param>
/// <param name="Bytes">The content of the file.</param>
/// <param name="PixelWidth">The width of the frame at the resolution of the request, in whole pixels.</param>
/// <param name="PixelHeight">The height of the frame at the resolution of the request, in whole pixels.</param>
/// <param name="ModelVersion">The <see cref="Presentation.Version"/> that the picture shows. A picture with an older version may be out of date.</param>
public sealed record ChartSnapshot(ChartSnapshotFormat Format, ReadOnlyMemory<byte> Bytes, int PixelWidth, int PixelHeight, long ModelVersion);
