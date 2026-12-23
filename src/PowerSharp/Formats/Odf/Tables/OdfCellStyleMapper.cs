// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Odf.Formatting;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Tables.Effective;

namespace PowerSharp.Formats.Odf.Tables;

/// <summary>What a cell style says, resolved through its parents (FR-ODP-234).</summary>
/// <param name="Text">The layers of the default paragraph and text properties of the cell.</param>
/// <param name="Fill">The fill, or <see langword="null"/> when the style says nothing about it.</param>
/// <param name="Left">The left border; a border that is switched off has no fill, and <see langword="null"/> says nothing.</param>
/// <param name="Right">The right border.</param>
/// <param name="Top">The top border.</param>
/// <param name="Bottom">The bottom border.</param>
internal sealed record OdfCellStyle(OdfStyleLayers Text, Fill? Fill, LineProperties? Left, LineProperties? Right, LineProperties? Top, LineProperties? Bottom)
{
    /// <summary>Gets the left inner margin.</summary>
    public Length? PaddingLeft { get; init; }

    /// <summary>Gets the right inner margin.</summary>
    public Length? PaddingRight { get; init; }

    /// <summary>Gets the top inner margin.</summary>
    public Length? PaddingTop { get; init; }

    /// <summary>Gets the bottom inner margin.</summary>
    public Length? PaddingBottom { get; init; }

    /// <summary>Gets the vertical alignment.</summary>
    public TextAnchor? Anchor { get; init; }

    /// <summary>Gets the direction of the text.</summary>
    public VerticalTextKind? Vertical { get; init; }

    /// <summary>Gets the border of an edge.</summary>
    /// <param name="edge">The edge.</param>
    /// <returns>The border, or <see langword="null"/>.</returns>
    public LineProperties? BorderOf(CellEdge edge)
    {
        return edge switch
        {
            CellEdge.Left => Left,
            CellEdge.Right => Right,
            CellEdge.Top => Top,
            _ => Bottom,
        };
    }

    /// <summary>Declares the margins, the alignment and the direction of the text on a cell; the table reader sets the fill and the borders.</summary>
    /// <param name="format">The format of the cell.</param>
    public void ApplyTo(CellFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        format.MarginLeft = PaddingLeft;
        format.MarginRight = PaddingRight;
        format.MarginTop = PaddingTop;
        format.MarginBottom = PaddingBottom;
        format.Anchor = Anchor;
        format.Vertical = Vertical;
    }
}

/// <summary>
/// Maps the styles of table cells (T23.09.02, FR-ODP-234): vertical alignment, borders, padding, direction, fill and the default text formatting.
/// </summary>
/// <remarks>
/// The standard has the borders, the padding and the alignment in <c>style:table-cell-properties</c>. LibreOffice Impress writes them into the paragraph
/// and graphic properties of the cell style, and refers to graphic styles as cell styles; all of them are read. Along a chain of styles the nearest style
/// that says something wins, whether it says it for one side or for all four.
/// </remarks>
internal sealed class OdfCellStyleMapper
{
    // The keywords of a border width, in the sizes that browsers use for them (1, 3 and 5 pixels).
    private static readonly Length s_thin = new(9_525);
    private static readonly Length s_medium = new(28_575);
    private static readonly Length s_thick = new(47_625);
    private static readonly OdfPropertyGroup[] s_boxGroups = [OdfPropertyGroup.TableCell, OdfPropertyGroup.Paragraph, OdfPropertyGroup.Graphic];
    private static readonly OdfPropertyGroup[] s_areaGroups = [OdfPropertyGroup.TableCell, OdfPropertyGroup.Graphic];

    private readonly OdfReadContext _document;
    private readonly Dictionary<(string? Name, OdfStyleSource Source), OdfCellStyle?> _styles = [];

    /// <summary>Creates the mapper of a document.</summary>
    /// <param name="document">The document.</param>
    public OdfCellStyleMapper(OdfReadContext document)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
    }

    /// <summary>Maps a cell style; a style is mapped once per document.</summary>
    /// <param name="name">The name of the style.</param>
    /// <param name="source">The part the name was read in.</param>
    /// <param name="location">Where the name is, for reports.</param>
    /// <returns>The style, or <see langword="null"/> when there is no name or no such style.</returns>
    public OdfCellStyle? Map(string? name, OdfStyleSource source, DiagnosticLocation? location)
    {
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        if (!_styles.TryGetValue((name, source), out OdfCellStyle? mapped))
        {
            mapped = Find(name, source, location) is { } style ? Map(style, source, location) : null;
            _styles.Add((name, source), mapped);
        }

        return mapped;
    }

    /// <summary>Reads a border: a width, a line style and a color, in any order.</summary>
    /// <param name="text">The value of <c>fo:border</c> or of one of its sides.</param>
    /// <param name="widths">The value of <c>style:border-line-width</c>: the inner line, the gap and the outer line of a double border.</param>
    /// <param name="line">The border; one that is switched off has no fill.</param>
    /// <returns>Whether the text is a border.</returns>
    public static bool TryParseBorder(string text, string? widths, out LineProperties line)
    {
        ArgumentNullException.ThrowIfNull(text);
        line = new LineProperties(fill: Fill.None);
        Length? width = null;
        Rgb24? color = null;
        string? style = null;
        foreach (string token in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (OdfLength.TryParse(token, out Length length) && length >= Length.Zero && width is null)
            {
                width = length;
            }
            else if (OdfColor.TryParse(token, out Rgb24 rgb) && color is null)
            {
                color = rgb;
            }
            else if (width is null && token is "thin" or "medium" or "thick")
            {
                width = token == "thin" ? s_thin : token == "medium" ? s_medium : s_thick;
            }
            else if (style is null && IsLineStyle(token))
            {
                style = token;
            }
            else
            {
                return false;
            }
        }

        if (style is "none" or "hidden" || width == Length.Zero)
        {
            return true;
        }

        if (style is null)
        {
            // Without a line style there is no border, as in the property of CSS that the attribute follows.
            return width is not null || color is not null;
        }

        if (style == "double" && widths is not null && TryParseWidths(widths, out Length total))
        {
            width = total;
        }

        line = new LineProperties(
            width: Length.Min(width ?? s_medium, LineProperties.MaxWidth),
            fill: new SolidFill(ColorSpec.FromSrgb(color ?? default)),
            compound: style == "double" ? CompoundLine.Double : null,
            dash: DashOf(style));
        return true;
    }

    // LibreOffice adds the names after "outset" to those of XSL.
    private static bool IsLineStyle(string token)
    {
        return token is "none" or "hidden" or "solid" or "double" or "dotted" or "dashed" or "groove" or "ridge" or "inset" or "outset"
            or "fine-dashed" or "dash-dot" or "dash-dot-dot" or "double-thin";
    }

    private static PresetDash? DashOf(string style)
    {
        return style switch
        {
            "dotted" => new PresetDash(PresetLineDash.SystemDot),
            "dashed" => new PresetDash(PresetLineDash.Dash),
            "fine-dashed" => new PresetDash(PresetLineDash.SystemDash),
            "dash-dot" => new PresetDash(PresetLineDash.DashDot),
            "dash-dot-dot" => new PresetDash(PresetLineDash.LargeDashDotDot),
            _ => null,
        };
    }

    private static bool TryParseWidths(string text, out Length total)
    {
        total = default;
        string[] parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3)
        {
            return false;
        }

        Int128 sum = 0;
        foreach (string part in parts)
        {
            if (!OdfLength.TryParse(part, out Length length) || length < Length.Zero)
            {
                return false;
            }

            sum += length.Emu;
        }

        total = new Length((long)Int128.Min(sum, LineProperties.MaxWidth.Emu));
        return total > Length.Zero;
    }

    private OdfStyle? Find(string name, OdfStyleSource source, DiagnosticLocation? location)
    {
        return _document.Index.TryFind(OdfStyleFamily.TableCell, name, source, out OdfStyle style) || _document.Resolver.TryFindReferenced(OdfStyleFamily.Graphic, name, source, location, out style)
            ? style
            : null;
    }

    private OdfCellStyle Map(OdfStyle style, OdfStyleSource source, DiagnosticLocation? location)
    {
        OdfStyleChain chain = _document.Resolver.GetChain(style);
        OdfStyleLayers layers = OdfStyleLayers.Create(_document.Resolver, _document.Index).WithChain(style);
        var styles = new List<OdfStyle>(chain.Styles);
        bool isCell = string.Equals(style.FamilyName, OdfStyleFamilies.NameOf(OdfStyleFamily.TableCell), StringComparison.Ordinal);
        if (isCell && chain.DefaultStyle is null && chain.Styles[^1].ParentName is null && chain.Styles[^1].Kind == OdfStyleKind.Automatic
            && _document.Index.TryFindCommon(OdfStyleFamily.Graphic, "standard", out OdfStyle standard))
        {
            // LibreOffice writes only what a cell adds to the default style of drawings and leaves the parent out (seen in files of LibreOffice 26.8).
            layers = layers.WithChain(standard);
            styles.AddRange(_document.Resolver.GetChain(standard).Styles);
        }

        layers = layers.WithDefault(style.FamilyName);
        if (chain.DefaultStyle is { } defaults && isCell)
        {
            styles.Add(defaults);
        }

        return new OdfCellStyle(
            layers,
            MapFill(layers, styles, source, location),
            MapBorder(styles, "-left", location),
            MapBorder(styles, "-right", location),
            MapBorder(styles, "-top", location),
            MapBorder(styles, "-bottom", location))
        {
            PaddingLeft = MapPadding(styles, "-left", location),
            PaddingRight = MapPadding(styles, "-right", location),
            PaddingTop = MapPadding(styles, "-top", location),
            PaddingBottom = MapPadding(styles, "-bottom", location),
            Anchor = MapAnchor(styles, location),
            Vertical = MapDirection(styles, location),
        };
    }

    private Fill? MapFill(OdfStyleLayers layers, List<OdfStyle> styles, OdfStyleSource source, DiagnosticLocation? location)
    {
        foreach (OdfStyle style in styles)
        {
            // The graphic properties win over the background color of the same style.
            if (style.TryGetProperty(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill", out _) || style.TryGetProperty(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill-color", out _))
            {
                return new OdfFillMapper(_document).Map(layers, OdfPropertyGroup.Graphic, source, location);
            }

            if (Get(style, s_areaGroups, OdfNamespace.Fo, "background-color") is { } text)
            {
                if (text == "transparent")
                {
                    return Fill.None;
                }

                if (OdfColor.TryRead(text, _document.Scope, "fo:background-color", location, out Rgb24 color))
                {
                    return new SolidFill(ColorSpec.FromSrgb(color));
                }
            }
        }

        return null;
    }

    private LineProperties? MapBorder(List<OdfStyle> styles, string side, DiagnosticLocation? location)
    {
        foreach (OdfStyle style in styles)
        {
            if ((Get(style, s_boxGroups, OdfNamespace.Fo, "border" + side) ?? Get(style, s_boxGroups, OdfNamespace.Fo, "border")) is not { } text)
            {
                continue;
            }

            string? widths = Get(style, s_boxGroups, OdfNamespace.Style, "border-line-width" + side) ?? Get(style, s_boxGroups, OdfNamespace.Style, "border-line-width");
            if (TryParseBorder(text, widths, out LineProperties line))
            {
                return line;
            }

            OdfValueSupport.ReportInvalid(_document.Scope, "fo:border" + side, location);
            return null;
        }

        return null;
    }

    private Length? MapPadding(List<OdfStyle> styles, string side, DiagnosticLocation? location)
    {
        foreach (OdfStyle style in styles)
        {
            if ((Get(style, s_boxGroups, OdfNamespace.Fo, "padding" + side) ?? Get(style, s_boxGroups, OdfNamespace.Fo, "padding")) is { } text)
            {
                if (!OdfLength.TryRead(text, _document.Scope, "fo:padding" + side, location, out Length value))
                {
                    return null;
                }

                if (value >= Length.Zero && value.Emu <= int.MaxValue)
                {
                    return value;
                }

                OdfValueSupport.ReportInvalid(_document.Scope, "fo:padding" + side, location);
                return null;
            }
        }

        return null;
    }

    private TextAnchor? MapAnchor(List<OdfStyle> styles, DiagnosticLocation? location)
    {
        foreach (OdfStyle style in styles)
        {
            if ((Get(style, s_areaGroups, OdfNamespace.Style, "vertical-align") ?? Get(style, s_areaGroups, OdfNamespace.Draw, "textarea-vertical-align")) is not { } text)
            {
                continue;
            }

            switch (text)
            {
                case "top" or "justify":
                    return TextAnchor.Top;
                case "middle":
                    return TextAnchor.Center;
                case "bottom":
                    return TextAnchor.Bottom;
                case "automatic":
                    return null;
                default:
                    OdfValueSupport.ReportInvalid(_document.Scope, "style:vertical-align", location);
                    return null;
            }
        }

        return null;
    }

    private VerticalTextKind? MapDirection(List<OdfStyle> styles, DiagnosticLocation? location)
    {
        foreach (OdfStyle style in styles)
        {
            // Text that is turned by a right angle is a direction of the model; it has no other angles.
            if (Get(style, s_areaGroups, OdfNamespace.Style, "rotation-angle") is { } angle
                && OdfAngle.TryParse(angle, false, out Angle turned, out _)
                && turned != Angle.Zero)
            {
                double degrees = ((turned.Degrees % 360) + 360) % 360;
                if (degrees is 90 or 270)
                {
                    return degrees is 90 ? VerticalTextKind.Vertical270 : VerticalTextKind.Vertical;
                }

                _document.Scope.Diagnostics.Report(PowerSharp.Diagnostics.DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, location, deduplicationKey: "odf.cell.rotation");
            }

            string? mode = _document.Options.ReadExtensions ? Get(style, s_boxGroups, OdfNamespace.Loext, "writing-mode") : null;
            mode ??= Get(style, s_boxGroups, OdfNamespace.Style, "writing-mode");
            switch (mode)
            {
                case null or "page":
                    break;
                case "lr-tb" or "rl-tb" or "lr" or "rl":
                    return null;
                case "tb-rl" or "tb":
                    return VerticalTextKind.EastAsianVertical;
                case "tb-lr":
                    return VerticalTextKind.MongolianVertical;
                case "tb-rl90":
                    return VerticalTextKind.Vertical;
                case "bt-lr":
                    return VerticalTextKind.Vertical270;
                default:
                    OdfValueSupport.ReportInvalid(_document.Scope, "style:writing-mode", location);
                    return null;
            }
        }

        return null;
    }

    private static string? Get(OdfStyle style, OdfPropertyGroup[] groups, OdfNamespace ns, string localName)
    {
        foreach (OdfPropertyGroup group in groups)
        {
            if (style.TryGetProperty(group, ns, localName, out string value))
            {
                return value.Trim();
            }
        }

        return null;
    }
}
