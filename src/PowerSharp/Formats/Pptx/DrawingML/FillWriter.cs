// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>
/// Writes the fill records of chapter 10 as the fill choice of DrawingML (<c>EG_FillProperties</c>: <c>a:noFill</c>, <c>a:solidFill</c>, <c>a:gradFill</c>,
/// <c>a:blipFill</c>, <c>a:pattFill</c>, <c>a:grpFill</c>), the inverse of <see cref="FillReader"/> (spec 10 sections 5.1 to 5.4, SR-FMT-001, SR-FMT-003, SR-FMT-015).
/// One writer serves every container that holds a fill (<c>p:spPr</c>, <c>p:grpSpPr</c>, <c>p:bgPr</c>, <c>a:tcPr</c>, <c>a:rPr</c>, <c>a:ln</c>, the theme style lists,
/// <c>c:spPr</c>, <c>a:fillOverlay</c>): the container's writer calls <see cref="Write"/> at the schema position of the fill, after the children that precede it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Mapping.</b> <see cref="NoFill"/> is <c>a:noFill</c> and <see cref="GroupFill"/> is <c>a:grpFill</c>. A <see cref="SolidFill"/> writes its color with
/// <see cref="DrawingColorWriter"/> (SR-FMT-002). A <see cref="GradientFill"/> writes <c>flip</c> and <c>rotWithShape</c>, then <c>a:gsLst</c> (when it has stops), then
/// <c>a:lin</c> or <c>a:path</c>, then <c>a:tileRect</c> (SR-FMT-015); each stop writes <c>pos</c> and its color. A <see cref="PatternFill"/> writes <c>prst</c> (the raw token of
/// an unknown preset), <c>a:fgClr</c> and <c>a:bgClr</c>. A <see cref="PictureFill"/> is written by <see cref="BlipWriter"/>. A <see langword="null"/> fill writes nothing,
/// so the container inherits.
/// </para>
/// <para>
/// <b>Defaults.</b> Attributes with a nullable model slot are written when the record declares them. An attribute whose slot cannot tell a written default from an absent
/// attribute (<c>gradFill@flip</c>, <c>lin@ang</c>, the attributes of <c>a:tile</c>) is left out at its schema default unless the reader recorded it in
/// <see cref="FillReadDetails.DeclaredAttributes"/>. <c>lin@ang</c> has no schema default: it is written when it is not 0, when it was read, and always for a fill that was not
/// read (no details), as Office writes it. The sides of a <c>CT_RelativeRect</c> are left out at 0 (SR-CORE-043).
/// </para>
/// <para>
/// <b>What the records cannot hold.</b> The <see cref="FillReadDetails"/> that the reader returned beside the record is given back here: the token of an attribute that is
/// not in its simple type is written while the record still holds the value that the reader read it as, and every preserved element goes back at the end of the element that
/// held it (<c>gs[n]</c> is the stop at index n). Details whose element the record no longer has are left out, so stale details of a replaced fill do no harm.
/// </para>
/// </remarks>
internal static class FillWriter
{
    private const string NoFillName = "noFill";
    private const string SolidFillName = "solidFill";
    private const string GradFillName = "gradFill";
    private const string PattFillName = "pattFill";
    private const string GrpFillName = "grpFill";

    private static readonly PptxAttributeOrder s_gradFillOrder = new("flip", "rotWithShape");
    private static readonly PptxAttributeOrder s_stopOrder = new("pos");
    private static readonly PptxAttributeOrder s_linearOrder = new("ang", "scaled");
    private static readonly PptxAttributeOrder s_pathOrder = new("path");
    private static readonly PptxAttributeOrder s_patternOrder = new("prst");
    private static readonly PptxAttributeOrder s_rectOrder = new("l", "t", "r", "b");

    /// <summary>Gets the local name of the element that a fill is written as.</summary>
    /// <param name="fill">The fill.</param>
    /// <returns><c>noFill</c>, <c>solidFill</c>, <c>gradFill</c>, <c>blipFill</c>, <c>pattFill</c> or <c>grpFill</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fill"/> is <see langword="null"/>.</exception>
    public static string GetElementName(Fill fill)
    {
        ArgumentNullException.ThrowIfNull(fill);
        return fill switch
        {
            NoFill => NoFillName,
            SolidFill => SolidFillName,
            GradientFill => GradFillName,
            PictureFill => "blipFill",
            PatternFill => PattFillName,
            _ => GrpFillName,
        };
    }

    /// <summary>Registers on the root of the part the namespaces that <see cref="Write"/> uses for a fill (FR-PPTX-061): <c>a</c>, and <c>r</c>, <c>a14</c> and <c>asvg</c> for the blip of a picture fill.</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="fill">The fill, or <see langword="null"/> for a slot without one.</param>
    /// <param name="details">What the reader kept beside the fill, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="namespaces"/> is <see langword="null"/>.</exception>
    public static void RegisterNamespaces(NamespaceOrder namespaces, Fill? fill, FillReadDetails? details = null)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        if (fill is PictureFill picture)
        {
            BlipWriter.RegisterNamespaces(namespaces, picture, details);
        }
        else if (fill is not null)
        {
            _ = namespaces.UseKnown("a");
        }
    }

    /// <summary>Writes a fill as the element of its kind (SR-FMT-001).</summary>
    /// <param name="writer">The part writer, with the container element open and the children that precede the fill written.</param>
    /// <param name="fill">The fill, or <see langword="null"/> to write nothing.</param>
    /// <param name="blipHost">The part that is written, where the image relationships of a picture fill are created.</param>
    /// <param name="details">What the reader kept beside the fill (<see cref="FillReadResult.Details"/>), or <see langword="null"/> for a fill that was not read.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace, which the root of the part declares.</param>
    /// <returns><see langword="true"/> when an element was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="blipHost"/> or <paramref name="prefix"/> is <see langword="null"/>.</exception>
    public static bool Write(PptxXmlWriter writer, Fill? fill, IBlipWriteHost blipHost, FillReadDetails? details = null, string prefix = DrawingColorWriter.DefaultPrefix)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(blipHost);
        ArgumentNullException.ThrowIfNull(prefix);
        if (fill is null)
        {
            return false;
        }

        FillReadDetails read = (details ?? FillReadDetails.Empty).Bind(blipHost);
        switch (fill)
        {
            case NoFill:
                WriteMarker(writer, prefix, NoFillName, read);
                break;
            case GroupFill:
                WriteMarker(writer, prefix, GrpFillName, read);
                break;
            case SolidFill solid:
                writer.StartElement(prefix, SolidFillName);
                DrawingColorWriter.WriteChoice(writer, solid.Color, prefix);
                WritePreserved(writer, read, SolidFillName);
                writer.EndElement();
                break;
            case GradientFill gradient:
                WriteGradient(writer, gradient, read, isNew: details is null, prefix);
                break;
            case PatternFill pattern:
                WritePattern(writer, pattern, read, prefix);
                break;
            case PictureFill picture:
                BlipWriter.WriteBlipFillCore(writer, picture, blipHost, read, prefix, prefix);
                break;
            default:
                throw new ArgumentException("The fill is not one of the fill records of chapter 10.", nameof(fill));
        }

        return true;
    }

    // ---- shared helpers of the DrawingML fill writers ----------------------------------------------------------------------------------

    /// <summary>Writes the elements that the reader kept under a parent, as raw XML in document order, into the element that is open.</summary>
    /// <param name="writer">The part writer, with the parent element open.</param>
    /// <param name="details">The details of the fill.</param>
    /// <param name="parent">The local name of the parent, as <see cref="FillPreservedElement.Parent"/> names it.</param>
    internal static void WritePreserved(PptxXmlWriter writer, FillReadDetails details, string parent)
    {
        foreach (FillPreservedElement element in details.PreservedElements)
        {
            if (string.Equals(element.Parent, parent, StringComparison.Ordinal))
            {
                element.Write(writer);
            }
        }
    }

    /// <summary>Writes a <c>CT_RelativeRect</c> element with the sides that are not 0, and the elements that the reader kept inside it.</summary>
    /// <param name="writer">The part writer, with the parent element open.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace.</param>
    /// <param name="localName">The local name of the element.</param>
    /// <param name="rect">The rectangle.</param>
    /// <param name="details">The details of the fill.</param>
    internal static void WriteRelativeRect(PptxXmlWriter writer, string prefix, string localName, RelativeRect rect, FillReadDetails details)
    {
        writer.StartElement(prefix, localName, s_rectOrder);
        RelativeRectWriter.WriteAttributes(writer, rect);
        WritePreserved(writer, details, localName);
        writer.EndElement();
    }

    /// <summary>
    /// Writes a <c>ST_TileFlipMode</c> attribute <c>flip</c>: left out at <c>none</c> unless the file wrote it; the token that the reader kept is written while the record
    /// still holds <see cref="TileFlip.None"/>, which the reader read it as.
    /// </summary>
    /// <param name="writer">The part writer, in the start tag of the element.</param>
    /// <param name="elementName">The local name of the element, which keys the details (<c>gradFill</c> or <c>tile</c>).</param>
    /// <param name="flip">The flip mode.</param>
    /// <param name="details">The details of the fill.</param>
    internal static void WriteTileFlip(PptxXmlWriter writer, string elementName, TileFlip flip, FillReadDetails details)
    {
        string key = string.Concat(elementName, "@flip");
        if (flip == TileFlip.None && details.GetUnknownToken(key) is { } token)
        {
            writer.WriteAttribute("flip", token);
            return;
        }

        string value = flip switch
        {
            TileFlip.X => "x",
            TileFlip.Y => "y",
            TileFlip.XY => "xy",
            _ => "none",
        };

        writer.WriteAttribute("flip", value, details.IsDeclared(key) ? null : "none");
    }

    // ---- the choices ---------------------------------------------------------------------------------------------------------------------

    // a:noFill and a:grpFill have no content; what the reader kept inside goes back.
    private static void WriteMarker(PptxXmlWriter writer, string prefix, string name, FillReadDetails details)
    {
        writer.StartElement(prefix, name);
        WritePreserved(writer, details, name);
        writer.EndElement();
    }

    // CT_GradientFillProperties: flip, rotWithShape; a:gsLst, a:lin or a:path, a:tileRect (SR-FMT-015).
    private static void WriteGradient(PptxXmlWriter writer, GradientFill fill, FillReadDetails details, bool isNew, string prefix)
    {
        writer.StartElement(prefix, GradFillName, s_gradFillOrder);
        WriteTileFlip(writer, GradFillName, fill.Flip, details);
        if (fill.RotateWithShape is { } rotate)
        {
            writer.WriteBoolean("rotWithShape", rotate);
        }

        if (fill.Stops.Count > 0)
        {
            writer.StartElement(prefix, "gsLst");
            for (int i = 0; i < fill.Stops.Count; i++)
            {
                GradientStop stop = fill.Stops[i];
                writer.StartElement(prefix, "gs", s_stopOrder);
                writer.WritePercentage("pos", stop.Position, PercentageType.PositiveFixedPercentage);
                DrawingColorWriter.WriteChoice(writer, stop.Color, prefix);
                WritePreserved(writer, details, string.Create(CultureInfo.InvariantCulture, $"gs[{i}]"));
                writer.EndElement();
            }

            WritePreserved(writer, details, "gsLst");
            writer.EndElement();
        }

        switch (fill.Shading)
        {
            case LinearShading linear:
                writer.StartElement(prefix, "lin", s_linearOrder);
                writer.WriteAngle("ang", linear.Angle, AngleType.PositiveFixedAngle, isNew || details.IsDeclared("lin@ang") ? null : Angle.Zero);
                if (linear.Scaled is { } scaled)
                {
                    writer.WriteBoolean("scaled", scaled);
                }

                WritePreserved(writer, details, "lin");
                writer.EndElement();
                break;
            case PathShading path:
                writer.StartElement(prefix, "path", s_pathOrder);
                if (GetPathToken(path.Kind) is { } token)
                {
                    writer.WriteAttribute("path", token);
                }
                else if (details.GetUnknownToken("path@path") is { } unknown)
                {
                    writer.WriteAttribute("path", unknown);
                }

                if (path.FocusRect is { } focus)
                {
                    WriteRelativeRect(writer, prefix, "fillToRect", focus, details);
                }

                WritePreserved(writer, details, "path");
                writer.EndElement();
                break;
            default:
                break;
        }

        if (fill.TileRect is { } tileRect)
        {
            WriteRelativeRect(writer, prefix, "tileRect", tileRect, details);
        }

        WritePreserved(writer, details, GradFillName);
        writer.EndElement();
    }

    private static string? GetPathToken(PathShadeKind kind)
    {
        return kind switch
        {
            PathShadeKind.Circle => "circle",
            PathShadeKind.Rectangle => "rect",
            PathShadeKind.Shape => "shape",
            _ => null,
        };
    }

    // CT_PatternFillProperties: prst; a:fgClr, a:bgClr (SR-FMT-020, SR-FMT-021).
    private static void WritePattern(PptxXmlWriter writer, PatternFill fill, FillReadDetails details, string prefix)
    {
        writer.StartElement(prefix, PattFillName, s_patternOrder);
        if (fill.Pattern is { } pattern)
        {
            string? token = (uint)pattern < (uint)PresetPatternTokens.Count ? PresetPatternTokens.GetToken(pattern) : fill.RawToken;
            if (token is not null)
            {
                writer.WriteAttribute("prst", token);
            }
        }

        WritePatternColor(writer, prefix, "fgClr", fill.Foreground, details);
        WritePatternColor(writer, prefix, "bgClr", fill.Background, details);
        WritePreserved(writer, details, PattFillName);
        writer.EndElement();
    }

    private static void WritePatternColor(PptxXmlWriter writer, string prefix, string name, ColorSpec? color, FillReadDetails details)
    {
        if (color is null)
        {
            return;
        }

        writer.StartElement(prefix, name);
        DrawingColorWriter.WriteChoice(writer, color, prefix);
        WritePreserved(writer, details, name);
        writer.EndElement();
    }
}
