// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// An unrecognized child element of a color element, kept as raw XML so that writers can re-emit it in place
/// (FR-CORE-136, SR-CORE-010).
/// </summary>
/// <param name="Index">
/// The position among the transforms: the element is written before the transform at this index in
/// <see cref="ColorSpec.Transforms"/>, and a value equal to the transform count means after all of them.
/// </param>
/// <param name="Xml">The element as XML text, including the namespace declarations it needs to stand alone.</param>
public readonly record struct OpaqueChild(int Index, string Xml);

#pragma warning disable CA1711 // The name is the one of spec 04 section 3.4 and describes an XML attribute, not a System.Attribute.
/// <summary>
/// An unrecognized attribute of a color element or of one of its transform elements, kept so that writers can
/// re-emit it on the same element (FR-CORE-136, SR-CORE-010).
/// </summary>
/// <param name="TransformIndex">
/// The index in <see cref="ColorSpec.Transforms"/> of the transform element the attribute belongs to, or
/// <see cref="OnColorElement"/> (-1) for the color element itself.
/// </param>
/// <param name="NamespaceUri">The namespace of the attribute, or <see langword="null"/> for an attribute without a namespace.</param>
/// <param name="LocalName">The local name of the attribute.</param>
/// <param name="Value">The attribute value as it appears in XML after parsing.</param>
public readonly record struct OpaqueAttribute(int TransformIndex, string? NamespaceUri, string LocalName, string Value)
{
    /// <summary>The <see cref="TransformIndex"/> of an attribute that belongs to the color element.</summary>
    public const int OnColorElement = -1;
}
#pragma warning restore CA1711
