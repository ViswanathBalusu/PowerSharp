// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>What <see cref="LineReader.Read"/> reads: the line and what its record cannot hold.</summary>
/// <param name="Line">The line; every member that the element does not declare is <see langword="null"/>, so <c>&lt;a:ln/&gt;</c> reads as a line that declares nothing.</param>
/// <param name="Details">What the line records cannot hold, which the owner keeps for the writer; <see cref="LineReadDetails.Empty"/> when there is nothing.</param>
internal readonly record struct LineReadResult(LineProperties Line, LineReadDetails Details);

/// <summary>One <c>a:ext</c> element of <c>a:ln/a:extLst</c> in file order.</summary>
/// <param name="Uri">The <c>uri</c> attribute as written, or <see langword="null"/> when the element has none.</param>
/// <param name="RawXml">The <c>a:ext</c> element as the raw XML of the file.</param>
internal readonly record struct LineExtension(string? Uri, string RawXml)
{
    /// <summary>Gets what the relationship identifiers in <see cref="RawXml"/> led to, or default when the line was read without a part.</summary>
    public ImmutableArray<RawRelationship> Relationships { get; init; }

    /// <summary>Gets the part that is written, for an extension that <see cref="LineReadDetails.Bind"/> bound to it.</summary>
    public IBlipWriteHost? Host { get; init; }

    /// <summary>Gives the extension with the identifiers of the part that it is bound to.</summary>
    /// <returns>The extension.</returns>
    public LineExtension Resolve()
    {
        return Host is { } host ? new LineExtension(Uri, RawXmlRelationships.Remap(RawXml, Relationships, host)) : this;
    }
}

/// <summary>
/// The dash and gap of a stop of an <c>a:custDash</c> as the file declared them, for a stop that the model could not hold because a ratio of 0 is not greater than zero
/// (FR-FMT-094). The model keeps the smallest ratio, 1 unit, in its place; the writer gives the declared values back while the stop still holds that ratio.
/// </summary>
/// <param name="Index">The index of the stop in <see cref="CustomDash.Stops"/>.</param>
/// <param name="DashUnits">The declared <c>d</c> in 1/100,000 of the line width, after the value reader's clamp into the type (0 or more).</param>
/// <param name="SpaceUnits">The declared <c>sp</c> in 1/100,000 of the line width, after the value reader's clamp into the type (0 or more).</param>
internal readonly record struct DashStopOriginal(int Index, int DashUnits, int SpaceUnits);

/// <summary>
/// What an <c>a:ln</c> holds that the immutable <see cref="LineProperties"/> cannot (spec 10 section 5.8, SR-FMT-050 to SR-FMT-056, SR-FMT-111): the details of its fill,
/// the tokens of enumeration attributes that are not in their simple type, which attributes the file wrote where the model slot cannot tell a written default from an
/// absent attribute, the stops of a custom dash whose ratio had to be raised, the extensions of <c>a:extLst</c> in file order, and the elements that no member maps. Line
/// records are shared between owners and hold no preserved content, so the owner of the line slot keeps this object next to the line and gives it back to the line
/// writer, as the fill slots keep <see cref="FillReadDetails"/>.
/// </summary>
/// <remarks>
/// <para>
/// The object is immutable. Keys name the element and attribute by local names (<c>headEnd@type</c>); within one line each element occurs once in the records.
/// </para>
/// <para>
/// The parent of a preserved element says where the writer puts it back, so that the children of the line stay in schema order (SR-FMT-056):
/// <c>after:fill</c>, <c>after:dash</c>, <c>after:join</c>, <c>after:headEnd</c> and <c>after:tailEnd</c> right behind the slot of that name, for a repeated element of that
/// choice and for a picture fill or group fill, which a line does not allow (<c>FR-FMT-092</c>); <c>ln</c> for an element that is not a child of the schema, behind the end
/// tail and before <c>a:extLst</c>; and the local name of the element that holds it (<c>headEnd</c>, <c>tailEnd</c>, <c>round</c>, <c>bevel</c>, <c>miter</c>, <c>prstDash</c>,
/// <c>custDash</c>, or <c>ds[n]</c> for the stop at index n of <see cref="CustomDash.Stops"/>) for content that an element of the schema does not have, written at the
/// end of that element. Extensions are never preserved here but in <see cref="Extensions"/>; a second <c>a:extLst</c> is preserved with the parent <c>ln</c>.
/// </para>
/// </remarks>
internal sealed class LineReadDetails
{
    /// <summary>The prefix of <see cref="FillPreservedElement.Parent"/> for an element that goes back right behind the slot of that name.</summary>
    internal const string AfterPrefix = "after:";

    private LineReadDetails(
        FillReadDetails fill,
        ImmutableArray<FillAttributeToken> unknownTokens,
        ImmutableArray<string> declaredAttributes,
        ImmutableArray<DashStopOriginal> dashStopOriginals,
        bool hasEmptyCustomDash,
        ImmutableArray<LineExtension> extensions,
        ImmutableArray<FillPreservedElement> preservedElements)
    {
        Fill = fill;
        UnknownTokens = unknownTokens;
        DeclaredAttributes = declaredAttributes;
        DashStopOriginals = dashStopOriginals;
        HasEmptyCustomDash = hasEmptyCustomDash;
        Extensions = extensions;
        PreservedElements = preservedElements;
    }

    /// <summary>Gets the details of a line that the records hold completely.</summary>
    public static LineReadDetails Empty { get; } = new(FillReadDetails.Empty, [], [], [], false, [], []);

    /// <summary>Gets what the fill records cannot hold of the fill of the line, or <see cref="FillReadDetails.Empty"/> when the line has no fill element.</summary>
    public FillReadDetails Fill { get; }

    /// <summary>
    /// Gets the tokens that are not values of their simple types, in document order: <c>ln@cap</c>, <c>ln@cmpd</c>, <c>ln@algn</c>, <c>prstDash@val</c>, <c>headEnd@type</c>,
    /// <c>headEnd@w</c>, <c>headEnd@len</c> and the same three of <c>tailEnd</c>. The model reads the token as absent, except for <c>prstDash@val</c>
    /// (<see cref="PresetLineDash.Unknown"/>) and the two <c>type</c> attributes (<see cref="LineEndType.None"/>).
    /// </summary>
    public ImmutableArray<FillAttributeToken> UnknownTokens { get; }

    /// <summary>
    /// Gets the attributes that the file wrote whose model slot is not nullable: <c>prstDash@val</c>, <c>headEnd@type</c> and <c>tailEnd@type</c>, in document order. A
    /// <c>prstDash</c> that is not listed had no <c>val</c> and read as <see cref="PresetLineDash.Solid"/>; a <c>type</c> that is not listed read as
    /// <see cref="LineEndType.None"/>, the schema default.
    /// </summary>
    public ImmutableArray<string> DeclaredAttributes { get; }

    /// <summary>Gets the declared values of the stops of the <c>a:custDash</c> whose dash or gap was 0, in document order.</summary>
    public ImmutableArray<DashStopOriginal> DashStopOriginals { get; }

    /// <summary>
    /// Gets a value indicating whether the file had an <c>a:custDash</c> without a single <c>a:ds</c>, which the schema allows and which a <see cref="CustomDash"/> cannot
    /// hold; it read as <see cref="LineDash.Solid"/>, a pattern without gaps.
    /// </summary>
    public bool HasEmptyCustomDash { get; }

    /// <summary>
    /// Gets the <c>a:ext</c> elements of <c>a:ln/a:extLst</c> in file order, every one of them, the sketch extension of SR-FMT-055 included: <see cref="LineProperties.Sketch"/> maps from it
    /// (<see cref="LineSketchMapping"/>) and the writer gives it back through <see cref="LineSketchMapping.Write"/>.
    /// </summary>
    public ImmutableArray<LineExtension> Extensions { get; }

    /// <summary>Gets the elements that no member maps, in document order.</summary>
    public ImmutableArray<FillPreservedElement> PreservedElements { get; }

    /// <summary>Gives the details for a write, with the kept elements and extensions bound to the part that is written.</summary>
    /// <param name="host">The part, or <see langword="null"/> when the caller has none.</param>
    /// <returns>The details; this object when nothing that is kept names a relationship.</returns>
    public LineReadDetails Bind(IBlipWriteHost? host)
    {
        ImmutableArray<FillPreservedElement> bound = KeptElements.Bind(PreservedElements, host);
        ImmutableArray<LineExtension>.Builder? extensions = null;
        for (int i = 0; host is not null && i < Extensions.Length; i++)
        {
            if (!Extensions[i].Relationships.IsDefaultOrEmpty)
            {
                extensions ??= Extensions.ToBuilder();
                extensions[i] = Extensions[i] with { Host = host };
            }
        }

        return bound == PreservedElements && extensions is null
            ? this
            : new LineReadDetails(Fill, UnknownTokens, DeclaredAttributes, DashStopOriginals, HasEmptyCustomDash, extensions?.ToImmutable() ?? Extensions, bound);
    }

    /// <summary>Gets a value indicating whether the records hold the line completely.</summary>
    public bool IsEmpty =>
        Fill.IsEmpty && UnknownTokens.IsEmpty && DeclaredAttributes.IsEmpty && DashStopOriginals.IsEmpty && !HasEmptyCustomDash && Extensions.IsEmpty && PreservedElements.IsEmpty;

    /// <summary>Gets the token that the file wrote for an attribute whose value is not in its simple type.</summary>
    /// <param name="key">The element and attribute, for example <c>headEnd@w</c>.</param>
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
    /// <param name="key">The element and attribute, for example <c>headEnd@type</c>.</param>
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

    /// <summary>Collects the details while a line is read.</summary>
    internal sealed class Builder
    {
        private ImmutableArray<FillAttributeToken>.Builder? _tokens;
        private ImmutableArray<string>.Builder? _declared;
        private ImmutableArray<DashStopOriginal>.Builder? _originals;
        private ImmutableArray<LineExtension>.Builder? _extensions;
        private ImmutableArray<FillPreservedElement>.Builder? _preserved;

        /// <summary>Gets the part that is read, or <see langword="null"/> when the caller has none.</summary>
        public IBlipReadHost? Host { get; init; }

        /// <summary>Gets or sets the details of the fill of the line.</summary>
        public FillReadDetails Fill { get; set; } = FillReadDetails.Empty;

        /// <summary>Gets or sets a value indicating whether the file had an empty <c>a:custDash</c>.</summary>
        public bool HasEmptyCustomDash { get; set; }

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

        /// <summary>Records the declared values of a custom dash stop whose ratio was raised.</summary>
        /// <param name="original">The declared values.</param>
        public void AddDashStopOriginal(DashStopOriginal original)
        {
            (_originals ??= ImmutableArray.CreateBuilder<DashStopOriginal>()).Add(original);
        }

        /// <summary>Records an extension.</summary>
        /// <param name="extension">The extension.</param>
        public void AddExtension(LineExtension extension)
        {
            (_extensions ??= ImmutableArray.CreateBuilder<LineExtension>()).Add(extension);
        }

        /// <summary>Records an element that no member maps.</summary>
        /// <param name="parent">Where the element goes back (see <see cref="LineReadDetails"/>).</param>
        /// <param name="xml">The element as raw XML.</param>
        public void Preserve(string parent, string xml)
        {
            (_preserved ??= ImmutableArray.CreateBuilder<FillPreservedElement>()).Add(new FillPreservedElement(parent, xml));
        }

        /// <summary>Gives the details collected so far.</summary>
        /// <returns><see cref="Empty"/> when nothing was collected.</returns>
        public LineReadDetails Build()
        {
            if (Fill.IsEmpty && _tokens is null && _declared is null && _originals is null && !HasEmptyCustomDash && _extensions is null && _preserved is null)
            {
                return Empty;
            }

            return new LineReadDetails(
                Fill,
                _tokens?.ToImmutable() ?? [],
                _declared?.ToImmutable() ?? [],
                _originals?.ToImmutable() ?? [],
                HasEmptyCustomDash,
                _extensions?.ToImmutable() ?? [],
                KeptElements.Capture(_preserved, Host));
        }
    }
}

/// <summary>
/// Reads the line of DrawingML (<c>a:ln</c>, <c>CT_LineProperties</c>) into a <see cref="LineProperties"/> (spec 10 section 5.8, SR-FMT-050 to SR-FMT-054, SR-FMT-111). One
/// reader serves every container that holds a line (<c>p:spPr</c>, <c>p:grpSpPr</c>, <c>a:tcPr</c> through <c>a:lnL</c>, <c>a:lnR</c>, <c>a:lnT</c>, <c>a:lnB</c>, <c>a:lnTlToBr</c>
/// and <c>a:lnBlToTr</c>, <c>a:rPr</c>, <c>a:lnStyleLst</c> of the theme, <c>c:spPr</c>): the container's reader recognises its element, which has the same content model
/// whatever its name, and calls <see cref="IsLine"/> or reads it directly with <see cref="Read"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Position.</b> <see cref="Read"/> is called with the reader on the start tag of the line element and returns with the reader on its end tag, or on its start tag when the
/// element is empty, as <see cref="FillReader"/> does. The local name is not checked: <c>a:lnL</c> and its five relatives have the type of <c>a:ln</c>.
/// </para>
/// <para>
/// <b>Attributes.</b> <c>w</c> (<c>ST_LineWidth</c>, 0 to 20,116,800 EMU, clamped by the value reader with PS0411), <c>cap</c> (<c>rnd</c>, <c>sq</c>, <c>flat</c>), <c>cmpd</c>
/// (<c>sng</c>, <c>dbl</c>, <c>thickThin</c>, <c>thinThick</c>, <c>tri</c>) and <c>algn</c> (<c>ctr</c>, <c>in</c>) map with an absent attribute kept as <see langword="null"/>
/// (SR-FMT-050). A value that is not in its type reads as <see langword="null"/>, and for an enumeration it is reported with PS1002 and kept in
/// <see cref="LineReadDetails.UnknownTokens"/>.
/// </para>
/// <para>
/// <b>Children.</b> The children are read in any order and the first of each kind is mapped; the writer puts them back in schema order (SR-FMT-056). The fill choice
/// (<c>a:noFill</c>, <c>a:solidFill</c>, <c>a:gradFill</c>, <c>a:pattFill</c>) goes through <see cref="FillReader"/> (SR-FMT-051). A picture fill or a group fill is not a line
/// fill (FR-FMT-092): it is reported with PS0410 and preserved. <c>a:prstDash</c> maps through its 11 tokens, an absent <c>val</c> reading as <see cref="PresetLineDash.Solid"/> and a
/// token outside the type as <see cref="PresetLineDash.Unknown"/> with PS1002 (SR-FMT-052). <c>a:custDash</c> maps every <c>a:ds</c> to a <see cref="DashStop"/> with
/// <c>d</c> and <c>sp</c> (<c>ST_PositivePercentage</c>, default 0); a ratio of 0 is raised to 1 unit with PS1007 because a <see cref="CustomDash"/> needs ratios greater than zero
/// (FR-FMT-094), and the declared values are kept in <see cref="LineReadDetails.DashStopOriginals"/>. <c>a:round</c>, <c>a:bevel</c> and <c>a:miter</c> (with <c>lim</c>, absent
/// <see langword="null"/>) map to <see cref="LineJoin"/> (SR-FMT-053). <c>a:headEnd</c> and <c>a:tailEnd</c> map <c>type</c> (absent <see cref="LineEndType.None"/>), <c>w</c> and
/// <c>len</c> (absent <see langword="null"/>) to <see cref="LineEnd"/> (SR-FMT-054).
/// </para>
/// <para>
/// <b>Extensions.</b> Each <c>a:ext</c> of the first <c>a:extLst</c> is kept as the raw XML of the file in <see cref="LineReadDetails.Extensions"/>, so that the processed view never
/// moves into the Office namespaces; the sketch style of <c>ask:lineSketchStyleProps</c> is mapped from the first extension that holds one (<see cref="LineSketchMapping"/>, SR-FMT-055) into
/// <see cref="LineProperties.Sketch"/>, and the extension stays in the list for the writer. More than <c>MaxExtensionsPerList</c> extensions are
/// dropped, and so is a child of the list that is not an <c>a:ext</c>, as <see cref="BlipReader"/> does.
/// </para>
/// <para>
/// <b>What is kept beside the record.</b> A repeated element of a kind, an element that the schema does not allow and the content of an element that has none are kept as raw XML in
/// <see cref="LineReadDetails.PreservedElements"/> with the parent that tells the writer where they go back (SR-FMT-111). Attributes outside the schema are not read. Content in
/// an ignorable namespace is left out of the processed view and goes to the preservation sink of the part, which belongs to the owner of the line.
/// </para>
/// </remarks>
internal static class LineReader
{
    private const string LineName = "ln";
    private const string PresetDashName = "prstDash";
    private const string CustomDashName = "custDash";
    private const string DashStopName = "ds";
    private const string RoundName = "round";
    private const string BevelName = "bevel";
    private const string MiterName = "miter";
    private const string HeadEndName = "headEnd";
    private const string TailEndName = "tailEnd";
    private const string AfterFill = LineReadDetails.AfterPrefix + "fill";
    private const string AfterDash = LineReadDetails.AfterPrefix + "dash";
    private const string AfterJoin = LineReadDetails.AfterPrefix + "join";

    // PS0410 is owned by chapter 04 and is not among the generated descriptors of this assembly; the value reader declares it the same way.
    private static readonly DiagnosticDescriptor s_invalidValue = new(
        DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
        "InvalidValue",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("A value could not be parsed for its type, or a required value is missing; the default is used."),
        "ps0410");

    /// <summary>The smallest ratio of a dash or a gap of a custom dash, 1 unit (1/100,000 of the line width).</summary>
    internal static readonly Ratio MinimumDashRatio = new(1);

    /// <summary>Tells whether the reader is on <c>a:ln</c>.</summary>
    /// <param name="reader">The reader.</param>
    /// <returns><see langword="true"/> when the current node is the element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public static bool IsLine(PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.NodeType == XmlNodeType.Element && TextReadSupport.IsDrawingMl(reader, LineName);
    }

    /// <summary>Reads the line element that the reader is on (SR-FMT-050 to SR-FMT-054).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of <c>a:ln</c> or of an element of its type. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
    /// <param name="blipHost">The part that holds the element, for the relationships in what the line keeps as raw XML, or <see langword="null"/> when the caller has none.</param>
    /// <returns>The line and what its record cannot hold.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    public static LineReadResult Read(PptxReadContext context, PptxPartReader reader, IBlipReadHost? blipHost = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        _ = reader.MoveToElement();
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of a line element.", nameof(reader));
        }

        var values = new PptxValueReader(context, reader);
        var details = new LineReadDetails.Builder { Host = blipHost };
        Length? width = values.TryReadCoordinate("w", CoordinateType.LineWidth, out Length declaredWidth) ? declaredWidth : null;
        LineCap? cap = ReadCap(context, reader, details);
        CompoundLine? compound = ReadCompound(context, reader, details);
        PenAlignment? alignment = ReadAlignment(context, reader, details);

        Fill? fill = null;
        LineDash? dash = null;
        LineJoin? join = null;
        LineEnd? head = null;
        LineEnd? tail = null;
        bool hasFill = false;
        bool hasDash = false;
        bool hasJoin = false;
        bool hasHead = false;
        bool hasTail = false;
        bool hasExtensions = false;
        LineSketch? sketch = null;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (FillReader.NextChild(reader, depth))
            {
                if (!TextReadSupport.IsDrawingMl(reader))
                {
                    Preserve(reader, details, LineName);
                    continue;
                }

                string name = reader.LocalName;
                if (FillReader.IsFillChoice(reader))
                {
                    if (name is "blipFill" or "grpFill")
                    {
                        // FR-FMT-092: a line fill is no fill, solid, gradient or pattern; the element is kept where the fill goes.
                        context.Scope.Diagnostics.Report(s_invalidValue, reader.CurrentLocation(), default, "ln:fill");
                        Preserve(reader, details, AfterFill);
                    }
                    else if (hasFill)
                    {
                        Preserve(reader, details, AfterFill);
                    }
                    else
                    {
                        hasFill = true;
                        FillReadResult result = FillReader.Read(context, reader, blipHost ?? NoImages.Instance);
                        fill = result.Fill;
                        details.Fill = result.Details;
                    }

                    continue;
                }

                switch (name)
                {
                    case PresetDashName or CustomDashName:
                        if (hasDash)
                        {
                            Preserve(reader, details, AfterDash);
                        }
                        else
                        {
                            hasDash = true;
                            dash = name == PresetDashName ? ReadPresetDash(context, reader, details) : ReadCustomDash(context, reader, values, details);
                        }

                        break;
                    case RoundName or BevelName or MiterName:
                        if (hasJoin)
                        {
                            Preserve(reader, details, AfterJoin);
                        }
                        else
                        {
                            hasJoin = true;
                            join = ReadJoin(reader, values, details);
                        }

                        break;
                    case HeadEndName:
                        if (hasHead)
                        {
                            Preserve(reader, details, LineReadDetails.AfterPrefix + HeadEndName);
                        }
                        else
                        {
                            hasHead = true;
                            head = ReadEnd(context, reader, details);
                        }

                        break;
                    case TailEndName:
                        if (hasTail)
                        {
                            Preserve(reader, details, LineReadDetails.AfterPrefix + TailEndName);
                        }
                        else
                        {
                            hasTail = true;
                            tail = ReadEnd(context, reader, details);
                        }

                        break;
                    case PptxNames.ExtLst when !hasExtensions:
                        hasExtensions = true;
                        sketch = ReadExtensions(context, reader, values, details);
                        break;
                    default:
                        Preserve(reader, details, LineName);
                        break;
                }
            }
        }

        var line = new LineProperties(width, cap, compound, alignment, fill, dash, join, head, tail, sketch);
        return new LineReadResult(line, details.Build());
    }

    // ---- token tables shared with the writer -----------------------------------------------------------------------------------------------

    /// <summary>Maps a <c>ST_LineCap</c> token.</summary>
    /// <param name="token">The token.</param>
    /// <param name="cap">The cap when the token is one of the three of the type.</param>
    /// <returns><see langword="true"/> when the token is in the type.</returns>
    internal static bool TryParseCap(string token, out LineCap cap)
    {
        (bool known, cap) = token switch
        {
            "rnd" => (true, LineCap.Round),
            "sq" => (true, LineCap.Square),
            "flat" => (true, LineCap.Flat),
            _ => (false, default),
        };
        return known;
    }

    /// <summary>Maps a <c>ST_CompoundLine</c> token.</summary>
    /// <param name="token">The token.</param>
    /// <param name="compound">The compound type when the token is one of the five of the type.</param>
    /// <returns><see langword="true"/> when the token is in the type.</returns>
    internal static bool TryParseCompound(string token, out CompoundLine compound)
    {
        (bool known, compound) = token switch
        {
            "sng" => (true, CompoundLine.Single),
            "dbl" => (true, CompoundLine.Double),
            "thickThin" => (true, CompoundLine.ThickThin),
            "thinThick" => (true, CompoundLine.ThinThick),
            "tri" => (true, CompoundLine.Triple),
            _ => (false, default),
        };
        return known;
    }

    /// <summary>Maps a <c>ST_PenAlignment</c> token.</summary>
    /// <param name="token">The token.</param>
    /// <param name="alignment">The alignment when the token is one of the two of the type.</param>
    /// <returns><see langword="true"/> when the token is in the type.</returns>
    internal static bool TryParseAlignment(string token, out PenAlignment alignment)
    {
        (bool known, alignment) = token switch
        {
            "ctr" => (true, PenAlignment.Center),
            "in" => (true, PenAlignment.Inset),
            _ => (false, default),
        };
        return known;
    }

    /// <summary>Maps a <c>ST_PresetLineDashVal</c> token.</summary>
    /// <param name="token">The token.</param>
    /// <param name="preset">The preset when the token is one of the 11 of the type.</param>
    /// <returns><see langword="true"/> when the token is in the type.</returns>
    internal static bool TryParsePresetDash(string token, out PresetLineDash preset)
    {
        (bool known, preset) = token switch
        {
            "solid" => (true, PresetLineDash.Solid),
            "dot" => (true, PresetLineDash.Dot),
            "dash" => (true, PresetLineDash.Dash),
            "lgDash" => (true, PresetLineDash.LargeDash),
            "dashDot" => (true, PresetLineDash.DashDot),
            "lgDashDot" => (true, PresetLineDash.LargeDashDot),
            "lgDashDotDot" => (true, PresetLineDash.LargeDashDotDot),
            "sysDash" => (true, PresetLineDash.SystemDash),
            "sysDot" => (true, PresetLineDash.SystemDot),
            "sysDashDot" => (true, PresetLineDash.SystemDashDot),
            "sysDashDotDot" => (true, PresetLineDash.SystemDashDotDot),
            _ => (false, PresetLineDash.Unknown),
        };
        return known;
    }

    /// <summary>Maps a <c>ST_LineEndType</c> token.</summary>
    /// <param name="token">The token.</param>
    /// <param name="type">The type when the token is one of the six of the type.</param>
    /// <returns><see langword="true"/> when the token is in the type.</returns>
    internal static bool TryParseEndType(string token, out LineEndType type)
    {
        (bool known, type) = token switch
        {
            "none" => (true, LineEndType.None),
            "triangle" => (true, LineEndType.Triangle),
            "stealth" => (true, LineEndType.Stealth),
            "diamond" => (true, LineEndType.Diamond),
            "oval" => (true, LineEndType.Oval),
            "arrow" => (true, LineEndType.Arrow),
            _ => (false, LineEndType.None),
        };
        return known;
    }

    /// <summary>Maps a <c>ST_LineEndWidth</c> or <c>ST_LineEndLength</c> token.</summary>
    /// <param name="token">The token.</param>
    /// <param name="size">The size when the token is one of the three of the types.</param>
    /// <returns><see langword="true"/> when the token is in the types.</returns>
    internal static bool TryParseEndSize(string token, out LineEndSize size)
    {
        (bool known, size) = token switch
        {
            "sm" => (true, LineEndSize.Small),
            "med" => (true, LineEndSize.Medium),
            "lg" => (true, LineEndSize.Large),
            _ => (false, default),
        };
        return known;
    }

    // ---- attributes -------------------------------------------------------------------------------------------------------------------------

    private static string Key(PptxPartReader reader, string attribute)
    {
        return string.Concat(reader.LocalName, "@", attribute);
    }

    private static LineCap? ReadCap(PptxReadContext context, PptxPartReader reader, LineReadDetails.Builder details)
    {
        string? token = reader.GetAttribute("cap");
        if (token is null)
        {
            return null;
        }

        if (TryParseCap(token, out LineCap cap))
        {
            return cap;
        }

        FillReader.ReportUnknownToken(context, reader, "cap");
        details.AddUnknownToken(Key(reader, "cap"), token);
        return null;
    }

    private static CompoundLine? ReadCompound(PptxReadContext context, PptxPartReader reader, LineReadDetails.Builder details)
    {
        string? token = reader.GetAttribute("cmpd");
        if (token is null)
        {
            return null;
        }

        if (TryParseCompound(token, out CompoundLine compound))
        {
            return compound;
        }

        FillReader.ReportUnknownToken(context, reader, "cmpd");
        details.AddUnknownToken(Key(reader, "cmpd"), token);
        return null;
    }

    private static PenAlignment? ReadAlignment(PptxReadContext context, PptxPartReader reader, LineReadDetails.Builder details)
    {
        string? token = reader.GetAttribute("algn");
        if (token is null)
        {
            return null;
        }

        if (TryParseAlignment(token, out PenAlignment alignment))
        {
            return alignment;
        }

        FillReader.ReportUnknownToken(context, reader, "algn");
        details.AddUnknownToken(Key(reader, "algn"), token);
        return null;
    }

    // ---- dash -------------------------------------------------------------------------------------------------------------------------------

    // CT_PresetLineDashProperties: val (optional, no default); no children. An absent val reads as solid and is not recorded as declared.
    private static PresetDash ReadPresetDash(PptxReadContext context, PptxPartReader reader, LineReadDetails.Builder details)
    {
        PresetLineDash preset = PresetLineDash.Solid;
        if (reader.GetAttribute("val") is { } token)
        {
            string key = Key(reader, "val");
            details.AddDeclared(key);
            if (!TryParsePresetDash(token, out preset))
            {
                FillReader.ReportUnknownToken(context, reader, "val");
                details.AddUnknownToken(key, token);
            }
        }

        PreserveChildren(reader, details, PresetDashName);
        return new PresetDash(preset);
    }

    // CT_DashStopList: the a:ds children in document order (SR-FMT-052). An empty list reads as solid.
    private static LineDash ReadCustomDash(PptxReadContext context, PptxPartReader reader, PptxValueReader values, LineReadDetails.Builder details)
    {
        var stops = new List<DashStop>();
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (FillReader.NextChild(reader, depth))
            {
                if (TextReadSupport.IsDrawingMl(reader, DashStopName))
                {
                    stops.Add(ReadDashStop(context, reader, values, details, stops.Count));
                }
                else
                {
                    Preserve(reader, details, CustomDashName);
                }
            }
        }

        if (stops.Count == 0)
        {
            details.HasEmptyCustomDash = true;
            return LineDash.Solid;
        }

        return new CustomDash(stops);
    }

    // CT_DashStop: d and sp, ST_PositivePercentage, default 0. A ratio of 0 cannot be held (FR-FMT-094), so it is raised to 1 unit with PS1007 and the declared pair is kept.
    private static DashStop ReadDashStop(PptxReadContext context, PptxPartReader reader, PptxValueReader values, LineReadDetails.Builder details, int index)
    {
        Ratio dash = ReadDashRatio(context, reader, values, "d", out bool dashRaised);
        Ratio space = ReadDashRatio(context, reader, values, "sp", out bool spaceRaised);
        if (dashRaised || spaceRaised)
        {
            details.AddDashStopOriginal(new DashStopOriginal(index, dashRaised ? 0 : dash.Units, spaceRaised ? 0 : space.Units));
        }

        PreserveChildren(reader, details, string.Create(CultureInfo.InvariantCulture, $"{DashStopName}[{index}]"));
        return new DashStop(dashRaised ? MinimumDashRatio : dash, spaceRaised ? MinimumDashRatio : space);
    }

    private static Ratio ReadDashRatio(PptxReadContext context, PptxPartReader reader, PptxValueReader values, string attribute, out bool raised)
    {
        raised = false;
        _ = values.TryReadPercentage(attribute, PercentageType.PositivePercentage, out Ratio ratio);
        if (ratio.Units <= 0)
        {
            raised = true;
            FillReader.ReportClamped(context, reader, attribute);
            return MinimumDashRatio;
        }

        return ratio;
    }

    // ---- join -------------------------------------------------------------------------------------------------------------------------------

    // EG_LineJoinProperties: a:round and a:bevel are empty, a:miter has the optional lim (ST_PositivePercentage, no default).
    private static LineJoin ReadJoin(PptxPartReader reader, PptxValueReader values, LineReadDetails.Builder details)
    {
        string name = reader.LocalName;
        LineJoin join;
        switch (name)
        {
            case RoundName:
                join = LineJoin.Round;
                break;
            case BevelName:
                join = LineJoin.Bevel;
                break;
            default:
                Ratio? limit = values.TryReadPercentage("lim", PercentageType.PositivePercentage, out Ratio declared) ? declared : null;
                join = LineJoin.Miter(limit);
                break;
        }

        PreserveChildren(reader, details, name);
        return join;
    }

    // ---- ends -------------------------------------------------------------------------------------------------------------------------------

    // CT_LineEndProperties: type (default none), w and len (optional, no default).
    private static LineEnd ReadEnd(PptxReadContext context, PptxPartReader reader, LineReadDetails.Builder details)
    {
        string name = reader.LocalName;
        LineEndType type = LineEndType.None;
        if (reader.GetAttribute("type") is { } typeToken)
        {
            string key = Key(reader, "type");
            details.AddDeclared(key);
            if (!TryParseEndType(typeToken, out type))
            {
                FillReader.ReportUnknownToken(context, reader, "type");
                details.AddUnknownToken(key, typeToken);
            }
        }

        LineEndSize? width = ReadEndSize(context, reader, details, "w");
        LineEndSize? length = ReadEndSize(context, reader, details, "len");
        PreserveChildren(reader, details, name);
        return new LineEnd(type, width, length);
    }

    private static LineEndSize? ReadEndSize(PptxReadContext context, PptxPartReader reader, LineReadDetails.Builder details, string attribute)
    {
        string? token = reader.GetAttribute(attribute);
        if (token is null)
        {
            return null;
        }

        if (TryParseEndSize(token, out LineEndSize size))
        {
            return size;
        }

        FillReader.ReportUnknownToken(context, reader, attribute);
        details.AddUnknownToken(Key(reader, attribute), token);
        return null;
    }

    // ---- extensions -------------------------------------------------------------------------------------------------------------------------

    // Keeps the extensions and maps the first sketch extension to the sketch of the line.
    private static LineSketch? ReadExtensions(PptxReadContext context, PptxPartReader reader, PptxValueReader values, LineReadDetails.Builder details)
    {
        if (reader.IsEmptyElement)
        {
            return null;
        }

        LineSketch? sketch = null;
        long limit = context.Scope.Limits.MaxExtensionsPerList;
        int count = 0;
        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            bool isExtension = TextReadSupport.IsDrawingMl(reader, PptxNames.Ext);
            string? uri = isExtension ? reader.GetAttribute("uri") : null;

            // The raw XML of the input: the processed view does not move into the Office namespaces, which the reader may not understand (PS0653).
            string xml = reader.ReadRawElement(out _);
            if (!isExtension || count >= limit)
            {
                continue;
            }

            count++;
            var extension = new LineExtension(uri, xml);
            if (details.Host is { } host && RawXmlRelationships.Capture(xml, host) is { IsEmpty: false } relationships)
            {
                extension = extension with { Relationships = relationships };
            }
            details.AddExtension(extension);
            if (sketch is null && LineSketchMapping.Read(context, reader, values, extension) is { } mapped)
            {
                sketch = mapped.Sketch;
            }
        }

        return sketch;
    }

    // ---- preservation -----------------------------------------------------------------------------------------------------------------------

    private static void Preserve(PptxPartReader reader, LineReadDetails.Builder details, string parent)
    {
        details.Preserve(parent, reader.ReadRawElement(out _));
    }

    // Keeps every child of the element that the reader is on, which the schema leaves empty, and returns at its end.
    private static void PreserveChildren(PptxPartReader reader, LineReadDetails.Builder details, string parent)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            Preserve(reader, details, parent);
        }
    }

    // The host of a read without a part. A line holds no picture fill, so no image relationship is ever asked for.
    private sealed class NoImages : IBlipReadHost
    {
        internal static readonly NoImages Instance = new();

        public bool HasRelationships => false;

        public Relationship? GetRelationship(string id)
        {
            return null;
        }

        public bool TryGetImage(Relationship relationship, out ImageReference image)
        {
            image = default;
            return false;
        }
    }
}
