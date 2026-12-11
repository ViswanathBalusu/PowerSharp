// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// The names that the SVG loader recognizes: the namespaces of SVG, XLink and XML, the attribute names it stores for the qualified
/// attributes it keeps, the elements it drops with their subtrees (FR-IMG-523) and the event attributes it ignores.
/// </summary>
internal static class SvgNames
{
    /// <summary>The SVG namespace (SVG 1.1 and SVG 2).</summary>
    internal const string SvgNamespace = "http://www.w3.org/2000/svg";

    /// <summary>The XLink namespace, which carries <c>xlink:href</c> (SVG 1.1).</summary>
    internal const string XlinkNamespace = "http://www.w3.org/1999/xlink";

    /// <summary>The namespace of the reserved <c>xml</c> prefix.</summary>
    internal const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";

    /// <summary>The local name of the root element.</summary>
    internal const string Svg = "svg";

    /// <summary>The name of the attribute that references another element: SVG 2 <c>href</c>, or <c>xlink:href</c> when only that exists (FR-IMG-525).</summary>
    internal const string Href = "href";

    /// <summary>The name of the <c>id</c> attribute.</summary>
    internal const string Id = "id";

    /// <summary>The name under which <c>xml:space</c> is stored.</summary>
    internal const string XmlSpace = "xml:space";

    /// <summary>The name under which <c>xml:lang</c> is stored.</summary>
    internal const string XmlLang = "xml:lang";

    /// <summary>The name under which <c>xml:base</c> is stored.</summary>
    internal const string XmlBase = "xml:base";

    /// <summary>The element whose descendants keep whitespace-only text (XML whitespace is significant to text layout).</summary>
    internal const string Text = "text";

    /// <summary>The element that is dropped with one PS1410 for the document (FR-IMG-523).</summary>
    internal const string ForeignObject = "foreignObject";

    /// <summary>
    /// Tells whether an SVG element is dropped with its subtree without a diagnostic: scripts, animation, <c>cursor</c>, <c>view</c> and
    /// the elements of SVG fonts (FR-IMG-523). <c>foreignObject</c> is dropped too, but with PS1410 (<see cref="ForeignObject"/>).
    /// </summary>
    /// <param name="localName">The local name of the element.</param>
    /// <returns><see langword="true"/> when the element and its subtree are left out of the tree.</returns>
    internal static bool IsDroppedElement(string localName)
    {
        return localName switch
        {
            "script" => true,
            "animate" or "animateTransform" or "animateMotion" or "animateColor" or "set" => true,
            "cursor" or "view" => true,
            "font" or "font-face" or "font-face-src" or "font-face-uri" or "font-face-format" or "font-face-name" => true,
            "glyph" or "missing-glyph" or "hkern" or "vkern" => true,
            _ => false,
        };
    }

    /// <summary>
    /// Tells whether an attribute without namespace is an event attribute (<c>onclick</c>, <c>onload</c>, <c>onbegin</c> and the like),
    /// which is never kept (FR-IMG-523). No other SVG attribute begins with <c>on</c>.
    /// </summary>
    /// <param name="name">The attribute name.</param>
    /// <returns><see langword="true"/> for an event attribute.</returns>
    internal static bool IsEventAttribute(string name)
    {
        return name.Length > 2 && name.StartsWith("on", StringComparison.Ordinal);
    }
}
