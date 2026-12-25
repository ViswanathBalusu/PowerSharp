// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Colors;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>How a font of a workbook is underlined.</summary>
internal enum CellUnderline
{
    None = 0,
    Single = 1,
    Double = 2,
}

/// <summary>Whether text of a workbook is raised or lowered.</summary>
internal enum CellScript
{
    Baseline = 0,
    Superscript = 1,
    Subscript = 2,
}

/// <summary>Which font of the theme a font of a workbook is.</summary>
internal enum CellFontScheme
{
    None = 0,
    Major = 1,
    Minor = 2,
}

/// <summary>A font of a workbook: <c>x:font</c>, or the <c>x:rPr</c> of a run.</summary>
internal sealed record CellFont
{
    internal static CellFont Default { get; } = new();

    internal string? Name { get; init; }

    /// <summary>Gets the size in points, or <see langword="null"/> when the file has none.</summary>
    internal double? Size { get; init; }

    internal bool Bold { get; init; }

    internal bool Italic { get; init; }

    internal bool Strikethrough { get; init; }

    internal CellUnderline Underline { get; init; }

    internal CellScript Script { get; init; }

    internal CellFontScheme Scheme { get; init; }

    internal WorkbookColor? Color { get; init; }
}

/// <summary>The stop of a gradient of a cell: its place from 0 to 1 and its color.</summary>
internal readonly record struct CellGradientStop(double Position, WorkbookColor Color);

/// <summary>The gradient of a cell (<c>x:gradientFill</c>).</summary>
/// <param name="IsPath">Whether the gradient goes out from a rectangle instead of along a line.</param>
/// <param name="Degree">The direction of a linear gradient in degrees, clockwise from left to right.</param>
/// <param name="Stops">The stops in the order of the file.</param>
internal sealed record CellGradient(bool IsPath, double Degree, IReadOnlyList<CellGradientStop> Stops);

/// <summary>The fill of a cell.</summary>
/// <param name="Pattern">The <c>patternType</c>: <c>none</c>, <c>solid</c> or the name of a pattern.</param>
/// <param name="Foreground">The color of a solid fill and of the lines and dots of a pattern.</param>
/// <param name="Background">The color behind a pattern.</param>
/// <param name="Gradient">The gradient, which is there instead of a pattern, or <see langword="null"/>.</param>
internal sealed record CellFill(string Pattern, WorkbookColor? Foreground, WorkbookColor? Background, CellGradient? Gradient)
{
    internal static CellFill None { get; } = new("none", null, null, null);
}

/// <summary>One line of the border of a cell: its style name, such as <c>thin</c>, and its color.</summary>
internal readonly record struct CellBorderLine(string Style, WorkbookColor Color);

/// <summary>The border of a cell. A side without a line is <see langword="null"/>.</summary>
internal sealed record CellBorder
{
    internal static CellBorder None { get; } = new();

    internal CellBorderLine? Left { get; init; }

    internal CellBorderLine? Right { get; init; }

    internal CellBorderLine? Top { get; init; }

    internal CellBorderLine? Bottom { get; init; }

    internal CellBorderLine? Diagonal { get; init; }

    internal bool DiagonalUp { get; init; }

    internal bool DiagonalDown { get; init; }
}

/// <summary>The alignment of a cell; the names are those of the file.</summary>
internal sealed record CellAlignment
{
    internal static CellAlignment Default { get; } = new();

    internal string Horizontal { get; init; } = "general";

    internal string Vertical { get; init; } = "bottom";

    internal bool WrapText { get; init; }

    internal int Indent { get; init; }

    internal int TextRotation { get; init; }

    internal int ReadingOrder { get; init; }
}

/// <summary>The look of a cell: what an entry of <c>x:cellXfs</c> refers to (spec 31 FR-IMP-421).</summary>
internal sealed record CellStyle(CellFont Font, CellFill Fill, CellBorder Border, CellAlignment Alignment)
{
    internal static CellStyle Default { get; } = new(CellFont.Default, CellFill.None, CellBorder.None, CellAlignment.Default);
}

/// <summary>
/// The cell formats of a workbook with their fonts, fills, borders and alignments. The number formats are those of <see cref="WorkbookStyles"/>, which the workbook of a
/// chart uses too.
/// </summary>
internal sealed class CellStyleTable
{
    private readonly CellStyle[] _styles;

    private CellStyleTable(CellStyle[] styles, CellFont defaultFont)
    {
        _styles = styles;
        DefaultFont = defaultFont;
    }

    /// <summary>Gets the first font of the workbook, which is the font of the default style.</summary>
    internal CellFont DefaultFont { get; }

    /// <summary>Gets the number of cell formats.</summary>
    internal int Count => _styles.Length;

    /// <summary>Gets a cell format; the default one for an index that the workbook does not have.</summary>
    internal CellStyle this[int index] => (uint)index < (uint)_styles.Length ? _styles[index] : CellStyle.Default;

    /// <summary>Reads the styles part of a workbook. A part that is missing or damaged gives a table without formats; the damage was reported with the number formats.</summary>
    internal static CellStyleTable Load(WorkbookPackageSource? source)
    {
        if (source?.FindWorkbookRelatedPart(OoxmlNamespaces.TransitionalRelationshipTypePrefix + "styles") is { } part)
        {
            // The number formats are read first: they check the limit and report a damaged part.
            if (source.Styles.IsPresent)
            {
                try
                {
                    using Stream stream = part.OpenRead();
                    using XmlReader reader = new NamespaceNormalizingReader(SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, source.Scope, part.Name.Value));
                    return Read(reader);
                }
                catch (Exception exception) when (exception is XmlException || WorkbookPackageReader.IsDamage(exception))
                {
                    // The same part was read before, so this is only for safety.
                }
            }
        }

        return new CellStyleTable([], CellFont.Default);
    }

    /// <summary>Reads the properties of a run of a rich string.</summary>
    /// <param name="xml">The <c>x:rPr</c> element, as <see cref="SharedStringRun.PropertiesXml"/> keeps it.</param>
    /// <param name="source">The package of the workbook.</param>
    /// <returns>The font.</returns>
    internal static CellFont ReadRunFont(string xml, WorkbookPackageSource source)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, source.Scope, "/xl/sharedStrings.xml");
        return reader.MoveToContent() == XmlNodeType.Element ? ReadFont(reader) : CellFont.Default;
    }

    private static CellStyleTable Read(XmlReader reader)
    {
        var fonts = new List<CellFont>();
        var fills = new List<CellFill>();
        var borders = new List<CellBorder>();
        var formats = new List<CellStyle>();
        if (reader.MoveToContent() == XmlNodeType.Element)
        {
            ForEachChild(reader, name =>
            {
                switch (name)
                {
                    case "fonts":
                        ReadList(reader, "font", () => fonts.Add(ReadFont(reader)));
                        break;
                    case "fills":
                        ReadList(reader, "fill", () => fills.Add(ReadFill(reader)));
                        break;
                    case "borders":
                        ReadList(reader, "border", () => borders.Add(ReadBorder(reader)));
                        break;
                    case "cellXfs":
                        ReadList(reader, "xf", () => formats.Add(ReadFormat(reader, fonts, fills, borders)));
                        break;
                    default:
                        reader.Skip();
                        break;
                }
            });
        }

        return new CellStyleTable([.. formats], fonts.Count > 0 ? fonts[0] : CellFont.Default);
    }

    // The flags applyFont, applyFill and so on do not count: the application shows what the entry refers to whatever they say.
    private static CellStyle ReadFormat(XmlReader reader, List<CellFont> fonts, List<CellFill> fills, List<CellBorder> borders)
    {
        CellFont font = Find(fonts, reader.GetAttribute("fontId"), CellFont.Default);
        CellFill fill = Find(fills, reader.GetAttribute("fillId"), CellFill.None);
        CellBorder border = Find(borders, reader.GetAttribute("borderId"), CellBorder.None);
        CellAlignment alignment = CellAlignment.Default;
        ForEachChild(reader, name =>
        {
            if (name == "alignment")
            {
                alignment = new CellAlignment
                {
                    Horizontal = reader.GetAttribute("horizontal") ?? "general",
                    Vertical = reader.GetAttribute("vertical") ?? "bottom",
                    WrapText = ReadFlag(reader, "wrapText", false),
                    Indent = ReadInteger(reader, "indent", 0),
                    TextRotation = ReadInteger(reader, "textRotation", 0),
                    ReadingOrder = ReadInteger(reader, "readingOrder", 0),
                };
            }

            reader.Skip();
        });
        return new CellStyle(font, fill, border, alignment);
    }

    private static T Find<T>(List<T> list, string? id, T missing)
    {
        return int.TryParse(id ?? "0", NumberStyles.None, CultureInfo.InvariantCulture, out int index) && index < list.Count ? list[index] : missing;
    }

    // Reads x:font or x:rPr and consumes the element.
    private static CellFont ReadFont(XmlReader reader)
    {
        CellFont font = CellFont.Default;
        ForEachChild(reader, name =>
        {
            switch (name)
            {
                case "name":
                case "rFont":
                    font = font with { Name = reader.GetAttribute("val") is { Length: > 0 } typeface ? typeface : null };
                    break;
                case "sz":
                    font = font with { Size = ReadNumber(reader, "val") is > 0 and <= 1_000 and { } size ? size : null };
                    break;
                case "b":
                    font = font with { Bold = ReadFlag(reader, "val", true) };
                    break;
                case "i":
                    font = font with { Italic = ReadFlag(reader, "val", true) };
                    break;
                case "strike":
                    font = font with { Strikethrough = ReadFlag(reader, "val", true) };
                    break;
                case "u":
                    font = font with
                    {
                        Underline = reader.GetAttribute("val") switch
                        {
                            "none" => CellUnderline.None,
                            "double" or "doubleAccounting" => CellUnderline.Double,
                            _ => CellUnderline.Single,
                        },
                    };
                    break;
                case "vertAlign":
                    font = font with
                    {
                        Script = reader.GetAttribute("val") switch
                        {
                            "superscript" => CellScript.Superscript,
                            "subscript" => CellScript.Subscript,
                            _ => CellScript.Baseline,
                        },
                    };
                    break;
                case "scheme":
                    font = font with
                    {
                        Scheme = reader.GetAttribute("val") switch
                        {
                            "major" => CellFontScheme.Major,
                            "minor" => CellFontScheme.Minor,
                            _ => CellFontScheme.None,
                        },
                    };
                    break;
                case "color":
                    font = font with { Color = ReadColor(reader) };
                    break;
                default:
                    break;
            }

            reader.Skip();
        });
        return font;
    }

    private static CellFill ReadFill(XmlReader reader)
    {
        CellFill fill = CellFill.None;
        ForEachChild(reader, name =>
        {
            switch (name)
            {
                case "patternFill":
                    string pattern = reader.GetAttribute("patternType") ?? "none";
                    WorkbookColor? foreground = null;
                    WorkbookColor? background = null;
                    ForEachChild(reader, child =>
                    {
                        if (child == "fgColor")
                        {
                            foreground = ReadColor(reader);
                        }
                        else if (child == "bgColor")
                        {
                            background = ReadColor(reader);
                        }

                        reader.Skip();
                    });
                    fill = new CellFill(pattern, foreground, background, null);
                    break;
                case "gradientFill":
                    fill = ReadGradient(reader);
                    break;
                default:
                    reader.Skip();
                    break;
            }
        });
        return fill;
    }

    private static CellFill ReadGradient(XmlReader reader)
    {
        bool isPath = reader.GetAttribute("type") == "path";
        double degree = ReadNumber(reader, "degree") ?? 0;
        var stops = new List<CellGradientStop>();
        ReadList(reader, "stop", () =>
        {
            double position = Math.Clamp(ReadNumber(reader, "position") ?? 0, 0, 1);
            WorkbookColor color = default;
            ForEachChild(reader, child =>
            {
                if (child == "color")
                {
                    color = ReadColor(reader);
                }

                reader.Skip();
            });
            stops.Add(new CellGradientStop(position, color));
        });
        return stops.Count == 0 ? CellFill.None : new CellFill("none", null, null, new CellGradient(isPath, degree, stops));
    }

    private static CellBorder ReadBorder(XmlReader reader)
    {
        CellBorder border = new() { DiagonalUp = ReadFlag(reader, "diagonalUp", false), DiagonalDown = ReadFlag(reader, "diagonalDown", false) };
        ForEachChild(reader, name =>
        {
            string style = reader.GetAttribute("style") ?? "none";
            WorkbookColor color = default;
            ForEachChild(reader, child =>
            {
                if (child == "color")
                {
                    color = ReadColor(reader);
                }

                reader.Skip();
            });
            CellBorderLine? line = style == "none" ? null : new CellBorderLine(style, color);
            border = name switch
            {
                // The Strict names of the sides are start and end.
                "left" or "start" => border with { Left = line },
                "right" or "end" => border with { Right = line },
                "top" => border with { Top = line },
                "bottom" => border with { Bottom = line },
                "diagonal" => border with { Diagonal = line },
                _ => border,
            };
        });
        return border;
    }

    // The attributes of the element that the reader is on; the caller skips the element.
    private static WorkbookColor ReadColor(XmlReader reader)
    {
        double tint = ReadNumber(reader, "tint") ?? 0;
        if (reader.GetAttribute("rgb") is { Length: 6 or 8 } rgb && Rgb24.TryParseHex(rgb.AsSpan(rgb.Length - 6), out Rgb24 color))
        {
            return new WorkbookColor(WorkbookColorKind.Rgb, color, 0, tint);
        }

        if (ReadInteger(reader, "theme", -1) is >= 0 and int theme)
        {
            return new WorkbookColor(WorkbookColorKind.Theme, default, theme, tint);
        }

        return ReadInteger(reader, "indexed", -1) is >= 0 and int index ? new WorkbookColor(WorkbookColorKind.Indexed, default, index, tint) : default;
    }

    private static int ReadInteger(XmlReader reader, string attribute, int missing)
    {
        return int.TryParse(reader.GetAttribute(attribute), NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : missing;
    }

    private static double? ReadNumber(XmlReader reader, string attribute)
    {
        return double.TryParse(reader.GetAttribute(attribute), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value) ? value : null;
    }

    private static bool ReadFlag(XmlReader reader, string attribute, bool missing)
    {
        return reader.GetAttribute(attribute) switch
        {
            "1" or "true" or "on" => true,
            "0" or "false" or "off" => false,
            _ => missing,
        };
    }

    private static void ReadList(XmlReader reader, string name, Action read)
    {
        ForEachChild(reader, child =>
        {
            if (child == name)
            {
                read();
            }
            else
            {
                reader.Skip();
            }
        });
    }

    // Calls the action on each child of the main namespace, which consumes the child, and consumes the element itself.
    private static void ForEachChild(XmlReader reader, Action<string> child)
    {
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return;
        }

        int depth = reader.Depth;
        reader.Read();
        while (!SpreadsheetXml.AtEnd(reader, depth))
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
            }
            else if (reader.NamespaceURI != SpreadsheetXml.Main)
            {
                reader.Skip();
            }
            else
            {
                child(reader.LocalName);
            }
        }

        reader.Read();
    }
}
