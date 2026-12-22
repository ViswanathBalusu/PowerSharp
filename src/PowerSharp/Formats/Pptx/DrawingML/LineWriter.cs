// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>
/// Writes a <see cref="LineProperties"/> as <c>a:ln</c> or one of the elements of its type (<c>a:lnL</c>, <c>a:lnR</c>, <c>a:lnT</c>, <c>a:lnB</c>, <c>a:lnTlToBr</c>,
/// <c>a:lnBlToTr</c>), the inverse of <see cref="LineReader"/> (spec 10 section 5.8, SR-FMT-050, SR-FMT-056, SR-FMT-111). One writer serves every container that holds a line:
/// the container's writer calls <see cref="Write"/> at the schema position of the element, after the children that precede it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> The attributes are written in the order of <c>CT_LineProperties</c> (<c>w</c>, <c>cap</c>, <c>cmpd</c>, <c>algn</c>) and the children in schema order whatever order
/// the file had (SR-FMT-056): the line fill, the dash, the join, <c>a:headEnd</c>, <c>a:tailEnd</c>, and <c>a:extLst</c> last. A <see langword="null"/> line writes nothing, so
/// the container inherits; a line that declares nothing is written as an empty element, which Office reads as "a line that declares nothing".
/// </para>
/// <para>
/// <b>Defaults.</b> A member with a nullable model slot (<c>w</c>, <c>cap</c>, <c>cmpd</c>, <c>algn</c>, <c>miter@lim</c>, the <c>w</c> and <c>len</c> of an end) is written when
/// the line declares it, also when it holds the schema default, and left out when it is <see langword="null"/>. The two attributes whose slot cannot tell a written default from an
/// absent attribute, <c>prstDash@val</c> (default solid when absent) and the <c>type</c> of an end (default none), are left out at their default when the line was read and the file
/// did not write them (<see cref="LineReadDetails.DeclaredAttributes"/>), so that reading and writing again gives the same text. A line that was not read (no details) writes
/// them always, as Office does. A <c>a:custDash</c> whose <c>a:ds</c> list was empty, which a <see cref="CustomDash"/> cannot hold, is written empty again while the line still holds
/// the solid preset dash that the reader gave it.
/// </para>
/// <para>
/// <b>What the records cannot hold.</b> The <see cref="LineReadDetails"/> that the reader returned beside the line is given back here: a token that is not in its simple type is
/// written while the record still holds the value that the reader read it as; the declared dash and gap of a stop that had to be raised from 0 are written while the stop
/// still holds the raised ratio; the fill details go back through <see cref="FillWriter"/>; the elements that the reader kept go back at the end of the element that held them.
/// A repeated element goes right behind the slot of its kind, but only while the line still has that member (a first dash that the line no longer declares does not leave its
/// repeat behind to take over); a picture fill or group fill, which no line can hold, goes back behind the fill slot whatever the line holds. Elements that are not children of the
/// schema go behind the end tail and before <c>a:extLst</c>, a second <c>a:extLst</c> behind the first. Details whose element the line no longer has are left out.
/// </para>
/// <para>
/// <b>Extensions.</b> The <c>a:ext</c> elements of <see cref="LineReadDetails.Extensions"/> are written as the file had them, in file order, in one <c>a:extLst</c>. The sketch
/// style of SR-FMT-055 (<c>ask:lineSketchStyleProps</c>) is mapped by <see cref="LineSketchMapping"/> through the three methods of the sketch seam at the end of this class: the
/// first one of the file is written from <see cref="LineProperties.Sketch"/> where the file had it (verbatim while the sketch is unchanged), left out when the line has no sketch
/// any more, and a new sketch is written behind the extensions of the file.
/// </para>
/// </remarks>
internal static class LineWriter
{
    /// <summary>The local name of <c>a:ln</c>, the element of a shape outline, a text outline, a theme line style and a chart line.</summary>
    internal const string LineName = "ln";

    private const string PresetDashName = "prstDash";
    private const string CustomDashName = "custDash";
    private const string DashStopName = "ds";
    private const string HeadEndName = "headEnd";
    private const string TailEndName = "tailEnd";
    private const string AfterFill = LineReadDetails.AfterPrefix + "fill";
    private const string AfterDash = LineReadDetails.AfterPrefix + "dash";
    private const string AfterJoin = LineReadDetails.AfterPrefix + "join";
    private const string AfterHead = LineReadDetails.AfterPrefix + HeadEndName;
    private const string AfterTail = LineReadDetails.AfterPrefix + TailEndName;

    private static readonly PptxAttributeOrder s_lineOrder = new("w", "cap", "cmpd", "algn");
    private static readonly PptxAttributeOrder s_presetDashOrder = new("val");
    private static readonly PptxAttributeOrder s_dashStopOrder = new("d", "sp");
    private static readonly PptxAttributeOrder s_miterOrder = new("lim");
    private static readonly PptxAttributeOrder s_endOrder = new("type", "w", "len");
    private static readonly PptxAttributeOrder s_extensionOrder = new("uri");

    /// <summary>Tells whether a local name is one of the elements that have the type of <c>a:ln</c>.</summary>
    /// <param name="localName">The local name in the DrawingML namespace.</param>
    /// <returns><see langword="true"/> for <c>ln</c>, <c>lnL</c>, <c>lnR</c>, <c>lnT</c>, <c>lnB</c>, <c>lnTlToBr</c>, <c>lnBlToTr</c> and <c>uLn</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="localName"/> is <see langword="null"/>.</exception>
    public static bool IsLineElementName(string localName)
    {
        ArgumentNullException.ThrowIfNull(localName);
        return localName is LineName or "lnL" or "lnR" or "lnT" or "lnB" or "lnTlToBr" or "lnBlToTr" or "uLn";
    }

    /// <summary>Registers on the root of the part the namespaces that <see cref="Write"/> uses for a line (FR-PPTX-061): <c>a</c>, and what the extensions that the writer maps need.</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="line">The line, or <see langword="null"/> for a slot without one.</param>
    /// <param name="details">What the reader kept beside the line, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="namespaces"/> is <see langword="null"/>.</exception>
    public static void RegisterNamespaces(NamespaceOrder namespaces, LineProperties? line, LineReadDetails? details = null)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        if (line is null)
        {
            return;
        }

        _ = namespaces.UseKnown(DrawingColorWriter.DefaultPrefix);
        FillWriter.RegisterNamespaces(namespaces, line.Fill, details?.Fill);
        RegisterExtensionNamespaces(namespaces, line, details ?? LineReadDetails.Empty);
    }

    /// <summary>Writes a line as <c>a:ln</c>, or as the element of its type that the container needs (SR-FMT-050, SR-FMT-056).</summary>
    /// <param name="writer">The part writer, with the container element open and the children that precede the line written.</param>
    /// <param name="line">The line, or <see langword="null"/> to write nothing.</param>
    /// <param name="details">What the reader kept beside the line (<see cref="LineReadResult.Details"/>), or <see langword="null"/> for a line that was not read.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace, which the root of the part declares.</param>
    /// <param name="elementName">The local name of the element: <c>ln</c>, <c>lnL</c>, <c>lnR</c>, <c>lnT</c>, <c>lnB</c>, <c>lnTlToBr</c> or <c>lnBlToTr</c>. It must be the name that the line was read from for the tokens that the reader kept to go back.</param>
    /// <param name="blipHost">The part that is written, for the relationships in what the line keeps as raw XML, or <see langword="null"/> when the line was read without a part.</param>
    /// <returns><see langword="true"/> when an element was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="prefix"/> or <paramref name="elementName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="elementName"/> is not the name of an element of the line type.</exception>
    public static bool Write(
        PptxXmlWriter writer,
        LineProperties? line,
        LineReadDetails? details = null,
        string prefix = DrawingColorWriter.DefaultPrefix,
        string elementName = LineName,
        IBlipWriteHost? blipHost = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(elementName);
        if (!IsLineElementName(elementName))
        {
            throw new ArgumentException("The element name is not the name of an element of the line type.", nameof(elementName));
        }

        if (line is null)
        {
            return false;
        }

        LineReadDetails read = (details ?? LineReadDetails.Empty).Bind(blipHost);
        bool isNew = details is null;
        writer.StartElement(prefix, elementName, s_lineOrder);
        if (line.Width is { } width)
        {
            writer.WriteCoordinate("w", width, CoordinateType.LineWidth);
        }

        WriteEnumAttribute(writer, read, elementName, "cap", line.Cap is { } cap ? GetCapToken(cap) : null);
        WriteEnumAttribute(writer, read, elementName, "cmpd", line.Compound is { } compound ? GetCompoundToken(compound) : null);
        WriteEnumAttribute(writer, read, elementName, "algn", line.Alignment is { } alignment ? GetAlignmentToken(alignment) : null);

        if (line.Fill is { } fill)
        {
            _ = FillWriter.Write(writer, fill, blipHost ?? NoImages.Instance, read.Fill, prefix);
        }

        WritePreservedFills(writer, read, line.Fill is not null);

        if (line.Dash is { } dash)
        {
            WriteDash(writer, dash, read, isNew, prefix);
            WritePreserved(writer, read, AfterDash);
        }

        if (line.Join is { } join)
        {
            WriteJoin(writer, join, read, prefix);
            WritePreserved(writer, read, AfterJoin);
        }

        if (line.Head is { } head)
        {
            WriteEnd(writer, HeadEndName, head, read, isNew, prefix);
            WritePreserved(writer, read, AfterHead);
        }

        if (line.Tail is { } tail)
        {
            WriteEnd(writer, TailEndName, tail, read, isNew, prefix);
            WritePreserved(writer, read, AfterTail);
        }

        WritePreserved(writer, read, LineName, PreservedSelection.NotExtensionLists);
        WriteExtensions(writer, line, read, prefix);
        WritePreserved(writer, read, LineName, PreservedSelection.ExtensionLists);
        writer.EndElement();
        return true;
    }

    // ---- token tables shared with the tests -------------------------------------------------------------------------------------------------

    /// <summary>Gets the <c>ST_LineCap</c> token of a cap.</summary>
    /// <param name="cap">The cap.</param>
    /// <returns>The token; <c>flat</c> for a value that is not a member.</returns>
    internal static string GetCapToken(LineCap cap)
    {
        return cap switch
        {
            LineCap.Round => "rnd",
            LineCap.Square => "sq",
            _ => "flat",
        };
    }

    /// <summary>Gets the <c>ST_CompoundLine</c> token of a compound type.</summary>
    /// <param name="compound">The compound type.</param>
    /// <returns>The token; <c>sng</c> for a value that is not a member.</returns>
    internal static string GetCompoundToken(CompoundLine compound)
    {
        return compound switch
        {
            CompoundLine.Double => "dbl",
            CompoundLine.ThickThin => "thickThin",
            CompoundLine.ThinThick => "thinThick",
            CompoundLine.Triple => "tri",
            _ => "sng",
        };
    }

    /// <summary>Gets the <c>ST_PenAlignment</c> token of an alignment.</summary>
    /// <param name="alignment">The alignment.</param>
    /// <returns>The token; <c>ctr</c> for a value that is not a member.</returns>
    internal static string GetAlignmentToken(PenAlignment alignment)
    {
        return alignment == PenAlignment.Inset ? "in" : "ctr";
    }

    /// <summary>Gets the <c>ST_PresetLineDashVal</c> token of a preset dash.</summary>
    /// <param name="preset">The preset.</param>
    /// <returns>The token, or <see langword="null"/> for <see cref="PresetLineDash.Unknown"/>.</returns>
    internal static string? GetPresetDashToken(PresetLineDash preset)
    {
        return preset switch
        {
            PresetLineDash.Solid => "solid",
            PresetLineDash.Dot => "dot",
            PresetLineDash.Dash => "dash",
            PresetLineDash.LargeDash => "lgDash",
            PresetLineDash.DashDot => "dashDot",
            PresetLineDash.LargeDashDot => "lgDashDot",
            PresetLineDash.LargeDashDotDot => "lgDashDotDot",
            PresetLineDash.SystemDash => "sysDash",
            PresetLineDash.SystemDot => "sysDot",
            PresetLineDash.SystemDashDot => "sysDashDot",
            PresetLineDash.SystemDashDotDot => "sysDashDotDot",
            _ => null,
        };
    }

    /// <summary>Gets the <c>ST_LineEndType</c> token of an end type.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The token; <c>none</c> for a value that is not a member.</returns>
    internal static string GetEndTypeToken(LineEndType type)
    {
        return type switch
        {
            LineEndType.Triangle => "triangle",
            LineEndType.Stealth => "stealth",
            LineEndType.Diamond => "diamond",
            LineEndType.Oval => "oval",
            LineEndType.Arrow => "arrow",
            _ => "none",
        };
    }

    /// <summary>Gets the <c>ST_LineEndWidth</c> or <c>ST_LineEndLength</c> token of a size.</summary>
    /// <param name="size">The size.</param>
    /// <returns>The token; <c>med</c> for a value that is not a member.</returns>
    internal static string GetEndSizeToken(LineEndSize size)
    {
        return size switch
        {
            LineEndSize.Small => "sm",
            LineEndSize.Large => "lg",
            _ => "med",
        };
    }

    // ---- attributes -------------------------------------------------------------------------------------------------------------------------

    // cap, cmpd and algn: the token of the line when it declares one, otherwise the token that the file wrote outside the type, which the reader read as "not declared".
    private static void WriteEnumAttribute(PptxXmlWriter writer, LineReadDetails details, string elementName, string attribute, string? token)
    {
        if (token is null && details.GetUnknownToken(string.Concat(elementName, "@", attribute)) is { } unknown)
        {
            token = unknown;
        }

        if (token is not null)
        {
            writer.WriteAttribute(attribute, token);
        }
    }

    // ---- fill -------------------------------------------------------------------------------------------------------------------------------

    // Behind the fill slot: a picture fill or group fill that the file had goes back always, because no member of the line holds it; a repeat of the fill choice only while the
    // line has a fill, so that removing the first fill does not promote the repeat.
    private static void WritePreservedFills(PptxXmlWriter writer, LineReadDetails details, bool hasFill)
    {
        foreach (FillPreservedElement element in details.PreservedElements)
        {
            if (!string.Equals(element.Parent, AfterFill, StringComparison.Ordinal))
            {
                continue;
            }

            ReadOnlySpan<char> name = GetLocalName(element.Xml);
            if (hasFill || name.SequenceEqual("blipFill") || name.SequenceEqual("grpFill"))
            {
                element.Write(writer);
            }
        }
    }

    // ---- dash -------------------------------------------------------------------------------------------------------------------------------

    private static void WriteDash(PptxXmlWriter writer, LineDash dash, LineReadDetails details, bool isNew, string prefix)
    {
        switch (dash)
        {
            case PresetDash preset:
                if (details.HasEmptyCustomDash && preset.Value == PresetLineDash.Solid)
                {
                    // CT_DashStopList with no a:ds, which a custom dash cannot hold; the reader gave it as the solid preset.
                    writer.StartElement(prefix, CustomDashName);
                    WritePreserved(writer, details, CustomDashName);
                    writer.EndElement();
                    break;
                }

                WritePresetDash(writer, preset, details, isNew, prefix);
                break;
            case CustomDash custom:
                WriteCustomDash(writer, custom, details, prefix);
                break;
            default:
                throw new ArgumentException("The dash is not one of the dash records of chapter 10.", nameof(dash));
        }
    }

    // CT_PresetLineDashProperties: val. Left out when it is solid and a file without it was read; the token outside the type goes back while the record holds Unknown.
    private static void WritePresetDash(PptxXmlWriter writer, PresetDash dash, LineReadDetails details, bool isNew, string prefix)
    {
        const string Key = PresetDashName + "@val";
        writer.StartElement(prefix, PresetDashName, s_presetDashOrder);
        if (dash.Value == PresetLineDash.Unknown)
        {
            if (details.GetUnknownToken(Key) is { } unknown)
            {
                writer.WriteAttribute("val", unknown);
            }
        }
        else if (GetPresetDashToken(dash.Value) is { } token)
        {
            writer.WriteAttribute("val", token, !isNew && !details.IsDeclared(Key) ? "solid" : null);
        }

        WritePreserved(writer, details, PresetDashName);
        writer.EndElement();
    }

    // CT_DashStopList: a:ds in pattern order; both attributes always, as Office writes them.
    private static void WriteCustomDash(PptxXmlWriter writer, CustomDash dash, LineReadDetails details, string prefix)
    {
        writer.StartElement(prefix, CustomDashName);
        IReadOnlyList<DashStop> stops = dash.Stops;
        for (int i = 0; i < stops.Count; i++)
        {
            DashStop stop = stops[i];
            Ratio dashRatio = stop.Dash;
            Ratio spaceRatio = stop.Space;
            if (FindOriginal(details.DashStopOriginals, i) is { } original)
            {
                // A side that was declared as 0 was raised to the smallest ratio; it goes back as 0 while it still holds that ratio.
                if (original.DashUnits == 0 && dashRatio == LineReader.MinimumDashRatio)
                {
                    dashRatio = Ratio.Zero;
                }

                if (original.SpaceUnits == 0 && spaceRatio == LineReader.MinimumDashRatio)
                {
                    spaceRatio = Ratio.Zero;
                }
            }

            writer.StartElement(prefix, DashStopName, s_dashStopOrder);
            writer.WritePercentage("d", dashRatio, PercentageType.PositivePercentage);
            writer.WritePercentage("sp", spaceRatio, PercentageType.PositivePercentage);
            WritePreserved(writer, details, string.Create(CultureInfo.InvariantCulture, $"{DashStopName}[{i}]"));
            writer.EndElement();
        }

        WritePreserved(writer, details, CustomDashName);
        writer.EndElement();
    }

    private static DashStopOriginal? FindOriginal(ImmutableArray<DashStopOriginal> originals, int index)
    {
        foreach (DashStopOriginal original in originals)
        {
            if (original.Index == index)
            {
                return original;
            }
        }

        return null;
    }

    // ---- join -------------------------------------------------------------------------------------------------------------------------------

    // EG_LineJoinProperties: a:round and a:bevel have no attribute; a:miter has the optional lim.
    private static void WriteJoin(PptxXmlWriter writer, LineJoin join, LineReadDetails details, string prefix)
    {
        switch (join)
        {
            case RoundJoin:
                WriteEmptyJoin(writer, "round", details, prefix);
                break;
            case BevelJoin:
                WriteEmptyJoin(writer, "bevel", details, prefix);
                break;
            case MiterJoin miter:
                writer.StartElement(prefix, "miter", s_miterOrder);
                if (miter.Limit is { } limit)
                {
                    writer.WritePercentage("lim", limit, PercentageType.PositivePercentage);
                }

                WritePreserved(writer, details, "miter");
                writer.EndElement();
                break;
            default:
                throw new ArgumentException("The join is not one of the join records of chapter 10.", nameof(join));
        }
    }

    private static void WriteEmptyJoin(PptxXmlWriter writer, string name, LineReadDetails details, string prefix)
    {
        writer.StartElement(prefix, name);
        WritePreserved(writer, details, name);
        writer.EndElement();
    }

    // ---- ends -------------------------------------------------------------------------------------------------------------------------------

    // CT_LineEndProperties: type (default none), w and len (no default). The type is left out at none when a file without it was read, and the token outside the type goes back
    // while the record holds none.
    private static void WriteEnd(PptxXmlWriter writer, string name, LineEnd end, LineReadDetails details, bool isNew, string prefix)
    {
        string typeKey = name + "@type";
        writer.StartElement(prefix, name, s_endOrder);
        if (end.Type == LineEndType.None && details.GetUnknownToken(typeKey) is { } unknown)
        {
            writer.WriteAttribute("type", unknown);
        }
        else
        {
            writer.WriteAttribute("type", GetEndTypeToken(end.Type), !isNew && !details.IsDeclared(typeKey) ? "none" : null);
        }

        WriteEndSize(writer, details, name, "w", end.Width);
        WriteEndSize(writer, details, name, "len", end.Length);
        WritePreserved(writer, details, name);
        writer.EndElement();
    }

    private static void WriteEndSize(PptxXmlWriter writer, LineReadDetails details, string element, string attribute, LineEndSize? size)
    {
        string? token = size is { } value ? GetEndSizeToken(value) : details.GetUnknownToken(string.Concat(element, "@", attribute));
        if (token is not null)
        {
            writer.WriteAttribute(attribute, token);
        }
    }

    // ---- extensions -------------------------------------------------------------------------------------------------------------------------

    // a:extLst last: the extensions of the file in file order, the mapped ones through the sketch seam, and the mapped ones that the file did not have after them.
    private static void WriteExtensions(PptxXmlWriter writer, LineProperties line, LineReadDetails details, string prefix)
    {
        bool started = false;
        var state = new SketchState();
        foreach (LineExtension extension in details.Extensions)
        {
            if (TryWriteMappedExtension(writer, prefix, line, extension, ref started, ref state))
            {
                continue;
            }

            StartExtensionList(writer, prefix, ref started);
            writer.Writer.WriteRaw(extension.Resolve().RawXml);
        }

        WriteNewExtensions(writer, prefix, line, ref started, state);
        if (started)
        {
            writer.EndElement();
        }
    }

    // ---- preserved elements -----------------------------------------------------------------------------------------------------------------

    private enum PreservedSelection
    {
        All,
        NotExtensionLists,
        ExtensionLists,
    }

    private static void WritePreserved(PptxXmlWriter writer, LineReadDetails details, string parent, PreservedSelection selection = PreservedSelection.All)
    {
        foreach (FillPreservedElement element in details.PreservedElements)
        {
            if (!string.Equals(element.Parent, parent, StringComparison.Ordinal))
            {
                continue;
            }

            if (selection != PreservedSelection.All && GetLocalName(element.Xml).SequenceEqual(PptxNames.ExtLst) != (selection == PreservedSelection.ExtensionLists))
            {
                continue;
            }

            element.Write(writer);
        }
    }

    // The local name of the element that raw XML starts with, without its prefix; empty when the text does not start with a start tag.
    private static ReadOnlySpan<char> GetLocalName(string xml)
    {
        ReadOnlySpan<char> text = xml;
        if (text.Length < 2 || text[0] != '<')
        {
            return default;
        }

        int end = 1;
        while (end < text.Length && text[end] is not (' ' or '/' or '>' or '\t' or '\r' or '\n'))
        {
            end++;
        }

        ReadOnlySpan<char> name = text[1..end];
        int colon = name.IndexOf(':');
        return colon >= 0 ? name[(colon + 1)..] : name;
    }

    // ---- the sketch seam (T10.02.05) --------------------------------------------------------------------------------------------------------
    //
    // The three methods below are the only places where a mapped extension of a:ln/a:extLst enters the writer; T10.02.05 maps ask:lineSketchStyleProps through them
    // (SR-FMT-055). They write through StartExtensionList, which keeps one a:extLst open for the whole list; LineSketchMapping.Write writes and ends the whole a:ext.
    //
    //  - RegisterExtensionNamespaces puts the prefixes of the mapped extensions on the root (ask).
    //  - TryWriteMappedExtension is called for each extension of the file, in file order. It returns true when the extension is one that the model maps: it has then been
    //    written from the record (at the position that the file had), or left out because the record no longer holds the member. It returns false for every other
    //    extension, which the caller then writes as the raw XML of the file. SketchState tells WriteNewExtensions what was written.
    //  - WriteNewExtensions writes the mapped extensions that the record has and the file did not (a new sketch style), behind the extensions of the file.

    /// <summary>What <see cref="TryWriteMappedExtension"/> wrote, for <see cref="WriteNewExtensions"/>: whether the file's first sketch style extension was seen.</summary>
    private struct SketchState
    {
        /// <summary>Gets or sets a value indicating whether the sketch style extension of the file was met, written from the record or left out because the line no longer has a sketch.</summary>
        public bool SketchSeen { get; set; }
    }

    // The ask prefix goes on the root when the extension is written: an unchanged sketch style is copied as the raw XML of the file, which uses the prefix without declaring it.
    private static void RegisterExtensionNamespaces(NamespaceOrder namespaces, LineProperties line, LineReadDetails details)
    {
        bool hasSketchExtension = false;
        foreach (LineExtension extension in details.Extensions)
        {
            if (LineSketchMapping.IsSketchExtension(extension))
            {
                hasSketchExtension = true;
                break;
            }
        }

        if (line.Sketch is not null || hasSketchExtension)
        {
            _ = namespaces.Use(LineSketchMapping.Prefix, LineSketchMapping.Namespace);
        }
    }

    // The first sketch style extension of the file is written from line.Sketch, at the place that the file had it, or left out when the line has no sketch; a second one is
    // not mapped and goes back as the raw XML of the file, like every other extension.
    private static bool TryWriteMappedExtension(PptxXmlWriter writer, string prefix, LineProperties line, LineExtension extension, ref bool started, ref SketchState state)
    {
        if (state.SketchSeen || !LineSketchMapping.IsSketchExtension(extension))
        {
            return false;
        }

        state.SketchSeen = true;
        if (line.Sketch is { } sketch)
        {
            StartExtensionList(writer, prefix, ref started);
            LineSketchMapping.Write(writer, prefix, sketch, extension.Resolve());
        }

        return true;
    }

    // A sketch that the file did not have, in the Office form, behind the extensions of the file. It has no geometry child: no geometry is known for a new sketch.
    private static void WriteNewExtensions(PptxXmlWriter writer, string prefix, LineProperties line, ref bool started, SketchState state)
    {
        if (!state.SketchSeen && line.Sketch is { } sketch)
        {
            StartExtensionList(writer, prefix, ref started);
            LineSketchMapping.Write(writer, prefix, sketch);
        }
    }

    /// <summary>Starts the <c>a:extLst</c> of the line when it is not started yet; the seam's way to write the first extension.</summary>
    /// <param name="writer">The part writer, with the line element open.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace.</param>
    /// <param name="started">Whether the list is open; set when this call opens it.</param>
    internal static void StartExtensionList(PptxXmlWriter writer, string prefix, ref bool started)
    {
        if (!started)
        {
            writer.StartElement(prefix, PptxNames.ExtLst);
            started = true;
        }
    }

    /// <summary>Starts an <c>a:ext</c> with its <c>uri</c>; the caller writes the content and ends the element.</summary>
    /// <param name="writer">The part writer, with the <c>a:extLst</c> open.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace.</param>
    /// <param name="uri">The URI of the extension.</param>
    internal static void StartExtension(PptxXmlWriter writer, string prefix, string uri)
    {
        writer.StartElement(prefix, PptxNames.Ext, s_extensionOrder);
        writer.WriteAttribute("uri", uri);
    }

    // The host of a write without a part. A line holds no picture fill, so no image relationship is ever asked for.
    private sealed class NoImages : IBlipWriteHost
    {
        internal static readonly NoImages Instance = new();

        public string? AddImageRelationship(ImageReference image, BlipImageRole role)
        {
            return null;
        }

        public string AddLinkRelationship(Uri link)
        {
            throw new InvalidOperationException("A line has no picture fill.");
        }

        public string? KeepUnresolvedRelationship(string id)
        {
            return null;
        }
    }
}
