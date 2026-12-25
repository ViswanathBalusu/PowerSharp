// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>
/// Replaces what the XML of a chart takes from the theme of its workbook by explicit values (spec 31 FR-IMP-458): scheme colors by RGB with the same transforms, names of theme fonts
/// by typefaces, and references of user shapes into the style matrix by the line, fill, effect and font that they stand for.
/// </summary>
internal sealed class ThemeColorResolver
{
    private const string DrawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private static readonly XNamespace s_drawing = DrawingNamespace;

    private readonly Theme _theme;
    private readonly XElement? _matrix;
    private readonly Dictionary<string, string> _map;

    /// <summary>Initializes the resolver of a chart.</summary>
    /// <param name="theme">The theme of the workbook.</param>
    /// <param name="elements">The same theme as an element that holds <c>a:fmtScheme</c>.</param>
    /// <param name="chartSpace">The root of the chart part, whose <c>c:clrMapOvr</c> says which slots the text and background colors are.</param>
    internal ThemeColorResolver(Theme theme, XElement elements, XElement chartSpace)
    {
        _theme = theme;
        _matrix = elements.Element(s_drawing + "fmtScheme");
        _map = new Dictionary<string, string>(DefaultMap, StringComparer.Ordinal);
        foreach (XAttribute attribute in chartSpace.Elements().Where(static element => element.Name.LocalName == "clrMapOvr").Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration))
        {
            _map[attribute.Name.LocalName] = attribute.Value;
        }
    }

    /// <summary>Gets the slots of the text and background colors in a workbook.</summary>
    internal static IReadOnlyDictionary<string, string> DefaultMap { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["bg1"] = "lt1",
        ["tx1"] = "dk1",
        ["bg2"] = "lt2",
        ["tx2"] = "dk2",
    };

    /// <summary>Copies the colors, the fonts and the style matrix of a theme.</summary>
    internal static ThemeOverride Copy(Theme theme)
    {
        return new ThemeOverride { Colors = theme.Colors.Clone(), Fonts = theme.Fonts.Clone(), Formats = theme.Formats.Clone() };
    }

    /// <summary>Resolves everything below an element.</summary>
    internal void Resolve(XElement root)
    {
        foreach (XElement style in root.Descendants().Where(static element => element.Name.LocalName == "style" && element.Elements(s_drawing + "lnRef").Any()).ToList())
        {
            ResolveStyle(style);
        }

        foreach (XElement color in root.Descendants(s_drawing + "schemeClr").ToList())
        {
            if (GetColor((string?)color.Attribute("val")) is { } rgb)
            {
                color.ReplaceWith(new XElement(s_drawing + "srgbClr", new XAttribute("val", rgb), color.Nodes()));
            }
        }

        foreach (XAttribute typeface in root.Descendants().Where(static element => element.Name.Namespace == s_drawing).Attributes("typeface").ToList())
        {
            if (GetTypeface(typeface.Value) is { } name)
            {
                typeface.Value = name;
            }
        }
    }

    // The colors of the theme in hexadecimal digits. phClr belongs to a style and stays.
    private string? GetColor(string? name)
    {
        if (name is null)
        {
            return null;
        }

        ThemeColorSlot? slot = _map.GetValueOrDefault(name, name) switch
        {
            "dk1" => ThemeColorSlot.Dark1,
            "lt1" => ThemeColorSlot.Light1,
            "dk2" => ThemeColorSlot.Dark2,
            "lt2" => ThemeColorSlot.Light2,
            "accent1" => ThemeColorSlot.Accent1,
            "accent2" => ThemeColorSlot.Accent2,
            "accent3" => ThemeColorSlot.Accent3,
            "accent4" => ThemeColorSlot.Accent4,
            "accent5" => ThemeColorSlot.Accent5,
            "accent6" => ThemeColorSlot.Accent6,
            "hlink" => ThemeColorSlot.Hyperlink,
            "folHlink" => ThemeColorSlot.FollowedHyperlink,
            _ => null,
        };
        if (slot is not { } found)
        {
            return null;
        }

        Rgb24 rgb = WorkbookPalette.ResolveSlot(_theme, found);
        return string.Create(CultureInfo.InvariantCulture, $"{rgb.R:X2}{rgb.G:X2}{rgb.B:X2}");
    }

    // +mj-lt is the Latin font of headings, +mn-ea the East Asian one of text. A theme without a font for a script leaves the choice open.
    private string? GetTypeface(string name)
    {
        if (name.Length != 6 || name[0] != '+' || name[3] != '-')
        {
            return null;
        }

        ThemeFontCollection fonts = name.AsSpan(1, 2) is "mj" ? _theme.Fonts.Major : _theme.Fonts.Minor;
        return name[4..] switch
        {
            "lt" => fonts.Latin.Typeface,
            "ea" => fonts.EastAsian.Typeface,
            "cs" => fonts.ComplexScript.Typeface,
            _ => null,
        };
    }

    private void ResolveStyle(XElement style)
    {
        if (style.Parent is not { } shape || shape.Elements().FirstOrDefault(static element => element.Name.LocalName == "spPr") is not { } properties)
        {
            return;
        }

        AddFrom(style.Element(s_drawing + "fillRef"), index => index >= 1001 ? Entry("bgFillStyleLst", index - 1000) : Entry("fillStyleLst", index), IsFill);
        AddFrom(style.Element(s_drawing + "lnRef"), index => Entry("lnStyleLst", index), static element => element.Name.LocalName == "ln");
        AddFrom(
            style.Element(s_drawing + "effectRef"),
            index => Entry("effectStyleLst", index)?.Elements().FirstOrDefault(static element => element.Name.LocalName is "effectLst" or "effectDag"),
            static element => element.Name.LocalName is "effectLst" or "effectDag");
        if (style.Element(s_drawing + "fontRef") is { } font)
        {
            ResolveFont(shape, font);
        }

        style.Remove();

        XElement? Entry(string list, int index)
        {
            return index > 0 ? _matrix?.Element(s_drawing + list)?.Elements().ElementAtOrDefault(index - 1) : null;
        }

        void AddFrom(XElement? reference, Func<int, XElement?> find, Func<XElement, bool> isDeclared)
        {
            if (reference is null || !int.TryParse((string?)reference.Attribute("idx"), NumberStyles.None, CultureInfo.InvariantCulture, out int index) || find(index) is not { } entry)
            {
                return;
            }

            XElement copy = Fill(entry, reference.Elements().FirstOrDefault());
            XElement? declared = properties.Elements().FirstOrDefault(isDeclared);
            if (declared is null)
            {
                Insert(properties, copy);
            }
            else if (declared.Name.LocalName == "ln")
            {
                // A line that says only some of its properties takes the others from the style.
                foreach (XAttribute attribute in copy.Attributes().Where(attribute => declared.Attribute(attribute.Name) is null))
                {
                    declared.Add(new XAttribute(attribute));
                }

                foreach (XElement child in copy.Elements().Where(child => !declared.Elements().Any(own => LineGroup(own) == LineGroup(child))).ToList())
                {
                    Insert(declared, new XElement(child));
                }
            }
        }
    }

    // The text of the shape gets the font and the color of the reference where it has none.
    private static void ResolveFont(XElement shape, XElement reference)
    {
        string? kind = (string?)reference.Attribute("idx") switch
        {
            "major" => "mj",
            "minor" => "mn",
            _ => null,
        };
        foreach (XElement run in shape.Elements().Where(static element => element.Name.LocalName == "txBody").Descendants()
            .Where(static element => element.Name == s_drawing + "r" || element.Name == s_drawing + "fld" || element.Name == s_drawing + "br").ToList())
        {
            if (run.Element(s_drawing + "rPr") is not { } properties)
            {
                properties = new XElement(s_drawing + "rPr");
                run.AddFirst(properties);
            }

            if (reference.Elements().FirstOrDefault() is { } color && !properties.Elements().Any(IsFill))
            {
                var fill = new XElement(s_drawing + "solidFill", new XElement(color));
                if (properties.Element(s_drawing + "ln") is { } line)
                {
                    line.AddAfterSelf(fill);
                }
                else
                {
                    properties.AddFirst(fill);
                }
            }

            if (kind is not null && properties.Element(s_drawing + "latin") is null)
            {
                var latin = new XElement(s_drawing + "latin", new XAttribute("typeface", "+" + kind + "-lt"));
                XElement? next = properties.Elements().FirstOrDefault(static element => element.Name.LocalName is "ea" or "cs" or "sym" or "hlinkClick" or "hlinkMouseOver" or "rtl" or "extLst");
                if (next is null)
                {
                    properties.Add(latin);
                }
                else
                {
                    next.AddBeforeSelf(latin);
                }
            }
        }
    }

    // An entry of the style matrix with the color of the reference in the place of phClr, whose own transforms come after those of the color.
    private static XElement Fill(XElement entry, XElement? color)
    {
        var copy = new XElement(entry);
        foreach (XElement placeholder in copy.Descendants(s_drawing + "schemeClr").Where(static element => (string?)element.Attribute("val") == "phClr").ToList())
        {
            if (color is not null)
            {
                placeholder.ReplaceWith(new XElement(color.Name, color.Attributes(), color.Nodes(), placeholder.Nodes()));
            }
        }

        return copy;
    }

    private static bool IsFill(XElement element)
    {
        return element.Name.LocalName is "noFill" or "solidFill" or "gradFill" or "blipFill" or "pattFill" or "grpFill";
    }

    private static int LineGroup(XElement element)
    {
        return element.Name.LocalName switch
        {
            "prstDash" or "custDash" => 1,
            "round" or "bevel" or "miter" => 2,
            "headEnd" => 3,
            "tailEnd" => 4,
            "extLst" => 5,
            _ => 0,
        };
    }

    // Puts a child of a:spPr or a:ln at its place in the sequence of the schema.
    private static void Insert(XElement parent, XElement child)
    {
        bool isLine = parent.Name.LocalName == "ln";
        int rank = isLine ? LineGroup(child) : ShapeGroup(child);
        XElement? next = parent.Elements().FirstOrDefault(element => (isLine ? LineGroup(element) : ShapeGroup(element)) > rank);
        if (next is null)
        {
            parent.Add(child);
        }
        else
        {
            next.AddBeforeSelf(child);
        }
    }

    private static int ShapeGroup(XElement element)
    {
        return element.Name.LocalName switch
        {
            "xfrm" => 0,
            "custGeom" or "prstGeom" => 1,
            "ln" => 3,
            "effectLst" or "effectDag" => 4,
            "scene3d" => 5,
            "sp3d" => 6,
            "extLst" => 7,
            _ => 2,
        };
    }
}
