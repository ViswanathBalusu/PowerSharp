// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Import.Pdf.Color;

/// <summary>
/// ICCBased (ISO 32000-2 section 8.6.5.5, spec 31 FR-IMP-142): converted with the ICC support of PowerSharp.Imaging, or as the alternate space when that cannot
/// use the profile.
/// </summary>
internal sealed class IccBasedSpace : PdfColorSpace
{
    private readonly IccTransform? _transform;
    private readonly PdfColorSpace? _alternate;
    private readonly IReadOnlyList<double>? _range;

    private IccBasedSpace(int components, IccTransform? transform, PdfColorSpace? alternate, IReadOnlyList<double>? range)
    {
        Components = components;
        _transform = transform;
        _alternate = alternate;
        _range = range;
    }

    /// <inheritdoc />
    public override PdfColorSpaceKind Kind => PdfColorSpaceKind.IccBased;

    /// <inheritdoc />
    public override int Components { get; }

    /// <summary>Gets a value that tells whether the colors are those of sRGB, or of the gray of sRGB, so that no conversion is needed.</summary>
    public bool IsDeviceEquivalent => _transform?.IsIdentity ?? _alternate is DeviceGraySpace or DeviceRgbSpace;

    /// <summary>Gets the transform of the profile, or <see langword="null"/> when the alternate space is used.</summary>
    public IccTransform? Transform => _transform;

    /// <summary>Gets the space that is used instead of the profile, or <see langword="null"/>.</summary>
    public PdfColorSpace? Alternate => _alternate;

    /// <summary>Makes a space from a profile.</summary>
    /// <param name="data">The profile.</param>
    /// <param name="components">The number of components that the file states.</param>
    /// <param name="range">The numbers of <c>/Range</c>, or <see langword="null"/> for [0, 1].</param>
    /// <returns>The space, or <see langword="null"/> when the profile is damaged, of an unsupported kind, or has another number of components.</returns>
    public static IccBasedSpace? FromProfile(ReadOnlySpan<byte> data, int components, IReadOnlyList<double>? range = null)
    {
        return IccProfile.TryParse(data, out IccProfile? profile, out _) && profile.ComponentCount == components
            && IccTransform.TryToSrgb(profile, IccRenderingIntent.MediaRelativeColorimetric, out IccTransform? transform)
            ? new IccBasedSpace(components, transform, null, range)
            : null;
    }

    /// <summary>Makes a space whose profile is not used.</summary>
    /// <param name="alternate">The space to use instead.</param>
    /// <param name="range">The numbers of <c>/Range</c>, or <see langword="null"/> for those of the alternate space.</param>
    /// <returns>The space.</returns>
    public static IccBasedSpace FromAlternate(PdfColorSpace alternate, IReadOnlyList<double>? range = null)
    {
        ArgumentNullException.ThrowIfNull(alternate);
        return new IccBasedSpace(alternate.Components, null, alternate, range);
    }

    /// <inheritdoc />
    public override (double Low, double High) RangeOf(int component)
    {
        return _range is not null ? (_range[2 * component], _range[(2 * component) + 1]) : _alternate?.RangeOf(component) ?? (0, 1);
    }

    /// <inheritdoc />
    public override PdfRgb ToRgb(ReadOnlySpan<double> components)
    {
        if (_transform is null)
        {
            return _alternate!.ToRgb(components);
        }

        Span<float> values = stackalloc float[4];
        for (int i = 0; i < Components; i++)
        {
            values[i] = (float)components[i];
        }

        ColorF color = _transform.ConvertColor(values[..Components]);
        return PdfRgb.From(color.R, color.G, color.B);
    }
}
