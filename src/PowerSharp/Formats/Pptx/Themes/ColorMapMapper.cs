// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.Themes;

/// <summary>
/// Reads and writes color maps (spec 08 section 5.3): <c>p:clrMap</c> of the masters, <c>p:clrMapOvr</c> of slides, layouts and notes
/// slides, and <c>a:clrMap</c> of an extra color scheme (SR-THM-030 to SR-THM-033).
/// </summary>
internal static class ColorMapMapper
{
    // The attributes in schema order (CT_ColorMapping); the position is also the SchemeColor member of the name.
    private static readonly string[] s_names =
        ["bg1", "tx1", "bg2", "tx2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"];

    // ST_ColorSchemeIndex in schema order; the position is the ThemeColorSlot member.
    private static readonly string[] s_tokens =
        ["dk1", "lt1", "dk2", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"];

    /// <summary>
    /// Reads the twelve attributes of the element the reader is on into a map. A missing or invalid attribute keeps the default of the
    /// map and is reported once with PS0803 (FR-THM-125). The reader does not move.
    /// </summary>
    public static void ReadAttributes(XmlReader reader, ColorMap map, DiagnosticsReporter diagnostics, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(diagnostics);
        bool repaired = false;
        for (int i = 0; i < s_names.Length; i++)
        {
            string? token = reader.GetAttribute(s_names[i]);
            int slot = token is null ? -1 : ModelProperty.IndexOfToken(s_tokens, token);
            if (slot < 0)
            {
                repaired = true;
                continue;
            }

            Set(map, i, (ThemeColorSlot)slot);
        }

        if (repaired)
        {
            diagnostics.Report(DiagnosticDescriptors.ColorMapRepaired, location);
        }
    }

    /// <summary>
    /// Reads the <c>p:clrMapOvr</c> element the reader is on and leaves the reader on its end (or on the empty element). Returns null for
    /// <c>a:masterClrMapping</c>. An element with neither choice also gives null and is reported with PS0803.
    /// </summary>
    public static ColorMap? ReadOverride(XmlReader reader, DiagnosticsReporter diagnostics, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(diagnostics);
        ColorMap? map = null;
        bool chosen = false;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (reader.Read() && reader.Depth > depth)
            {
                if (chosen || reader.NodeType != XmlNodeType.Element || reader.Depth != depth + 1 || !IsDrawingMl(reader.NamespaceURI))
                {
                    continue;
                }

                if (string.Equals(reader.LocalName, "masterClrMapping", StringComparison.Ordinal))
                {
                    chosen = true;
                }
                else if (string.Equals(reader.LocalName, "overrideClrMapping", StringComparison.Ordinal))
                {
                    chosen = true;
                    map = new ColorMap();
                    ReadAttributes(reader, map, diagnostics, location);
                }
            }
        }

        if (!chosen)
        {
            diagnostics.Report(DiagnosticDescriptors.ColorMapRepaired, location);
        }

        return map;
    }

    /// <summary>Tells whether an unqualified attribute name is one of the twelve of a color mapping.</summary>
    public static bool IsAttribute(string name)
    {
        return ModelProperty.IndexOfToken(s_names, name) >= 0;
    }

    /// <summary>Writes the twelve attributes of a map on the element that was just started.</summary>
    public static void WriteAttributes(PptxXmlWriter writer, ColorMap map)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(map);
        for (int i = 0; i < s_names.Length; i++)
        {
            writer.WriteAttribute(s_names[i], s_tokens[(int)map.Map((Primitives.Colors.SchemeColor)i)]);
        }
    }

    /// <summary>Writes the <c>p:clrMapOvr</c> of a page; a null override is written as <c>a:masterClrMapping</c> (SR-THM-031, SR-THM-032).</summary>
    public static void WriteOverride(PptxXmlWriter writer, ColorMap? map)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.StartElement("p", "clrMapOvr");
        if (map is null)
        {
            writer.StartElement("a", "masterClrMapping");
        }
        else
        {
            writer.StartElement("a", "overrideClrMapping");
            WriteAttributes(writer, map);
        }

        writer.EndElement();
        writer.EndElement();
    }

    private static bool IsDrawingMl(string namespaceUri)
    {
        return string.Equals(namespaceUri, OoxmlNamespaces.DrawingMlTransitional, StringComparison.Ordinal)
            || string.Equals(namespaceUri, OoxmlNamespaces.DrawingMlStrict, StringComparison.Ordinal);
    }

    private static void Set(ColorMap map, int name, ThemeColorSlot slot)
    {
        switch (name)
        {
            case 0: map.Background1 = slot; break;
            case 1: map.Text1 = slot; break;
            case 2: map.Background2 = slot; break;
            case 3: map.Text2 = slot; break;
            case 4: map.Accent1 = slot; break;
            case 5: map.Accent2 = slot; break;
            case 6: map.Accent3 = slot; break;
            case 7: map.Accent4 = slot; break;
            case 8: map.Accent5 = slot; break;
            case 9: map.Accent6 = slot; break;
            case 10: map.Hyperlink = slot; break;
            default: map.FollowedHyperlink = slot; break;
        }
    }
}
