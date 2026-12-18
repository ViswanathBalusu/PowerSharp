// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Drawing;

/// <summary>
/// The transform children of a color element (<c>EG_ColorTransform</c>, spec 04 section 5.2, SR-CORE-009, SR-CORE-020 to SR-CORE-026).
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> Each element child in the DrawingML namespace whose local name is one of the 28 transform names becomes a <see cref="ColorTransform"/>
/// in <see cref="ColorSpec.Transforms"/>, in document order and with repeats kept. The <c>val</c> attribute is decoded through <see cref="PptxValueReader"/>,
/// which accepts the integer form and the percent-sign form of a percentage and reports a fault once per part and attribute name.
/// </para>
/// <para>
/// <b>Stored as read.</b> A value outside the range of its simple type (<c>a:alpha@val</c> of 150,000, a negative <c>a:alphaMod</c>, an <c>a:hue</c> of 360 degrees)
/// is stored as the file says; the resolver clamps it when the color is used (SR-CORE-026). So that the value reader does not clamp or normalize it
/// on the way in, every percentage is decoded as <see cref="PercentageType.Percentage"/> and every angle as <see cref="AngleType.Angle"/>, the
/// <see cref="int"/> types that have the same lexical forms as the narrower types of the schema. Only a value that does not fit an <see cref="int"/>
/// is clamped, with PS0411, because the model stores 32 bits.
/// </para>
/// <para>
/// <b>Faulty values.</b> An element whose <c>val</c> is missing, empty or not a number is not a transform: it is kept as raw XML in
/// <see cref="ColorSpec.OpaqueChildren"/> with the number of transforms read before it as its index, and PS0410 is reported (SR-CORE-025). A faulty value never reaches the
/// resolver, because it is not in <see cref="ColorSpec.Transforms"/>.
/// </para>
/// <para>
/// <b>Unknown content.</b> An element child that is not a transform is kept as an opaque child at the index of the transforms before it, and an attribute that
/// the reader does not read, including any attribute of <c>a:comp</c>, <c>a:inv</c>, <c>a:gray</c>, <c>a:gamma</c> and <c>a:invGamma</c>, is kept as an opaque attribute of the
/// element it is on (SR-CORE-010, SR-CORE-021); see <c>DrawingColorReader.Opaque.cs</c>.
/// </para>
/// </remarks>
internal static partial class DrawingColorReader
{
    /// <inheritdoc cref="ReadTransforms(PptxPartReader, PptxValueReader, ref ColorSpec)"/>
    static partial void ReadTransforms(PptxPartReader reader, PptxValueReader values, ref ColorSpec spec)
    {
        _ = reader.MoveToElement();
        if (reader.NodeType != XmlNodeType.Element)
        {
            return;
        }

        int depth = reader.Depth;
        List<ColorTransform>? transforms = null;
        List<OpaqueChild>? opaqueChildren = null;
        List<OpaqueAttribute>? opaqueAttributes = null;

        // The attributes of the color element that are not read are kept first: an empty element has them too (SR-CORE-010).
        CaptureUnknownAttributes(reader, ReadAttributesOfColor(reader.LocalName), OpaqueAttribute.OnColorElement, ref opaqueAttributes);

        if (!reader.IsEmptyElement)
        {
            // Every branch of the loop leaves the reader on the node after the child it handled.
            _ = reader.Read();
            while (!reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    _ = reader.Read();
                    continue;
                }

                // The index of a child that is kept is the number of transforms before it, which is where a writer puts it back (SR-CORE-009, SR-CORE-010).
                int index = transforms?.Count ?? 0;
                if (!IsTransformElement(reader, out ColorTransformKind kind))
                {
                    CaptureOpaqueChild(reader, index, ref opaqueChildren);
                }
                else if (TryReadTransform(values, kind, out ColorTransform transform))
                {
                    CaptureUnknownAttributes(reader, ReadAttributesOfTransform(transform), index, ref opaqueAttributes);
                    (transforms ??= []).Add(transform);
                    reader.Skip();
                }
                else
                {
                    CaptureOpaqueChild(reader, index, ref opaqueChildren);
                }
            }
        }

        // The transforms come first: the children and the attributes are checked against their count.
        if (transforms is not null)
        {
            spec = spec.WithTransforms(transforms);
        }

        if (opaqueChildren is not null)
        {
            spec = spec.WithOpaqueChildren(opaqueChildren);
        }

        if (opaqueAttributes is not null)
        {
            spec = spec.WithOpaqueAttributes(opaqueAttributes);
        }
    }

    // True when the element the reader is on is one of the 28 transforms of the DrawingML namespace.
    private static bool IsTransformElement(PptxPartReader reader, out ColorTransformKind kind)
    {
        kind = default;
        return string.Equals(reader.NamespaceURI, PptxNames.DrawingMl, StringComparison.Ordinal)
            && ColorTransform.TryGetKind(reader.LocalName, out kind);
    }

    // Reads the value of the transform element the reader is on. A transform without a value does not look at its attributes. Any other transform needs a val
    // attribute that is a number; the value reader reports PS0410 for a missing, empty or malformed one, and then there is no transform.
    private static bool TryReadTransform(PptxValueReader values, ColorTransformKind kind, out ColorTransform transform)
    {
        switch (kind)
        {
            case ColorTransformKind.Complement:
            case ColorTransformKind.Inverse:
            case ColorTransformKind.Gray:
            case ColorTransformKind.Gamma:
            case ColorTransformKind.InverseGamma:
                transform = new ColorTransform(kind, 0);
                return true;
            case ColorTransformKind.Hue:
            case ColorTransformKind.HueOffset:
                if (values.TryReadAngle(ValAttribute, AngleType.Angle, out Angle angle, required: true))
                {
                    transform = new ColorTransform(kind, angle.Units);
                    return true;
                }

                break;
            default:
                if (values.TryReadPercentage(ValAttribute, PercentageType.Percentage, out Ratio ratio, required: true))
                {
                    transform = new ColorTransform(kind, ratio.Units);
                    return true;
                }

                break;
        }

        transform = default;
        return false;
    }
}
