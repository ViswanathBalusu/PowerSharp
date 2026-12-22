// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formatting;

/// <summary>
/// A picture fill (<c>a:blipFill</c>, FR-FMT-050, IR-FMT-008): the <see cref="Blip"/>, the source rectangle (<c>a:srcRect</c>), the fill mode
/// (stretch or tile), the DPI and the rotate-with-shape flag. The same record is the <c>p:blipFill</c> of a picture frame, so cropping,
/// tiling and image effects behave identically for pictures and picture fills. The record holds image handles only and never reads pixels.
/// </summary>
/// <remarks>
/// <para>
/// Declared members that the file leaves out stay <see langword="null"/>: a <see langword="null"/> <see cref="SourceRect"/> is an uncropped image,
/// a <see langword="null"/> <see cref="Mode"/> renders as tiles of the natural size, as PowerPoint does, a <see langword="null"/> <see cref="Dpi"/> falls back to the image
/// metadata, and a <see langword="null"/> <see cref="RotateWithShape"/> resolves to true.
/// </para>
/// </remarks>
public sealed partial record PictureFill : Fill
{
    private readonly Blip _blip;
    private readonly int? _dpi;

    /// <summary>Initializes a picture fill.</summary>
    /// <param name="blip">The image.</param>
    /// <param name="sourceRect">The source rectangle as ratios of the image, or <see langword="null"/> for an uncropped image.</param>
    /// <param name="mode">The stretch or tile mode, or <see langword="null"/> when neither was declared.</param>
    /// <param name="dpi">The <c>dpi</c> attribute, or <see langword="null"/> when not declared. Zero is the schema default and means "use the image DPI".</param>
    /// <param name="rotateWithShape">The <c>rotWithShape</c> attribute, or <see langword="null"/> when not declared.</param>
    /// <exception cref="ArgumentNullException"><paramref name="blip"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dpi"/> is negative.</exception>
    public PictureFill(Blip blip, RelativeRect? sourceRect = null, PictureFillMode? mode = null, int? dpi = null, bool? rotateWithShape = null)
    {
        ArgumentNullException.ThrowIfNull(blip);
        ValidateDpi(dpi, nameof(dpi));
        _blip = blip;
        SourceRect = sourceRect;
        Mode = mode;
        _dpi = dpi;
        RotateWithShape = rotateWithShape;
    }

    /// <summary>Gets the image.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    public Blip Blip
    {
        get => _blip;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _blip = value;
        }
    }

    /// <summary>Gets the source rectangle (<c>a:srcRect</c>): ratios of the image that are cut from each side; negative values extend the image with transparency. <see langword="null"/> is an uncropped image.</summary>
    public RelativeRect? SourceRect { get; init; }

    /// <summary>Gets the fill mode, <see cref="StretchMode"/> or <see cref="TileMode"/>; <see langword="null"/> when the file declares neither.</summary>
    public PictureFillMode? Mode { get; init; }

    /// <summary>Gets the <c>dpi</c> attribute used to size tiles; <see langword="null"/> when not declared.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is negative.</exception>
    public int? Dpi
    {
        get => _dpi;
        init
        {
            ValidateDpi(value, nameof(value));
            _dpi = value;
        }
    }

    /// <summary>Gets the <c>rotWithShape</c> attribute; <see langword="null"/> when not declared, which resolves to true.</summary>
    public bool? RotateWithShape { get; init; }

    /// <summary>Deconstructs the fill into its five members.</summary>
    /// <param name="blip">The image.</param>
    /// <param name="sourceRect">The source rectangle.</param>
    /// <param name="mode">The fill mode.</param>
    /// <param name="dpi">The DPI.</param>
    /// <param name="rotateWithShape">The rotate-with-shape flag.</param>
    public void Deconstruct(out Blip blip, out RelativeRect? sourceRect, out PictureFillMode? mode, out int? dpi, out bool? rotateWithShape)
    {
        blip = _blip;
        sourceRect = SourceRect;
        mode = Mode;
        dpi = _dpi;
        rotateWithShape = RotateWithShape;
    }

    /// <summary>Returns a fill whose source rectangle is set from four ratios (FR-FMT-055); the other members are unchanged.</summary>
    /// <param name="left">The part of the image width cut from the left.</param>
    /// <param name="top">The part of the image height cut from the top.</param>
    /// <param name="right">The part of the image width cut from the right.</param>
    /// <param name="bottom">The part of the image height cut from the bottom.</param>
    /// <returns>A fill with <see cref="SourceRect"/> set to the four ratios. Negative ratios extend the image with transparency.</returns>
    public PictureFill WithCrop(Ratio left, Ratio top, Ratio right, Ratio bottom)
    {
        return this with { SourceRect = new RelativeRect(left, top, right, bottom) };
    }

    private static void ValidateDpi(int? dpi, string paramName)
    {
        if (dpi is < 0)
        {
            throw new ArgumentOutOfRangeException(paramName, dpi, "The dpi attribute is an unsigned integer.");
        }
    }
}
