// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Import.Pdf.Color;

/// <summary>DeviceGray (ISO 32000-2 section 8.6.4.2), which is the gray of sRGB (spec 31 section 6.3).</summary>
internal sealed class DeviceGraySpace : PdfColorSpace
{
    /// <summary>Gets the space.</summary>
    public static DeviceGraySpace Instance { get; } = new();

    /// <inheritdoc />
    public override PdfColorSpaceKind Kind => PdfColorSpaceKind.DeviceGray;

    /// <inheritdoc />
    public override int Components => 1;

    /// <inheritdoc />
    public override PdfRgb ToRgb(ReadOnlySpan<double> components)
    {
        return PdfRgb.From(components[0], components[0], components[0]);
    }
}

/// <summary>DeviceRGB (section 8.6.4.3), which is taken for sRGB.</summary>
internal sealed class DeviceRgbSpace : PdfColorSpace
{
    /// <summary>Gets the space.</summary>
    public static DeviceRgbSpace Instance { get; } = new();

    /// <inheritdoc />
    public override PdfColorSpaceKind Kind => PdfColorSpaceKind.DeviceRgb;

    /// <inheritdoc />
    public override int Components => 3;

    /// <inheritdoc />
    public override PdfRgb ToRgb(ReadOnlySpan<double> components)
    {
        return PdfRgb.From(components[0], components[1], components[2]);
    }
}

/// <summary>
/// DeviceCMYK (section 8.6.4.4): converted with the profile of the output intent when the document has one, and with the formula of section 10.4.2 otherwise
/// (spec 31 FR-IMP-140).
/// </summary>
/// <param name="outputIntent">A space of four components that stands for the output intent, or <see langword="null"/>.</param>
internal sealed class DeviceCmykSpace(PdfColorSpace? outputIntent = null) : PdfColorSpace
{
    /// <summary>Gets the space without an output intent.</summary>
    public static DeviceCmykSpace Instance { get; } = new();

    /// <inheritdoc />
    public override PdfColorSpaceKind Kind => PdfColorSpaceKind.DeviceCmyk;

    /// <inheritdoc />
    public override int Components => 4;

    /// <inheritdoc />
    public override double[] CreateInitial()
    {
        return [0, 0, 0, 1];
    }

    /// <inheritdoc />
    public override PdfRgb ToRgb(ReadOnlySpan<double> components)
    {
        if (outputIntent is not null)
        {
            return outputIntent.ToRgb(components);
        }

        double black = components[3];
        return PdfRgb.From(1 - Math.Min(1, components[0] + black), 1 - Math.Min(1, components[1] + black), 1 - Math.Min(1, components[2] + black));
    }
}
