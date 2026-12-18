// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats.Pptx.Drawing;

/// <summary>
/// The content of a color element: the transforms, with the opaque children and attributes that the reader kept put back where they were (spec 04 section 5.1,
/// SR-CORE-009, SR-CORE-010, FR-CORE-136), the exact inverse of <c>DrawingColorReader.Opaque.cs</c> and <c>DrawingColorReader.Transforms.cs</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Children.</b> An <see cref="OpaqueChild"/> is written before the transform whose index is the <see cref="OpaqueChild.Index"/> of the child, that is, after the transforms
/// that came before it, and an index equal to the number of transforms means after all of them. Children of the same index keep their order. The text of a child stands alone and is
/// written as it is, with the namespace declarations it carries (<see cref="OpaqueChild.Xml"/>); it is not checked or reformatted, so a spec that was not read from a document
/// has to hold well-formed XML.
/// </para>
/// <para>
/// <b>Attributes.</b> An <see cref="OpaqueAttribute"/> is written on the element it was read from, after the attributes that the writer writes for it: the color element for
/// <see cref="OpaqueAttribute.OnColorElement"/>, otherwise the transform element with that index. An attribute in a namespace is written with the prefix that is bound to the
/// namespace where the element is, or with a prefix that the framework writer declares on the element when there is none. An attribute without a namespace whose name is one that the
/// writer writes itself on the element (<c>val</c> of a color or of a transform with a value, <c>lastClr</c>, <c>r</c>, <c>g</c> and <c>b</c>, <c>hue</c>, <c>sat</c> and <c>lum</c> of the
/// model that has them) is not written a second time: the reader never gives such an attribute, and an element cannot have an attribute twice. Every attribute of a transform that has
/// no value is kept, <c>val</c> included (SR-CORE-021).
/// </para>
/// <para>
/// <b>Not written.</b> An opaque attribute whose transform index is not one of the transforms, an element of a transform whose kind has no element name, and the attributes of
/// that element. A color of kind <see cref="ColorKind.Unknown"/> that holds a whole element is written verbatim and has no content of its own here.
/// </para>
/// </remarks>
internal static partial class DrawingColorWriter
{
    /// <summary>
    /// Implements the hook of <c>DrawingColorWriter.cs</c>: writes the opaque attributes of the color element, then the transforms in order with the opaque children among them
    /// and the opaque attributes on their transform elements.
    /// </summary>
    /// <param name="writer">The part writer, with the color element open and its own attributes written.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace.</param>
    /// <param name="spec">The color whose element is open.</param>
    static partial void WriteContent(PptxXmlWriter writer, string prefix, ColorSpec spec)
    {
        IReadOnlyList<ColorTransform> transforms = spec.Transforms;
        IReadOnlyList<OpaqueChild> children = spec.OpaqueChildren;
        IReadOnlyList<OpaqueAttribute> attributes = spec.OpaqueAttributes;

        // The attributes come in groups by the element they belong to; the group of the color element is first.
        AttributeGroups groups = attributes.Count == 0 ? default : AttributeGroups.Create(attributes, transforms.Count);
        if (groups.HasAny)
        {
            WriteGroup(writer.Writer, attributes, groups, OpaqueAttribute.OnColorElement, spec, default);
        }

        if (children.Count == 0 && !groups.HasAny)
        {
            // The common case: nothing is kept.
            WriteTransforms(writer, prefix, transforms, 0, transforms.Count);
            return;
        }

        int nextChild = 0;
        for (int i = 0; i < transforms.Count; i++)
        {
            nextChild = WriteChildrenUpTo(writer, children, nextChild, i);
            ColorTransform transform = transforms[i];
            if (StartTransform(writer, prefix, transform))
            {
                if (groups.HasAny)
                {
                    WriteGroup(writer.Writer, attributes, groups, i, default, transform);
                }

                writer.EndElement();
            }
        }

        _ = WriteChildrenUpTo(writer, children, nextChild, int.MaxValue);
    }

    // Writes the children from "next" on whose index is at most "index" and returns the position of the first one that is not written.
    private static int WriteChildrenUpTo(PptxXmlWriter writer, IReadOnlyList<OpaqueChild> children, int next, int index)
    {
        while (next < children.Count && children[next].Index <= index)
        {
            writer.Writer.WriteRaw(children[next].Xml);
            next++;
        }

        return next;
    }

    // Writes the attributes of one element: the color element (spec given, transform not) or the transform element at the index.
    private static void WriteGroup(XmlWriter xml, IReadOnlyList<OpaqueAttribute> attributes, AttributeGroups groups, int transformIndex, ColorSpec? spec, ColorTransform transform)
    {
        foreach (int position in groups.Of(transformIndex))
        {
            OpaqueAttribute attribute = attributes[position];
            if (attribute.NamespaceUri is null && IsWrittenByTheWriter(spec, transform, attribute.LocalName))
            {
                continue;
            }

            xml.WriteStartAttribute(null, attribute.LocalName, attribute.NamespaceUri);
            xml.WriteString(attribute.Value);
            xml.WriteEndAttribute();
        }
    }

    // True when the writer has written an attribute of this name, without a namespace, on the element itself.
    private static bool IsWrittenByTheWriter(ColorSpec? spec, ColorTransform transform, string name)
    {
        if (spec is null)
        {
            return transform.HasValue && string.Equals(name, ValAttribute, StringComparison.Ordinal);
        }

        return spec.Kind switch
        {
            ColorKind.ScRgb => name is "r" or "g" or "b",
            ColorKind.Hsl => name is "hue" or "sat" or "lum",
            ColorKind.System => name is ValAttribute or LastColorAttribute,
            _ => string.Equals(name, ValAttribute, StringComparison.Ordinal),
        };
    }

    // The positions of the opaque attributes grouped by the element they are on, each group in the order of the list: group 0 is the color element (index -1) and group k + 1 the
    // transform element k. Built in one pass over the list whatever its order, so that the cost is linear in the number of transforms and attributes.
    private readonly struct AttributeGroups
    {
        private readonly int[]? _starts;
        private readonly int[]? _positions;

        private AttributeGroups(int[] starts, int[] positions)
        {
            _starts = starts;
            _positions = positions;
        }

        public bool HasAny => _positions is { Length: > 0 };

        public static AttributeGroups Create(IReadOnlyList<OpaqueAttribute> attributes, int transformCount)
        {
            // starts[g] is the first slot of group g, with a closing entry; counting sort over the groups.
            int[] starts = new int[transformCount + 2];
            int valid = 0;
            for (int i = 0; i < attributes.Count; i++)
            {
                int group = attributes[i].TransformIndex + 1;
                if ((uint)group <= (uint)transformCount)
                {
                    starts[group + 1]++;
                    valid++;
                }
            }

            for (int g = 1; g < starts.Length; g++)
            {
                starts[g] += starts[g - 1];
            }

            int[] positions = new int[valid];
            int[] fill = new int[transformCount + 1];
            for (int i = 0; i < attributes.Count; i++)
            {
                int group = attributes[i].TransformIndex + 1;
                if ((uint)group <= (uint)transformCount)
                {
                    positions[starts[group] + fill[group]++] = i;
                }
            }

            return new AttributeGroups(starts, positions);
        }

        public ReadOnlySpan<int> Of(int transformIndex)
        {
            int group = transformIndex + 1;
            return _positions.AsSpan(_starts![group], _starts[group + 1] - _starts[group]);
        }
    }
}
