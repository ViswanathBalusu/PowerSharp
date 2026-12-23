// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Colors.Transforms;

/// <summary>The color space in which a transform step of the RGB families works (spec 04 section 6.8).</summary>
internal enum TransformSpace
{
    /// <summary>Linear light: the components are decoded with the sRGB decoding function before the step and encoded after it.</summary>
    Linear,

    /// <summary>The gamma-encoded sRGB components themselves, without a conversion.</summary>
    Encoded,
}

/// <summary>
/// The working space of each color transform kind (spec 04 section 6.8, FR-CORE-176). The calibration of section 6.10 may
/// decide that <c>tint</c>, <c>shade</c>, <c>inv</c>, <c>gray</c> or one of the red, green and blue families works in encoded
/// instead of linear space; the engine reads the space of every step from this table, so such a decision is a change of one
/// entry here and not of the algorithms. The table is immutable: <see cref="With"/> returns a changed copy.
/// </summary>
internal sealed class TransformSpaceTable
{
    private static readonly TransformSpaceTable s_default = CreateDefault();

    private readonly TransformSpace[] _spaces;

    private TransformSpaceTable(TransformSpace[] spaces)
    {
        _spaces = spaces;
    }

    /// <summary>
    /// Gets the table of the decided spaces of spec 04 section 6.8: linear for <c>tint</c>, <c>shade</c>, <c>inv</c>
    /// and the red, green and blue families; encoded for <c>gray</c> and every other kind, as measured in PowerPoint.
    /// </summary>
    internal static TransformSpaceTable Default => s_default;

    /// <summary>Tells whether the space of a kind can be chosen.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>
    /// <see langword="true"/> for <c>tint</c>, <c>shade</c>, <c>inv</c>, <c>gray</c> and the nine red, green and blue kinds
    /// (FR-CORE-176). <c>comp</c>, the hue, saturation and luminance families, <c>gamma</c> and <c>invGamma</c> have a fixed
    /// space by definition, and alpha has none.
    /// </returns>
    internal static bool IsConfigurable(ColorTransformKind kind)
    {
        return kind is ColorTransformKind.Tint
            or ColorTransformKind.Shade
            or ColorTransformKind.Inverse
            or ColorTransformKind.Gray
            or (>= ColorTransformKind.Red and <= ColorTransformKind.BlueModulation);
    }

    /// <summary>Gets the space in which a kind works.</summary>
    /// <param name="kind">The kind; a value that is not a defined member gets <see cref="TransformSpace.Encoded"/>.</param>
    /// <returns>The space.</returns>
    internal TransformSpace GetSpace(ColorTransformKind kind)
    {
        return (uint)kind < (uint)_spaces.Length ? _spaces[(int)kind] : TransformSpace.Encoded;
    }

    /// <summary>Creates a copy of the table in which one kind works in another space.</summary>
    /// <param name="kind">The kind; it must be configurable, see <see cref="IsConfigurable"/>.</param>
    /// <param name="space">The space.</param>
    /// <returns>The changed table; this table is not modified.</returns>
    /// <exception cref="ArgumentException">The kind has a fixed space.</exception>
    internal TransformSpaceTable With(ColorTransformKind kind, TransformSpace space)
    {
        if (!IsConfigurable(kind))
        {
            throw new ArgumentException("The space of this transform kind is fixed.", nameof(kind));
        }

        var spaces = (TransformSpace[])_spaces.Clone();
        spaces[(int)kind] = space;
        return new TransformSpaceTable(spaces);
    }

    /// <summary>Creates a copy of the table in which every configurable kind works in the same space.</summary>
    /// <param name="space">The space.</param>
    /// <returns>The changed table; this table is not modified.</returns>
    internal TransformSpaceTable WithAll(TransformSpace space)
    {
        var spaces = (TransformSpace[])_spaces.Clone();
        for (int i = 0; i < spaces.Length; i++)
        {
            if (IsConfigurable((ColorTransformKind)i))
            {
                spaces[i] = space;
            }
        }

        return new TransformSpaceTable(spaces);
    }

    private static TransformSpaceTable CreateDefault()
    {
        var spaces = new TransformSpace[(int)ColorTransformKind.InverseGamma + 1];
        for (int i = 0; i < spaces.Length; i++)
        {
            spaces[i] = IsConfigurable((ColorTransformKind)i) && (ColorTransformKind)i != ColorTransformKind.Gray ? TransformSpace.Linear : TransformSpace.Encoded;
        }

        return new TransformSpaceTable(spaces);
    }
}
