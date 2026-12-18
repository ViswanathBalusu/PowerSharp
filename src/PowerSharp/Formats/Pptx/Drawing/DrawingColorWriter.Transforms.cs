// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Drawing;

/// <summary>
/// The transform children of a color element (<c>EG_ColorTransform</c>, spec 04 section 5.2, SR-CORE-009, SR-CORE-020 to SR-CORE-026), the exact inverse of
/// <c>DrawingColorReader.Transforms.cs</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> The transforms of <see cref="ColorSpec.Transforms"/> are written in the order they have, with repeats kept: the order is part of the meaning of a color
/// (<c>lumMod</c> before <c>lumOff</c> is not <c>lumOff</c> before <c>lumMod</c>) and of what was read (SR-CORE-009).
/// </para>
/// <para>
/// <b>Value forms.</b> A transform whose value is a percentage is written through <see cref="PptxXmlWriter.WritePercentage"/>, so its text follows the conformance class of the
/// writer: an integer count of 1/100,000 in Transitional and in the first edition of ECMA-376, a percent string in Strict (SR-CORE-002). <c>a:hue</c> and <c>a:hueOff</c> are
/// angles, integers of 1/60,000 degree in every class. <c>a:comp</c>, <c>a:inv</c>, <c>a:gray</c>, <c>a:gamma</c> and <c>a:invGamma</c> are written without attributes and
/// whatever value the transform holds is ignored: a value that the element cannot take is not a model value to clamp (SR-CORE-021).
/// </para>
/// <para>
/// <b>Clamping.</b> The model keeps a value as it was read (SR-CORE-026); the writer makes it valid, because the output must validate. The simple type of each element is
/// that of spec 04 section 5.2: <c>tint</c>, <c>shade</c> and <c>alpha</c> are <c>ST_PositiveFixedPercentage</c> (0 to 100,000), <c>alphaOff</c> is <c>ST_FixedPercentage</c>
/// (-100,000 to 100,000), <c>alphaMod</c> and <c>hueMod</c> are <c>ST_PositivePercentage</c> (0 or more), the remaining percentages are <c>ST_Percentage</c> (any
/// <see cref="int"/>), <c>hue</c> is <c>ST_PositiveFixedAngle</c> and <c>hueOff</c> is <c>ST_Angle</c>. A percentage outside its range is clamped to the nearest bound. A <c>hue</c>
/// outside 0 up to 360 degrees is normalized modulo 360 degrees, the operation of the angle codec (spec 04 section 6.4), which keeps the direction of the hue; it is reported
/// like a clamped value. The report is PS0420, once for each part and element name, which the part writer arranges (FR-DIA-042).
/// </para>
/// <para>
/// <b>Not here.</b> The opaque children and attributes of a color element are written with the transforms by <c>DrawingColorWriter.Opaque.cs</c>, which is the hook of the
/// color element; the element of a transform is started without an attribute order, so that this writer does not stand in its way.
/// </para>
/// </remarks>
internal static partial class DrawingColorWriter
{

    /// <summary>
    /// Writes a run of transforms, in order, as children of the element that <paramref name="writer"/> has open.
    /// </summary>
    /// <param name="writer">The part writer, with the color element open.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace.</param>
    /// <param name="transforms">The transforms of a color.</param>
    /// <param name="start">The index of the first transform to write.</param>
    /// <param name="end">The index after the last transform to write.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="prefix"/> or <paramref name="transforms"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> and <paramref name="end"/> are not a range of <paramref name="transforms"/>.</exception>
    public static void WriteTransforms(PptxXmlWriter writer, string prefix, IReadOnlyList<ColorTransform> transforms, int start, int end)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(transforms);
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(end, transforms.Count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, end);

        for (int i = start; i < end; i++)
        {
            WriteTransform(writer, prefix, transforms[i]);
        }
    }

    /// <summary>
    /// Writes one transform element as a child of the element that <paramref name="writer"/> has open, with its value in the form of the conformance class of the writer and
    /// clamped to the range of its simple type (SR-CORE-026).
    /// </summary>
    /// <param name="writer">The part writer, with the color element open.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace.</param>
    /// <param name="transform">The transform. A transform whose kind is not a defined member has no element name and is not written.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="prefix"/> is <see langword="null"/>.</exception>
    public static void WriteTransform(PptxXmlWriter writer, string prefix, ColorTransform transform)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(prefix);

        if (StartTransform(writer, prefix, transform))
        {
            writer.EndElement();
        }
    }

    // Starts the element of a transform and writes its val attribute, leaving the element open so that the writer of opaque content can add the attributes it keeps for the
    // element (DrawingColorWriter.Opaque.cs). Returns false, with nothing written, for a transform whose kind has no element name.
    private static bool StartTransform(PptxXmlWriter writer, string prefix, ColorTransform transform)
    {
        string name = transform.ElementName;
        if (name.Length == 0)
        {
            return false;
        }

        writer.StartElement(prefix, name);
        switch (transform.Kind)
        {
            case ColorTransformKind.Complement:
            case ColorTransformKind.Inverse:
            case ColorTransformKind.Gray:
            case ColorTransformKind.Gamma:
            case ColorTransformKind.InverseGamma:
                break;
            case ColorTransformKind.Hue:
                writer.WriteAngle(ValAttribute, transform.AngleValue, AngleType.PositiveFixedAngle);
                break;
            case ColorTransformKind.HueOffset:
                writer.WriteAngle(ValAttribute, transform.AngleValue, AngleType.Angle);
                break;
            default:
                writer.WritePercentage(ValAttribute, transform.RatioValue, GetPercentageType(transform.Kind));
                break;
        }

        return true;
    }

    // The simple type of the val attribute of each transform that takes a percentage (spec 04 section 5.2).
    private static PercentageType GetPercentageType(ColorTransformKind kind)
    {
        return kind switch
        {
            ColorTransformKind.Tint or ColorTransformKind.Shade or ColorTransformKind.Alpha => PercentageType.PositiveFixedPercentage,
            ColorTransformKind.AlphaOffset => PercentageType.FixedPercentage,
            ColorTransformKind.AlphaModulation or ColorTransformKind.HueModulation => PercentageType.PositivePercentage,
            _ => PercentageType.Percentage,
        };
    }
}
