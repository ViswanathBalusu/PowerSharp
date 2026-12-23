// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>What <see cref="FillReader.Read"/> and <see cref="BlipReader.ReadBlipFill"/> read: the fill and what the model cannot hold of it.</summary>
/// <param name="Fill">The fill, or <see langword="null"/> when the element declares nothing the model can hold (an <c>a:solidFill</c> without a color).</param>
/// <param name="Details">What the fill records cannot hold, which the owner keeps for the writer; <see cref="FillReadDetails.Empty"/> when there is nothing.</param>
internal readonly record struct FillReadResult(Fill? Fill, FillReadDetails Details);

/// <summary>A token of an enumeration attribute that is not a value of its simple type, kept so that the writer gives it back (IR-FMT-004).</summary>
/// <param name="Key">The element and attribute, as <c>element@attribute</c> with local names, for example <c>tile@algn</c>.</param>
/// <param name="Token">The token as written.</param>
internal readonly record struct FillAttributeToken(string Key, string Token);

/// <summary>An element inside a fill that no record holds, kept as the raw XML of the file (SR-FMT-111).</summary>
/// <param name="Parent">
/// The local name of the element that holds it, for example <c>gradFill</c> or <c>blipFill</c>, and <c>gs[n]</c> for the stop at index n of
/// <see cref="GradientFill.Stops"/>; the writer puts it back at the end of that element.
/// </param>
/// <param name="Xml">The element as raw XML.</param>
internal readonly record struct FillPreservedElement(string Parent, string Xml)
{
    /// <summary>Gets what the relationship identifiers in <see cref="Xml"/> led to, or default when the element was read without a part.</summary>
    public ImmutableArray<RawRelationship> Relationships { get; init; }

    /// <summary>Gets the part that is written, for an element that <see cref="KeptElements.Bind"/> bound to it.</summary>
    public IBlipWriteHost? Host { get; init; }

    /// <summary>Writes the element, with the identifiers of the part that it is bound to.</summary>
    /// <param name="writer">The part writer.</param>
    public void Write(PptxXmlWriter writer)
    {
        writer.Writer.WriteRaw(Host is { } host ? RawXmlRelationships.Remap(Xml, Relationships, host) : Xml);
    }
}

/// <summary>
/// What a fill element holds that the immutable fill records cannot (spec 10 section 5, SR-FMT-003, SR-FMT-111): the tokens of enumeration attributes that are not
/// in their simple type, which attributes with a non-nullable model slot the file wrote (so that the writer omits schema defaults only when they were not read), the
/// elements that no record maps, and the blip content of a picture fill (<see cref="BlipReadDetails"/>). Fill records are shared between owners and hold no
/// preserved content, so the owner of the fill slot keeps this object next to it and gives it back to the fill writer, as a run keeps the extensions of its
/// hyperlinks (AP2).
/// </summary>
/// <remarks>The object is immutable. Keys name the element and attribute by local names (<c>lin@ang</c>); within one fill each element name occurs once.</remarks>
internal sealed class FillReadDetails
{
    private FillReadDetails(
        ImmutableArray<FillAttributeToken> unknownTokens,
        ImmutableArray<string> declaredAttributes,
        ImmutableArray<FillPreservedElement> preservedElements,
        BlipReadDetails? blip)
    {
        UnknownTokens = unknownTokens;
        DeclaredAttributes = declaredAttributes;
        PreservedElements = preservedElements;
        Blip = blip;
    }

    /// <summary>Gets the details of a fill that the records hold completely.</summary>
    public static FillReadDetails Empty { get; } = new([], [], [], null);

    /// <summary>Gets the tokens that are not values of their simple types, in document order.</summary>
    public ImmutableArray<FillAttributeToken> UnknownTokens { get; }

    /// <summary>
    /// Gets the attributes that the file wrote whose model slot cannot tell a written schema default from an absent attribute: <c>gradFill@flip</c>, <c>lin@ang</c>,
    /// <c>path@path</c>, <c>tile@tx</c>, <c>tile@ty</c>, <c>tile@sx</c>, <c>tile@sy</c>, <c>tile@flip</c> and <c>tile@algn</c>, in document order.
    /// </summary>
    public ImmutableArray<string> DeclaredAttributes { get; }

    /// <summary>Gets the elements that no record maps, in document order.</summary>
    public ImmutableArray<FillPreservedElement> PreservedElements { get; }

    /// <summary>Gets what the <see cref="Formatting.Blip"/> of a picture fill cannot hold, or <see langword="null"/> when the fill has no <c>a:blip</c>.</summary>
    public BlipReadDetails? Blip { get; }

    /// <summary>Gives the details for a write, with the kept elements bound to the part that is written.</summary>
    /// <param name="host">The part.</param>
    /// <returns>The details; this object when no kept element names a relationship.</returns>
    public FillReadDetails Bind(IBlipWriteHost host)
    {
        ImmutableArray<FillPreservedElement> bound = KeptElements.Bind(PreservedElements, host);
        return bound == PreservedElements ? this : new FillReadDetails(UnknownTokens, DeclaredAttributes, bound, Blip);
    }

    /// <summary>Gets a value indicating whether the records hold the fill completely.</summary>
    public bool IsEmpty => UnknownTokens.IsEmpty && DeclaredAttributes.IsEmpty && PreservedElements.IsEmpty && (Blip is null || Blip.IsEmpty);

    /// <summary>Gets the token that the file wrote for an attribute whose value is not in its simple type.</summary>
    /// <param name="key">The element and attribute, for example <c>tile@algn</c>.</param>
    /// <returns>The token, or <see langword="null"/> when the attribute held a value of its type or was absent.</returns>
    public string? GetUnknownToken(string key)
    {
        foreach (FillAttributeToken token in UnknownTokens)
        {
            if (string.Equals(token.Key, key, StringComparison.Ordinal))
            {
                return token.Token;
            }
        }

        return null;
    }

    /// <summary>Tells whether the file wrote an attribute of <see cref="DeclaredAttributes"/>.</summary>
    /// <param name="key">The element and attribute, for example <c>lin@ang</c>.</param>
    /// <returns><see langword="true"/> when the attribute was in the file.</returns>
    public bool IsDeclared(string key)
    {
        foreach (string declared in DeclaredAttributes)
        {
            if (string.Equals(declared, key, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Collects the details while a fill is read.</summary>
    internal sealed class Builder
    {
        private ImmutableArray<FillAttributeToken>.Builder? _tokens;
        private ImmutableArray<string>.Builder? _declared;
        private ImmutableArray<FillPreservedElement>.Builder? _preserved;

        /// <summary>Gets the part that is read, or <see langword="null"/> when the caller has none.</summary>
        public IBlipReadHost? Host { get; init; }

        /// <summary>Gets or sets the blip details of a picture fill.</summary>
        public BlipReadDetails? Blip { get; set; }

        /// <summary>Records a token that is not a value of its type.</summary>
        /// <param name="key">The element and attribute.</param>
        /// <param name="token">The token as written.</param>
        public void AddUnknownToken(string key, string token)
        {
            (_tokens ??= ImmutableArray.CreateBuilder<FillAttributeToken>()).Add(new FillAttributeToken(key, token));
        }

        /// <summary>Records that the file wrote an attribute whose model slot is not nullable.</summary>
        /// <param name="key">The element and attribute.</param>
        public void AddDeclared(string key)
        {
            (_declared ??= ImmutableArray.CreateBuilder<string>()).Add(key);
        }

        /// <summary>Records an element that no record maps.</summary>
        /// <param name="parent">The local name of the element that holds it.</param>
        /// <param name="xml">The element as raw XML.</param>
        public void Preserve(string parent, string xml)
        {
            (_preserved ??= ImmutableArray.CreateBuilder<FillPreservedElement>()).Add(new FillPreservedElement(parent, xml));
        }

        /// <summary>Gives the details collected so far.</summary>
        /// <returns><see cref="Empty"/> when nothing was collected.</returns>
        public FillReadDetails Build()
        {
            if (_tokens is null && _declared is null && _preserved is null && Blip is null)
            {
                return Empty;
            }

            return new FillReadDetails(
                _tokens?.ToImmutable() ?? [],
                _declared?.ToImmutable() ?? [],
                KeptElements.Capture(_preserved, Host),
                Blip);
        }
    }
}

/// <summary>
/// Reads the fill choice of DrawingML (<c>EG_FillProperties</c>: <c>a:noFill</c>, <c>a:solidFill</c>, <c>a:gradFill</c>, <c>a:blipFill</c>, <c>a:pattFill</c>,
/// <c>a:grpFill</c>) into the fill records of chapter 10 (spec 10 sections 5.1 to 5.4, SR-FMT-001 to SR-FMT-003, SR-FMT-010 to SR-FMT-014, SR-FMT-020, SR-FMT-021,
/// SR-FMT-030 to SR-FMT-037). One reader serves every container that holds a fill (<c>p:spPr</c>, <c>p:grpSpPr</c>, <c>p:bgPr</c>, <c>a:tcPr</c>, <c>a:rPr</c>,
/// <c>a:ln</c>, the theme style lists, <c>c:spPr</c>, <c>a:fillOverlay</c>, <c>a14:hiddenFill</c>): the container's reader calls <see cref="IsFillChoice"/> on each of its
/// children and <see cref="Read"/> on the one that is a fill.
/// </summary>
/// <remarks>
/// <para>
/// <b>Position.</b> <see cref="Read"/> is called with the reader on the start tag of the fill element and returns with the reader on its end tag, or on its start tag when
/// the element is empty, as the readers of the other mappers do.
/// </para>
/// <para>
/// <b>Mapping.</b> <c>a:noFill</c> is <see cref="Fill.None"/> and <c>a:grpFill</c> is <see cref="Fill.Group"/>. <c>a:solidFill</c> reads its color choice with
/// <see cref="DrawingColorReader"/> (SR-FMT-002); the schema lets the choice be absent, which no <see cref="SolidFill"/> can hold, so such an element reads as
/// <see langword="null"/> with PS0410. <c>a:gradFill</c> maps <c>flip</c> (<c>none</c>, <c>x</c>, <c>y</c>, <c>xy</c>; absent is <see cref="TileFlip.None"/>) and
/// <c>rotWithShape</c> (absent stays <see langword="null"/>), the stops of <c>a:gsLst</c> in document order with <c>pos</c> clamped into 0 to 100,000 with PS1007
/// (spec 10 section 3.4 invariant 3), <c>a:lin</c> (<c>ang</c>, normalized modulo a full turn as <c>ST_PositiveFixedAngle</c> is, absent 0; <c>scaled</c>, absent
/// <see langword="null"/>), <c>a:path</c> (<c>path</c>; <c>a:fillToRect</c>, absent <see langword="null"/>) and <c>a:tileRect</c> (absent <see langword="null"/>, negative
/// values kept). A stop without a color is dropped with PS0410, because a <see cref="GradientStop"/> needs one. <c>a:pattFill</c> maps <c>prst</c> through
/// <see cref="PresetPatternTokens"/> (absent <see langword="null"/>, unknown <see cref="PresetPattern.Unknown"/> with the raw token and PS1002), <c>a:fgClr</c> and
/// <c>a:bgClr</c>. <c>a:blipFill</c> is read by <see cref="BlipReader"/>.
/// </para>
/// <para>
/// <b>Unknown tokens.</b> A token of <c>gradFill@flip</c> or <c>path@path</c> that is not in its simple type is reported with PS1002, read as the default
/// (<see cref="TileFlip.None"/>, <see cref="PathShadeKind.Unknown"/>) and kept in <see cref="FillReadDetails.UnknownTokens"/>, since the model has no slot for it. An absent
/// <c>path</c> reads as <see cref="PathShadeKind.Unknown"/> without a token or a diagnostic: the schema gives no default and the record has no "absent" value.
/// </para>
/// <para>
/// <b>What is kept beside the record.</b> A second element of a single child (a second <c>a:gsLst</c>, shading, <c>a:tileRect</c>, <c>a:fgClr</c> or <c>a:bgClr</c>), an
/// element that the schema does not allow at its place, and every color choice after the first (PS0406) are kept as raw XML in
/// <see cref="FillReadDetails.PreservedElements"/> with the name of their parent. Attributes outside the schema are not read. Content in an ignorable namespace is left out of
/// the processed view and goes to the preservation sink of the part, which belongs to the owner of the fill.
/// </para>
/// </remarks>
internal static class FillReader
{
    private const string NoFillName = "noFill";
    private const string SolidFillName = "solidFill";
    private const string GradFillName = "gradFill";
    private const string BlipFillName = "blipFill";
    private const string PattFillName = "pattFill";
    private const string GrpFillName = "grpFill";

    // ST_PositiveFixedPercentage of a:gs@pos (ECMA-376 Part 1, 20.1.10.46).
    private const int MaxStopPosition = Ratio.UnitsPerWhole;

    // PS0410 is owned by chapter 04 and is not among the generated descriptors of this assembly; the value reader declares it the same way.
    private static readonly DiagnosticDescriptor s_missingValue = new(
        DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
        "InvalidValue",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("A value could not be parsed for its type, or a required value is missing; the default is used."),
        "ps0410");

    // The widest percentage range, so that the value reader clamps nothing and the clamp of this reader reports PS1007.
    private static readonly PptxValueReader.PercentageRange s_anyStopPosition = new("ST_PositiveFixedPercentage", int.MinValue, int.MaxValue);

    /// <summary>Tells whether the reader is on one of the six fill elements of <c>EG_FillProperties</c> in the DrawingML namespace.</summary>
    /// <param name="reader">The reader.</param>
    /// <returns><see langword="true"/> when the current node is a fill element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public static bool IsFillChoice(PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.NodeType == XmlNodeType.Element
            && TextReadSupport.IsDrawingMl(reader)
            && reader.LocalName is NoFillName or SolidFillName or GradFillName or BlipFillName or PattFillName or GrpFillName;
    }

    /// <summary>Reads the fill element that the reader is on (SR-FMT-001).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of a fill element. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
    /// <param name="blipHost">The part that holds the element, for the image relationships of a picture fill.</param>
    /// <returns>The fill and what its record cannot hold.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="reader"/> or <paramref name="blipHost"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of a fill element.</exception>
    public static FillReadResult Read(PptxReadContext context, PptxPartReader reader, IBlipReadHost blipHost)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(blipHost);
        _ = reader.MoveToElement();
        if (!IsFillChoice(reader))
        {
            throw new ArgumentException("The reader must be on the start tag of a DrawingML fill element.", nameof(reader));
        }

        var values = new PptxValueReader(context, reader);
        var details = new FillReadDetails.Builder { Host = blipHost };
        Fill? fill = reader.LocalName switch
        {
            NoFillName => ReadMarker(reader, details, Fill.None),
            GrpFillName => ReadMarker(reader, details, Fill.Group),
            SolidFillName => ReadSolid(context, reader, values, details),
            GradFillName => ReadGradient(context, reader, values, details),
            PattFillName => ReadPattern(context, reader, values, details),
            _ => BlipReader.ReadBlipFillCore(context, reader, values, blipHost, details),
        };

        return new FillReadResult(fill, details.Build());
    }

    // ---- shared helpers of the DrawingML fill readers ----------------------------------------------------------------------------------

    /// <summary>
    /// Moves to the next element child of the element that started at <paramref name="depth"/>. The caller leaves the reader at the end of the previous child (on its
    /// end tag, or on its start tag when it is empty).
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="depth">The depth of the parent element.</param>
    /// <returns><see langword="true"/> on the start tag of a child; <see langword="false"/> on the end tag of the parent.</returns>
    internal static bool NextChild(PptxPartReader reader, int depth)
    {
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                return false;
            }

            if (reader.NodeType == XmlNodeType.Element)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Keeps the child that the reader is on as raw XML; the reader ends at the end of the child.</summary>
    /// <param name="reader">The reader, on the start tag of the child.</param>
    /// <param name="details">The details of the fill.</param>
    /// <param name="parent">The local name of the element that holds the child.</param>
    internal static void Preserve(PptxPartReader reader, FillReadDetails.Builder details, string parent)
    {
        details.Preserve(parent, reader.ReadRawElement(out _));
    }

    /// <summary>Keeps every child of the element that the reader is on, which the schema leaves empty, and returns at its end.</summary>
    /// <param name="reader">The reader, on the start tag of the element.</param>
    /// <param name="details">The details of the fill.</param>
    internal static void PreserveChildren(PptxPartReader reader, FillReadDetails.Builder details)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        string parent = reader.LocalName;
        int depth = reader.Depth;
        while (NextChild(reader, depth))
        {
            Preserve(reader, details, parent);
        }
    }

    /// <summary>Reports PS1002 for an enumeration token that is not in its simple type, located at the attribute, once per part, element and attribute.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="attribute">The attribute name.</param>
    internal static void ReportUnknownToken(PptxReadContext context, PptxPartReader reader, string attribute)
    {
        context.Scope.Diagnostics.Report(DiagnosticDescriptors.UnknownPresetToken, reader.CurrentLocation(attribute), default, string.Concat(reader.LocalName, "@", attribute));
    }

    /// <summary>Reports PS1007 for a value that was clamped into the range of its type, located at the attribute, once per part, element and attribute.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="attribute">The attribute name.</param>
    internal static void ReportClamped(PptxReadContext context, PptxPartReader reader, string attribute)
    {
        context.Scope.Diagnostics.Report(DiagnosticDescriptors.ValueOutOfRangeClamped, reader.CurrentLocation(attribute), default, string.Concat(reader.LocalName, "@", attribute));
    }

    /// <summary>
    /// Reads a <c>ST_TileFlipMode</c> attribute: absent is <see cref="TileFlip.None"/>, a token outside the type is <see cref="TileFlip.None"/> with PS1002 and the
    /// token kept. A written attribute is recorded in <see cref="FillReadDetails.DeclaredAttributes"/>.
    /// </summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="details">The details of the fill.</param>
    /// <returns>The flip mode.</returns>
    internal static TileFlip ReadTileFlip(PptxReadContext context, PptxPartReader reader, FillReadDetails.Builder details)
    {
        string? token = reader.GetAttribute("flip");
        if (token is null)
        {
            return TileFlip.None;
        }

        string key = string.Concat(reader.LocalName, "@flip");
        details.AddDeclared(key);
        switch (token)
        {
            case "none":
                return TileFlip.None;
            case "x":
                return TileFlip.X;
            case "y":
                return TileFlip.Y;
            case "xy":
                return TileFlip.XY;
            default:
                ReportUnknownToken(context, reader, "flip");
                details.AddUnknownToken(key, token);
                return TileFlip.None;
        }
    }

    /// <summary>Reads a <c>CT_RelativeRect</c> element (<c>l</c>, <c>t</c>, <c>r</c>, <c>b</c>, each 0 when absent) and keeps its children, which the schema does not have.</summary>
    /// <param name="reader">The reader, on the start tag of the element; it ends at the end of the element.</param>
    /// <param name="values">The value reader.</param>
    /// <param name="details">The details of the fill.</param>
    /// <returns>The rectangle; an attribute that is not a value reads as 0, reported by the value reader.</returns>
    internal static RelativeRect ReadRelativeRect(PptxPartReader reader, PptxValueReader values, FillReadDetails.Builder details)
    {
        _ = values.TryReadRelativeRect(out RelativeRect rect);
        PreserveChildren(reader, details);
        return rect;
    }

    // ---- the choices ---------------------------------------------------------------------------------------------------------------------

    // a:noFill and a:grpFill have no content; anything inside is kept.
    private static Fill ReadMarker(PptxPartReader reader, FillReadDetails.Builder details, Fill fill)
    {
        PreserveChildren(reader, details);
        return fill;
    }

    private static SolidFill? ReadSolid(PptxReadContext context, PptxPartReader reader, PptxValueReader values, FillReadDetails.Builder details)
    {
        DiagnosticLocation location = reader.CurrentLocation();
        ColorSpec? color = DrawingColorReader.ReadChoice(reader, values, new ExtraChoiceCollector(details, SolidFillName));
        if (color is null)
        {
            // CT_SolidColorFillProperties allows an empty element; a SolidFill needs a color, so the element declares nothing the model can hold.
            context.Scope.Diagnostics.Report(s_missingValue, location, default, "solidFill:color");
            return null;
        }

        return new SolidFill(color);
    }

    private static GradientFill ReadGradient(PptxReadContext context, PptxPartReader reader, PptxValueReader values, FillReadDetails.Builder details)
    {
        TileFlip flip = ReadTileFlip(context, reader, details);
        bool? rotateWithShape = values.TryReadBoolean("rotWithShape", out bool rotate) ? rotate : null;

        var stops = new List<GradientStop>();
        GradientShading? shading = null;
        RelativeRect? tileRect = null;
        bool hasStops = false;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (NextChild(reader, depth))
            {
                int childDepth = reader.Depth;
                if (TextReadSupport.IsDrawingMl(reader))
                {
                    switch (reader.LocalName)
                    {
                        case "gsLst" when !hasStops:
                            hasStops = true;
                            ReadStops(context, reader, values, details, stops);
                            FormattingLimits.ReportExcessGradientStops(context, reader, stops.Count);
                            TextReadSupport.FinishChild(reader, childDepth);
                            continue;
                        case "lin" when shading is null:
                            shading = ReadLinear(reader, values, details);
                            continue;
                        case "path" when shading is null:
                            shading = ReadPath(context, reader, values, details);
                            continue;
                        case "tileRect" when tileRect is null:
                            tileRect = ReadRelativeRect(reader, values, details);
                            continue;
                        default:
                            break;
                    }
                }

                Preserve(reader, details, GradFillName);
            }
        }

        return new GradientFill(stops, shading, tileRect, flip, rotateWithShape);
    }

    // a:gsLst: the stops in document order. A stop without a color is dropped with PS0410; anything that is not a:gs is kept.
    private static void ReadStops(PptxReadContext context, PptxPartReader reader, PptxValueReader values, FillReadDetails.Builder details, List<GradientStop> stops)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        while (NextChild(reader, depth))
        {
            if (!TextReadSupport.IsDrawingMl(reader, "gs"))
            {
                Preserve(reader, details, "gsLst");
                continue;
            }

            Ratio position = ReadStopPosition(context, reader, values);
            DiagnosticLocation location = reader.CurrentLocation();
            ColorSpec? color = DrawingColorReader.ReadChoice(reader, values, new ExtraChoiceCollector(details, string.Create(CultureInfo.InvariantCulture, $"gs[{stops.Count}]")));
            if (color is null)
            {
                context.Scope.Diagnostics.Report(s_missingValue, location, default, "gs:color");
                continue;
            }

            stops.Add(new GradientStop(position, color));
        }
    }

    // a:gs@pos, ST_PositiveFixedPercentage and required: a missing value is 0 with PS0410, one outside 0 to 100,000 is clamped with PS1007.
    private static Ratio ReadStopPosition(PptxReadContext context, PptxPartReader reader, PptxValueReader values)
    {
        if (!values.TryReadPercentage("pos", s_anyStopPosition, out Ratio position, required: true))
        {
            return Ratio.Zero;
        }

        if (position.Units is < 0 or > MaxStopPosition)
        {
            ReportClamped(context, reader, "pos");
            return new Ratio(Math.Clamp(position.Units, 0, MaxStopPosition));
        }

        return position;
    }

    private static LinearShading ReadLinear(PptxPartReader reader, PptxValueReader values, FillReadDetails.Builder details)
    {
        Angle angle = Angle.Zero;
        if (reader.GetAttribute("ang") is not null)
        {
            details.AddDeclared("lin@ang");
            _ = values.TryReadAngle("ang", AngleType.PositiveFixedAngle, out angle);
        }

        bool? scaled = values.TryReadBoolean("scaled", out bool isScaled) ? isScaled : null;
        PreserveChildren(reader, details);
        return new LinearShading(angle, scaled);
    }

    private static PathShading ReadPath(PptxReadContext context, PptxPartReader reader, PptxValueReader values, FillReadDetails.Builder details)
    {
        PathShadeKind kind = PathShadeKind.Unknown;
        if (reader.GetAttribute("path") is { } token)
        {
            details.AddDeclared("path@path");
            kind = token switch
            {
                "circle" => PathShadeKind.Circle,
                "rect" => PathShadeKind.Rectangle,
                "shape" => PathShadeKind.Shape,
                _ => PathShadeKind.Unknown,
            };

            if (kind == PathShadeKind.Unknown)
            {
                ReportUnknownToken(context, reader, "path");
                details.AddUnknownToken("path@path", token);
            }
        }

        RelativeRect? focus = null;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (NextChild(reader, depth))
            {
                if (focus is null && TextReadSupport.IsDrawingMl(reader, "fillToRect"))
                {
                    focus = ReadRelativeRect(reader, values, details);
                }
                else
                {
                    Preserve(reader, details, "path");
                }
            }
        }

        return new PathShading(kind, focus);
    }

    private static PatternFill ReadPattern(PptxReadContext context, PptxPartReader reader, PptxValueReader values, FillReadDetails.Builder details)
    {
        PresetPattern? pattern = null;
        string? rawToken = null;
        if (reader.GetAttribute("prst") is { } token)
        {
            PresetPattern known = PresetPatternTokens.GetPattern(token.AsSpan());
            pattern = known;
            if (known == PresetPattern.Unknown)
            {
                rawToken = token;
                ReportUnknownToken(context, reader, "prst");
            }
        }

        ColorSpec? foreground = null;
        ColorSpec? background = null;
        bool hasForeground = false;
        bool hasBackground = false;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (NextChild(reader, depth))
            {
                if (!hasForeground && TextReadSupport.IsDrawingMl(reader, "fgClr"))
                {
                    hasForeground = true;
                    foreground = DrawingColorReader.ReadChoice(reader, values, new ExtraChoiceCollector(details, "fgClr"));
                }
                else if (!hasBackground && TextReadSupport.IsDrawingMl(reader, "bgClr"))
                {
                    hasBackground = true;
                    background = DrawingColorReader.ReadChoice(reader, values, new ExtraChoiceCollector(details, "bgClr"));
                }
                else
                {
                    Preserve(reader, details, PattFillName);
                }
            }
        }

        return new PatternFill(pattern, foreground, background, rawToken);
    }

    // The sink of the color reader for the choices after the first (PS0406): they are kept with the name of the element that holds them.
    private sealed class ExtraChoiceCollector : IMcePreservationSink
    {
        private readonly FillReadDetails.Builder _details;
        private readonly string _parent;

        public ExtraChoiceCollector(FillReadDetails.Builder details, string parent)
        {
            _details = details;
            _parent = parent;
        }

        public void OnIgnoredElement(string rawXml, int childIndex)
        {
            _details.Preserve(_parent, rawXml);
        }

        // The color reader hands over elements only.
        public void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value)
        {
        }

        public void OnAlternateContent(AlternateContentRecord record, int childIndex)
        {
        }

        public void OnProcessContentWrapper(string rawStartTag, int childIndex)
        {
        }
    }
}
