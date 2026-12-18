// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats.Pptx.Drawing;

/// <summary>
/// The content of a color element that the reader does not understand, kept so that a writer gives it back in place (<c>OpaqueChildren</c> and
/// <c>OpaqueAttributes</c> of <see cref="ColorSpec"/>, spec 04 section 5.1, SR-CORE-010, SR-CORE-021, FR-CORE-136).
/// </summary>
/// <remarks>
/// <para>
/// <b>Children.</b> An element child of a color element that is not one of the 28 transforms of the DrawingML namespace is kept as raw XML in
/// <see cref="ColorSpec.OpaqueChildren"/>, whatever the reason: another namespace that the package does not make ignorable, a name in the wrong case
/// (<c>a:LumMod</c>), or a DrawingML element that the schema does not allow here (<c>a:extLst</c>). Its index is the number of transforms read before it, which is
/// where a writer puts it back; it does not move the index of the transforms. Nothing is reported: the markup-compatibility layer of chapter 06 reports an element in
/// an unknown namespace (PS0653), and the schema has no rule that a reader of a color element must enforce.
/// </para>
/// <para>
/// <b>Markup compatibility comes first.</b> The reader is the processed view of chapter 06, so content in a namespace that <c>mc:Ignorable</c> makes ignorable
/// and that the reader does not understand, and an <c>mc:AlternateContent</c> block, never get here; they reach the preservation sink that is set on the markup-compatibility
/// reader, with the index of the element among the children of the color element. Elements that the view shows but that this reader does not know do get here.
/// </para>
/// <para>
/// <b>Raw XML.</b> The text of a child is written from the nodes as read, without indentation, and declares each namespace that an element or attribute name
/// in it uses, also when the declaration is on the root of the part or on an ancestor of the color element (<see cref="OpaqueChild.Xml"/> stands alone). A prefix that
/// only an attribute value uses is not declared; no element of a color element has such a value in the schema.
/// </para>
/// <para>
/// <b>Attributes.</b> An attribute that the reader does not read on the color element or on a transform element is kept in
/// <see cref="ColorSpec.OpaqueAttributes"/> with the namespace and local name it was written with and its value as parsed, and the index of the transform element it is on,
/// or <see cref="OpaqueAttribute.OnColorElement"/>. The attributes that are read are those of section 5.1 on the color element (<c>val</c> of <c>a:srgbClr</c>,
/// <c>a:schemeClr</c>, <c>a:prstClr</c> and <c>a:sysClr</c>, with <c>lastClr</c>; <c>r</c>, <c>g</c> and <c>b</c>; <c>hue</c>, <c>sat</c> and <c>lum</c>), all without a namespace, and
/// <c>val</c> on the transforms that have a value. Every attribute of <c>a:comp</c>, <c>a:inv</c>, <c>a:gray</c>, <c>a:gamma</c> and <c>a:invGamma</c> is kept
/// (SR-CORE-021), as is an attribute that has a namespace, <c>xml:lang</c> included, even when its local name is one that is read. Namespace declarations are not attributes of the
/// model. An attribute in an ignorable namespace that the reader does not understand never gets here; the sink of the markup-compatibility reader has it.
/// </para>
/// <para>
/// The attributes of a transform that is kept as an opaque child (a missing or invalid <c>val</c>) are in its raw XML and not in the list, because the element is not in
/// <see cref="ColorSpec.Transforms"/> and has no index.
/// </para>
/// </remarks>
internal static partial class DrawingColorReader
{
    // The namespace in which a reader reports the namespace declarations that are written as attributes.
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    private static readonly string[] s_noAttributes = [];
    private static readonly string[] s_valAttribute = [ValAttribute];
    private static readonly string[] s_scRgbAttributes = ["r", "g", "b"];
    private static readonly string[] s_hslAttributes = ["hue", "sat", "lum"];
    private static readonly string[] s_systemAttributes = [ValAttribute, "lastClr"];

    // The attributes that the reader reads on the color element the reader is on, by its local name.
    private static string[] ReadAttributesOfColor(string localName)
    {
        return localName switch
        {
            ScrgbClr => s_scRgbAttributes,
            HslClr => s_hslAttributes,
            SysClr => s_systemAttributes,
            _ => s_valAttribute,
        };
    }

    // The attributes that the reader reads on a transform element: val, when the transform has a value.
    private static string[] ReadAttributesOfTransform(ColorTransform transform)
    {
        return transform.HasValue ? s_valAttribute : s_noAttributes;
    }

    // Keeps every attribute of the element the reader is on that is not in the list of those that are read and not a namespace declaration. The reader is left on the
    // element. An attribute is read only when it has no namespace; the others, which a color element never has in the schema, are always kept.
    private static void CaptureUnknownAttributes(PptxPartReader reader, string[] read, int transformIndex, ref List<OpaqueAttribute>? attributes)
    {
        if (reader.AttributeCount == 0 || !reader.MoveToFirstAttribute())
        {
            return;
        }

        do
        {
            string namespaceUri = reader.NamespaceURI;
            if (string.Equals(namespaceUri, XmlnsNamespace, StringComparison.Ordinal))
            {
                continue;
            }

            string localName = reader.LocalName;
            if (namespaceUri.Length == 0 && Array.IndexOf(read, localName) >= 0)
            {
                continue;
            }

            (attributes ??= []).Add(new OpaqueAttribute(transformIndex, namespaceUri.Length == 0 ? null : namespaceUri, localName, reader.Value));
        }
        while (reader.MoveToNextAttribute());

        _ = reader.MoveToElement();
    }

    // Keeps the element the reader is on as raw XML at the index; the reader is then on the node after the element.
    private static void CaptureOpaqueChild(PptxPartReader reader, int index, ref List<OpaqueChild>? children)
    {
        (children ??= []).Add(new OpaqueChild(index, reader.ReadOuterXml()));
    }
}
