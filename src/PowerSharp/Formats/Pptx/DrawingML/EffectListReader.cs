// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Xml;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>What <see cref="EffectListReader.Read"/> reads: the effect list and what its records cannot hold.</summary>
/// <param name="List">The effect list; <see cref="EffectList.Empty"/> for an element that declares no effect.</param>
/// <param name="Details">What the effect records cannot hold, which the owner keeps for the writer; <see cref="EffectListReadDetails.Empty"/> when there is nothing.</param>
internal readonly record struct EffectListReadResult(EffectList List, EffectListReadDetails Details);

/// <summary>
/// What an <c>a:effectLst</c> holds that the immutable effect records cannot (spec 10 section 5.7, SR-FMT-061 to SR-FMT-069, SR-FMT-111): the tokens of enumeration
/// attributes that are not in their simple type, which attributes the file wrote (so that the writer omits schema defaults only when they were not read), which effects had
/// no color child, the elements that no record maps, and the details of the fill of <c>a:fillOverlay</c>. Effect records are shared between owners and hold no preserved
/// content, so the owner of the effect slot keeps this object next to the list and gives it back to <see cref="EffectListWriter"/>, as the fill slots keep
/// <see cref="FillReadDetails"/>.
/// </summary>
/// <remarks>
/// The object is immutable. Keys name the element and attribute by local names (<c>outerShdw@sx</c>); within one list each effect occurs once in the records. The parent of a
/// preserved element is the local name of the effect that held it, <c>effectLst</c> for an element of the list that is not an effect (written at the end of the list), or
/// <c>after:</c> and the local name of an effect for a second occurrence of that effect, which the schema does not allow and which is written right behind the first, so that
/// the children of the list stay in schema order (SR-FMT-113).
/// </remarks>
internal sealed class EffectListReadDetails
{
    /// <summary>The prefix of <see cref="FillPreservedElement.Parent"/> for a repeated effect, which goes back right behind the effect of the same name.</summary>
    internal const string AfterPrefix = "after:";

    private EffectListReadDetails(
        ImmutableArray<FillAttributeToken> unknownTokens,
        ImmutableArray<string> declaredAttributes,
        ImmutableArray<string> absentColors,
        ImmutableArray<FillPreservedElement> preservedElements,
        FillReadDetails? overlayFill)
    {
        UnknownTokens = unknownTokens;
        DeclaredAttributes = declaredAttributes;
        AbsentColors = absentColors;
        PreservedElements = preservedElements;
        OverlayFill = overlayFill;
    }

    /// <summary>Gets the details of an effect list that the records hold completely.</summary>
    public static EffectListReadDetails Empty { get; } = new([], [], [], [], null);

    /// <summary>Gets the tokens that are not values of their simple types (<c>fillOverlay@blend</c>, <c>outerShdw@algn</c>, <c>reflection@algn</c>), in document order.</summary>
    public ImmutableArray<FillAttributeToken> UnknownTokens { get; }

    /// <summary>Gets the optional attributes that the file wrote, as <c>element@attribute</c>, in document order.</summary>
    public ImmutableArray<string> DeclaredAttributes { get; }

    /// <summary>Gets the local names of the effects that had no color child (<c>glow</c>, <c>innerShdw</c>, <c>outerShdw</c>, <c>prstShdw</c>), which read as <see cref="EffectListReader.ImpliedColor"/>.</summary>
    public ImmutableArray<string> AbsentColors { get; }

    /// <summary>Gets the elements that no record maps, in document order.</summary>
    public ImmutableArray<FillPreservedElement> PreservedElements { get; }

    /// <summary>Gets what the fill records cannot hold of the fill of <c>a:fillOverlay</c>, or <see langword="null"/> when there is nothing.</summary>
    public FillReadDetails? OverlayFill { get; }

    /// <summary>Gives the details for a write, with the kept elements bound to the part that is written.</summary>
    /// <param name="host">The part.</param>
    /// <returns>The details; this object when no kept element names a relationship.</returns>
    public EffectListReadDetails Bind(IBlipWriteHost host)
    {
        ImmutableArray<FillPreservedElement> bound = KeptElements.Bind(PreservedElements, host);
        return bound == PreservedElements ? this : new EffectListReadDetails(UnknownTokens, DeclaredAttributes, AbsentColors, bound, OverlayFill);
    }

    /// <summary>Gets a value indicating whether the records hold the list completely.</summary>
    public bool IsEmpty =>
        UnknownTokens.IsEmpty && DeclaredAttributes.IsEmpty && AbsentColors.IsEmpty && PreservedElements.IsEmpty && (OverlayFill is null || OverlayFill.IsEmpty);

    /// <summary>Gets the token that the file wrote for an attribute whose value is not in its simple type.</summary>
    /// <param name="key">The element and attribute, for example <c>outerShdw@algn</c>.</param>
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

    /// <summary>Tells whether the file wrote an optional attribute.</summary>
    /// <param name="key">The element and attribute, for example <c>outerShdw@sx</c>.</param>
    /// <returns><see langword="true"/> when the attribute was in the file.</returns>
    public bool IsDeclared(string key)
    {
        return Contains(DeclaredAttributes, key);
    }

    /// <summary>Tells whether an effect had no color child in the file.</summary>
    /// <param name="element">The local name of the effect, for example <c>glow</c>.</param>
    /// <returns><see langword="true"/> when the effect had no color.</returns>
    public bool IsColorAbsent(string element)
    {
        return Contains(AbsentColors, element);
    }

    private static bool Contains(ImmutableArray<string> items, string key)
    {
        foreach (string item in items)
        {
            if (string.Equals(item, key, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Collects the details while an effect list is read.</summary>
    internal sealed class Builder
    {
        /// <summary>Gets the part that is read, or <see langword="null"/> when the caller has none.</summary>
        public IBlipReadHost? Host { get; init; }

        private ImmutableArray<FillAttributeToken>.Builder? _tokens;
        private ImmutableArray<string>.Builder? _declared;
        private ImmutableArray<string>.Builder? _absentColors;
        private ImmutableArray<FillPreservedElement>.Builder? _preserved;

        /// <summary>Gets or sets the details of the fill of <c>a:fillOverlay</c>.</summary>
        public FillReadDetails? OverlayFill { get; set; }

        /// <summary>Records a token that is not a value of its type.</summary>
        /// <param name="key">The element and attribute.</param>
        /// <param name="token">The token as written.</param>
        public void AddUnknownToken(string key, string token)
        {
            (_tokens ??= ImmutableArray.CreateBuilder<FillAttributeToken>()).Add(new FillAttributeToken(key, token));
        }

        /// <summary>Records that the file wrote an optional attribute.</summary>
        /// <param name="key">The element and attribute.</param>
        public void AddDeclared(string key)
        {
            (_declared ??= ImmutableArray.CreateBuilder<string>()).Add(key);
        }

        /// <summary>Records that an effect had no color child.</summary>
        /// <param name="element">The local name of the effect.</param>
        public void AddAbsentColor(string element)
        {
            (_absentColors ??= ImmutableArray.CreateBuilder<string>()).Add(element);
        }

        /// <summary>Records an element that no record maps.</summary>
        /// <param name="parent">Where the element goes back (see <see cref="EffectListReadDetails"/>).</param>
        /// <param name="xml">The element as raw XML.</param>
        public void Preserve(string parent, string xml)
        {
            (_preserved ??= ImmutableArray.CreateBuilder<FillPreservedElement>()).Add(new FillPreservedElement(parent, xml));
        }

        /// <summary>Gives the details collected so far.</summary>
        /// <returns><see cref="Empty"/> when nothing was collected.</returns>
        public EffectListReadDetails Build()
        {
            FillReadDetails? overlay = OverlayFill is { IsEmpty: false } fill ? fill : null;
            if (_tokens is null && _declared is null && _absentColors is null && _preserved is null && overlay is null)
            {
                return Empty;
            }

            return new EffectListReadDetails(
                _tokens?.ToImmutable() ?? [],
                _declared?.ToImmutable() ?? [],
                _absentColors?.ToImmutable() ?? [],
                KeptElements.Capture(_preserved, Host),
                overlay);
        }
    }
}

/// <summary>
/// Reads the effect list of DrawingML (<c>a:effectLst</c>, the list form of <c>EG_EffectProperties</c>) into an <see cref="EffectList"/> (spec 10 section 5.7, SR-FMT-060 to
/// SR-FMT-069). One reader serves every container that holds effect properties (<c>p:spPr</c>, <c>p:grpSpPr</c>, <c>p:bgPr</c>, <c>a:tcPr</c>, <c>a:rPr</c>, the theme
/// effect styles, <c>c:spPr</c>): the container's reader calls <see cref="IsEffectList"/> on its children and <see cref="Read"/> on the one that is the list. The graph form,
/// <c>a:effectDag</c>, is mapped by <see cref="EffectDagMapping"/>, which reads the same eight effects inside a container with <see cref="ReadListEffect"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Position.</b> <see cref="Read"/> is called with the reader on the start tag of <c>a:effectLst</c> and returns with the reader on its end tag, or on its start tag when the
/// element is empty, as <see cref="FillReader"/> does.
/// </para>
/// <para>
/// <b>Order.</b> The eight effects are read in any order (SR-FMT-061); the record has no order of its own and the writer puts them back in schema order. The first occurrence
/// of an effect is mapped; a second occurrence, which the schema does not allow, is kept as raw XML and written right behind the first.
/// </para>
/// <para>
/// <b>Mapping.</b> <c>a:blur</c> maps <c>rad</c> (0) and <c>grow</c> (true); <c>a:fillOverlay</c> maps <c>blend</c> and its fill through <see cref="FillReader"/>;
/// <c>a:glow</c> maps <c>rad</c> (0); <c>a:innerShdw</c> maps <c>blurRad</c>, <c>dist</c> and <c>dir</c> (0); <c>a:outerShdw</c> maps those and <c>sx</c>, <c>sy</c>
/// (100,000), <c>kx</c>, <c>ky</c> (0), <c>algn</c> (<c>b</c>) and <c>rotWithShape</c> (true); <c>a:prstShdw</c> maps <c>prst</c>, <c>dist</c> and <c>dir</c> (0);
/// <c>a:reflection</c> maps its 14 attributes with the defaults of SR-FMT-068; <c>a:softEdge</c> maps <c>rad</c>. Defaults are in parentheses. Radii and distances are
/// <c>ST_PositiveCoordinate</c>, directions <c>ST_PositiveFixedAngle</c>, skews <c>ST_FixedAngle</c>, scales <c>ST_Percentage</c> and the opacities and positions of the
/// reflection <c>ST_PositiveFixedPercentage</c>; a value outside its type is clamped by the value reader with PS0411 and a value that is not one reads as the default. The
/// color children are read with <see cref="DrawingColorReader"/>.
/// </para>
/// <para>
/// <b>Faults.</b> A missing required attribute (<c>fillOverlay@blend</c>, <c>prstShdw@prst</c>, <c>softEdge@rad</c>) is reported with PS0410 and reads as
/// <see cref="BlendMode.Over"/>, <see cref="PresetShadowKind.Unknown"/> without a token, and 0. A token outside its simple type (<c>blend</c>, <c>algn</c>, <c>prst</c>) is
/// reported with PS1002, reads as <see cref="BlendMode.Over"/>, <see cref="RectAlignment.Bottom"/> or <see cref="PresetShadowKind.Unknown"/>, and the token is kept (in
/// <see cref="PresetShadow.RawToken"/> or in <see cref="EffectListReadDetails.UnknownTokens"/>). A <c>a:fillOverlay</c> without a fill, which the schema requires, reads as
/// <see cref="Fill.None"/> with PS0410, and so does one whose <c>a:solidFill</c> has no color.
/// </para>
/// <para>
/// <b>Absent colors.</b> The records of the glow and the shadows need a color, while the content model of these elements lets the color choice be left out. An effect without
/// a color child reads as <see cref="ImpliedColor"/> (black, the color that renderers use for an uncolored shadow) without a diagnostic, and
/// <see cref="EffectListReadDetails.AbsentColors"/> records it, so that the writer leaves the color out again while the record still holds black.
/// </para>
/// <para>
/// <b>What is kept beside the records.</b> Elements inside an effect that its content model does not have, every color choice after the first (PS0406), elements of
/// <c>a:fillOverlay</c> after its fill and elements of the list that are not effects are kept as raw XML in <see cref="EffectListReadDetails.PreservedElements"/>
/// (SR-FMT-111). Attributes outside the schema are not read. Content in an ignorable namespace is left out of the processed view and goes to the preservation sink of the
/// part, which belongs to the owner of the list.
/// </para>
/// </remarks>
internal static class EffectListReader
{
    internal const string EffectListName = "effectLst";
    internal const string BlurName = "blur";
    internal const string FillOverlayName = "fillOverlay";
    internal const string GlowName = "glow";
    internal const string InnerShadowName = "innerShdw";
    internal const string OuterShadowName = "outerShdw";
    internal const string PresetShadowName = "prstShdw";
    internal const string ReflectionName = "reflection";
    internal const string SoftEdgeName = "softEdge";

    // PS0410 is owned by chapter 04 and is not among the generated descriptors of this assembly; the value reader declares it the same way.
    private static readonly DiagnosticDescriptor s_missingValue = new(
        DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
        "InvalidValue",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("A value could not be parsed for its type, or a required value is missing; the default is used."),
        "ps0410");

    /// <summary>Gets the color that an effect without a color child reads as: sRGB black.</summary>
    internal static ColorSpec ImpliedColor { get; } = ColorSpec.FromSrgb(0, 0, 0);

    /// <summary>Tells whether the reader is on <c>a:effectLst</c>.</summary>
    /// <param name="reader">The reader.</param>
    /// <returns><see langword="true"/> when the current node is the element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public static bool IsEffectList(PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.NodeType == XmlNodeType.Element && TextReadSupport.IsDrawingMl(reader, EffectListName);
    }

    /// <summary>Tells whether the reader is on one of the two elements of <c>EG_EffectProperties</c>, <c>a:effectLst</c> or <c>a:effectDag</c>.</summary>
    /// <param name="reader">The reader.</param>
    /// <returns><see langword="true"/> when the current node is one of them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public static bool IsEffectProperties(PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.NodeType == XmlNodeType.Element
            && TextReadSupport.IsDrawingMl(reader)
            && reader.LocalName is EffectListName or EffectDagMapping.EffectDagName;
    }

    /// <summary>Tells whether the reader is on one of the eight effects of <c>a:effectLst</c>.</summary>
    /// <param name="reader">The reader.</param>
    /// <returns><see langword="true"/> when the current node is an element that <see cref="ReadListEffect"/> reads.</returns>
    internal static bool IsListEffect(PptxPartReader reader)
    {
        return reader.NodeType == XmlNodeType.Element
            && TextReadSupport.IsDrawingMl(reader)
            && reader.LocalName is BlurName or FillOverlayName or GlowName or InnerShadowName or OuterShadowName or PresetShadowName or ReflectionName or SoftEdgeName;
    }

    /// <summary>Reads one effect element outside a list, a child of an effect container (SR-FMT-070), as <see cref="Read"/> reads it inside one.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on an element for which <see cref="IsListEffect"/> holds. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
    /// <param name="blipHost">The part that holds the element.</param>
    /// <returns>A list that declares the effect and nothing else. What the records cannot hold is dropped: the caller keeps the text of the container.</returns>
    internal static EffectList ReadListEffect(PptxReadContext context, PptxPartReader reader, IBlipReadHost blipHost)
    {
        var values = new PptxValueReader(context, reader);
        var details = new EffectListReadDetails.Builder();
        return reader.LocalName switch
        {
            BlurName => new EffectList(Blur: ReadBlur(reader, values, details)),
            FillOverlayName => new EffectList(FillOverlay: ReadFillOverlay(context, reader, blipHost, details)),
            GlowName => new EffectList(Glow: ReadGlow(reader, values, details)),
            InnerShadowName => new EffectList(InnerShadow: ReadInnerShadow(reader, values, details)),
            OuterShadowName => new EffectList(OuterShadow: ReadOuterShadow(context, reader, values, details)),
            PresetShadowName => new EffectList(PresetShadow: ReadPresetShadow(context, reader, values, details)),
            ReflectionName => new EffectList(Reflection: ReadReflection(context, reader, values, details)),
            _ => new EffectList(SoftEdge: ReadSoftEdge(reader, values, details)),
        };
    }

    /// <summary>Reads the <c>a:effectLst</c> element that the reader is on (SR-FMT-060, SR-FMT-061).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of <c>a:effectLst</c>. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
    /// <param name="blipHost">The part that holds the element, for the image relationships of a picture fill in <c>a:fillOverlay</c>.</param>
    /// <returns>The list and what its records cannot hold.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="reader"/> or <paramref name="blipHost"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of <c>a:effectLst</c>.</exception>
    public static EffectListReadResult Read(PptxReadContext context, PptxPartReader reader, IBlipReadHost blipHost)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(blipHost);
        _ = reader.MoveToElement();
        if (!IsEffectList(reader))
        {
            throw new ArgumentException("The reader must be on the start tag of a:effectLst.", nameof(reader));
        }

        var details = new EffectListReadDetails.Builder { Host = blipHost };
        if (reader.IsEmptyElement)
        {
            return new EffectListReadResult(EffectList.Empty, details.Build());
        }

        var values = new PptxValueReader(context, reader);
        Blur? blur = null;
        FillOverlay? overlay = null;
        Glow? glow = null;
        InnerShadow? inner = null;
        OuterShadow? outer = null;
        PresetShadow? preset = null;
        Reflection? reflection = null;
        SoftEdge? softEdge = null;
        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            if (!TextReadSupport.IsDrawingMl(reader))
            {
                Preserve(reader, details, EffectListName);
                continue;
            }

            switch (reader.LocalName)
            {
                case BlurName when blur is null:
                    blur = ReadBlur(reader, values, details);
                    break;
                case FillOverlayName when overlay is null:
                    overlay = ReadFillOverlay(context, reader, blipHost, details);
                    break;
                case GlowName when glow is null:
                    glow = ReadGlow(reader, values, details);
                    break;
                case InnerShadowName when inner is null:
                    inner = ReadInnerShadow(reader, values, details);
                    break;
                case OuterShadowName when outer is null:
                    outer = ReadOuterShadow(context, reader, values, details);
                    break;
                case PresetShadowName when preset is null:
                    preset = ReadPresetShadow(context, reader, values, details);
                    break;
                case ReflectionName when reflection is null:
                    reflection = ReadReflection(context, reader, values, details);
                    break;
                case SoftEdgeName when softEdge is null:
                    softEdge = ReadSoftEdge(reader, values, details);
                    break;
                case BlurName or FillOverlayName or GlowName or InnerShadowName or OuterShadowName or PresetShadowName or ReflectionName or SoftEdgeName:
                    // A second occurrence of an effect: kept, and written right behind the first so that the list stays in schema order (SR-FMT-113).
                    Preserve(reader, details, EffectListReadDetails.AfterPrefix + reader.LocalName);
                    break;
                default:
                    Preserve(reader, details, EffectListName);
                    break;
            }
        }

        var list = new EffectList(blur, overlay, glow, inner, outer, preset, reflection, softEdge);
        return new EffectListReadResult(list.IsEmpty ? EffectList.Empty : list, details.Build());
    }

    // ---- token tables shared with the writer --------------------------------------------------------------------------------------------

    /// <summary>Maps a <c>ST_BlendMode</c> token of the fill overlay.</summary>
    /// <param name="token">The token.</param>
    /// <param name="mode">The mode, or <see cref="BlendMode.Over"/> when the token is not in the type.</param>
    /// <returns><see langword="true"/> when the token is one of the five of the type.</returns>
    internal static bool TryParseBlendMode(string token, out BlendMode mode)
    {
        (bool known, mode) = token switch
        {
            "over" => (true, BlendMode.Over),
            "mult" => (true, BlendMode.Multiply),
            "screen" => (true, BlendMode.Screen),
            "darken" => (true, BlendMode.Darken),
            "lighten" => (true, BlendMode.Lighten),
            _ => (false, BlendMode.Over),
        };
        return known;
    }

    /// <summary>Maps a <c>ST_RectAlignment</c> token.</summary>
    /// <param name="token">The token.</param>
    /// <param name="alignment">The alignment, or <see cref="RectAlignment.Bottom"/> when the token is not in the type.</param>
    /// <returns><see langword="true"/> when the token is one of the nine of the type.</returns>
    internal static bool TryParseRectAlignment(string token, out RectAlignment alignment)
    {
        (bool known, alignment) = token switch
        {
            "tl" => (true, RectAlignment.TopLeft),
            "t" => (true, RectAlignment.Top),
            "tr" => (true, RectAlignment.TopRight),
            "l" => (true, RectAlignment.Left),
            "ctr" => (true, RectAlignment.Center),
            "r" => (true, RectAlignment.Right),
            "bl" => (true, RectAlignment.BottomLeft),
            "b" => (true, RectAlignment.Bottom),
            "br" => (true, RectAlignment.BottomRight),
            _ => (false, RectAlignment.Bottom),
        };
        return known;
    }

    // ---- the effects -------------------------------------------------------------------------------------------------------------------

    // CT_BlurEffect: rad (ST_PositiveCoordinate, 0), grow (true); no children (SR-FMT-062).
    private static Blur ReadBlur(PptxPartReader reader, PptxValueReader values, EffectListReadDetails.Builder details)
    {
        Length radius = ReadCoordinate(reader, values, details, "rad");
        bool grow = ReadBoolean(reader, values, details, "grow", defaultValue: true);
        PreserveChildren(reader, details);
        return new Blur(radius, grow);
    }

    // CT_FillOverlayEffect: blend (required); the fill choice (SR-FMT-063).
    private static FillOverlay ReadFillOverlay(
        PptxReadContext context,
        PptxPartReader reader,
        IBlipReadHost blipHost,
        EffectListReadDetails.Builder details)
    {
        DiagnosticLocation location = reader.CurrentLocation();
        BlendMode blend = BlendMode.Over;
        if (reader.GetAttribute("blend") is not { Length: > 0 } token)
        {
            context.Scope.Diagnostics.Report(s_missingValue, reader.CurrentLocation("blend"), default, "fillOverlay@blend");
        }
        else if (!TryParseBlendMode(token, out blend))
        {
            FillReader.ReportUnknownToken(context, reader, "blend");
            details.AddUnknownToken("fillOverlay@blend", token);
        }

        Fill? fill = null;
        bool hasFill = false;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (FillReader.NextChild(reader, depth))
            {
                if (!hasFill && FillReader.IsFillChoice(reader))
                {
                    hasFill = true;
                    FillReadResult result = FillReader.Read(context, reader, blipHost);
                    fill = result.Fill;
                    details.OverlayFill = result.Details;
                }
                else
                {
                    Preserve(reader, details, FillOverlayName);
                }
            }
        }

        if (!hasFill)
        {
            // CT_FillOverlayEffect requires the fill; a FillOverlay needs one, so the overlay reads as no fill.
            context.Scope.Diagnostics.Report(s_missingValue, location, default, "fillOverlay:fill");
        }

        // An a:solidFill without a color reads as no fill record (FillReader reports PS0410); the overlay still needs one.
        return new FillOverlay(fill ?? Fill.None, blend);
    }

    // CT_GlowEffect: rad (ST_PositiveCoordinate, 0); the color (SR-FMT-064).
    private static Glow ReadGlow(PptxPartReader reader, PptxValueReader values, EffectListReadDetails.Builder details)
    {
        Length radius = ReadCoordinate(reader, values, details, "rad");
        ColorSpec color = ReadColor(reader, values, details);
        return new Glow(color, radius);
    }

    // CT_InnerShadowEffect: blurRad, dist (ST_PositiveCoordinate, 0), dir (ST_PositiveFixedAngle, 0); the color (SR-FMT-065).
    private static InnerShadow ReadInnerShadow(PptxPartReader reader, PptxValueReader values, EffectListReadDetails.Builder details)
    {
        Length blurRadius = ReadCoordinate(reader, values, details, "blurRad");
        Length distance = ReadCoordinate(reader, values, details, "dist");
        Angle direction = ReadAngle(reader, values, details, "dir", AngleType.PositiveFixedAngle, Angle.Zero);
        ColorSpec color = ReadColor(reader, values, details);
        return new InnerShadow(color, blurRadius, distance, direction);
    }

    // CT_OuterShadowEffect: blurRad, dist, dir, sx, sy, kx, ky, algn, rotWithShape; the color (SR-FMT-066).
    private static OuterShadow ReadOuterShadow(PptxReadContext context, PptxPartReader reader, PptxValueReader values, EffectListReadDetails.Builder details)
    {
        Length blurRadius = ReadCoordinate(reader, values, details, "blurRad");
        Length distance = ReadCoordinate(reader, values, details, "dist");
        Angle direction = ReadAngle(reader, values, details, "dir", AngleType.PositiveFixedAngle, Angle.Zero);
        Ratio scaleX = ReadPercentage(reader, values, details, "sx", PercentageType.Percentage, Ratio.One);
        Ratio scaleY = ReadPercentage(reader, values, details, "sy", PercentageType.Percentage, Ratio.One);
        Angle skewX = ReadAngle(reader, values, details, "kx", AngleType.FixedAngle, Angle.Zero);
        Angle skewY = ReadAngle(reader, values, details, "ky", AngleType.FixedAngle, Angle.Zero);
        RectAlignment alignment = ReadAlignment(context, reader, details);
        bool rotate = ReadBoolean(reader, values, details, "rotWithShape", defaultValue: true);
        ColorSpec color = ReadColor(reader, values, details);
        return new OuterShadow(color, blurRadius, distance, direction, scaleX, scaleY, skewX, skewY, alignment, rotate);
    }

    // CT_PresetShadowEffect: prst (required), dist (ST_PositiveCoordinate, 0), dir (ST_PositiveFixedAngle, 0); the color (SR-FMT-067).
    private static PresetShadow ReadPresetShadow(PptxReadContext context, PptxPartReader reader, PptxValueReader values, EffectListReadDetails.Builder details)
    {
        PresetShadowKind kind = PresetShadowKind.Unknown;
        string? rawToken = null;
        if (reader.GetAttribute("prst") is not { Length: > 0 } token)
        {
            context.Scope.Diagnostics.Report(s_missingValue, reader.CurrentLocation("prst"), default, "prstShdw@prst");
        }
        else
        {
            kind = PresetShadowKindTokens.GetKind(token.AsSpan());
            if (kind == PresetShadowKind.Unknown)
            {
                rawToken = token;
                FillReader.ReportUnknownToken(context, reader, "prst");
            }
        }

        Length distance = ReadCoordinate(reader, values, details, "dist");
        Angle direction = ReadAngle(reader, values, details, "dir", AngleType.PositiveFixedAngle, Angle.Zero);
        ColorSpec color = ReadColor(reader, values, details);
        return new PresetShadow(kind, color, distance, direction, rawToken);
    }

    // CT_ReflectionEffect: the 14 attributes of SR-FMT-068; no children.
    private static Reflection ReadReflection(PptxReadContext context, PptxPartReader reader, PptxValueReader values, EffectListReadDetails.Builder details)
    {
        var reflection = new Reflection(
            BlurRadius: ReadCoordinate(reader, values, details, "blurRad"),
            StartOpacity: ReadPercentage(reader, values, details, "stA", PercentageType.PositiveFixedPercentage, Ratio.One),
            StartPosition: ReadPercentage(reader, values, details, "stPos", PercentageType.PositiveFixedPercentage, Ratio.Zero),
            EndOpacity: ReadPercentage(reader, values, details, "endA", PercentageType.PositiveFixedPercentage, Ratio.Zero),
            EndPosition: ReadPercentage(reader, values, details, "endPos", PercentageType.PositiveFixedPercentage, Ratio.One),
            Distance: ReadCoordinate(reader, values, details, "dist"),
            Direction: ReadAngle(reader, values, details, "dir", AngleType.PositiveFixedAngle, Angle.Zero),
            FadeDirection: ReadAngle(reader, values, details, "fadeDir", AngleType.PositiveFixedAngle, Angle.Quarter),
            ScaleX: ReadPercentage(reader, values, details, "sx", PercentageType.Percentage, Ratio.One),
            ScaleY: ReadPercentage(reader, values, details, "sy", PercentageType.Percentage, Ratio.One),
            SkewX: ReadAngle(reader, values, details, "kx", AngleType.FixedAngle, Angle.Zero),
            SkewY: ReadAngle(reader, values, details, "ky", AngleType.FixedAngle, Angle.Zero),
            Alignment: ReadAlignment(context, reader, details),
            RotateWithShape: ReadBoolean(reader, values, details, "rotWithShape", defaultValue: true));
        PreserveChildren(reader, details);
        return reflection;
    }

    // CT_SoftEdgesEffect: rad (ST_PositiveCoordinate, required); no children (SR-FMT-069).
    private static SoftEdge ReadSoftEdge(PptxPartReader reader, PptxValueReader values, EffectListReadDetails.Builder details)
    {
        _ = values.TryReadCoordinate("rad", CoordinateType.PositiveCoordinate, out Length radius, required: true);
        PreserveChildren(reader, details);
        return new SoftEdge(radius);
    }

    // ---- attributes and children ------------------------------------------------------------------------------------------------------

    private static string Key(PptxPartReader reader, string attribute)
    {
        return string.Concat(reader.LocalName, "@", attribute);
    }

    // An optional ST_PositiveCoordinate attribute with the default 0; a written one is recorded.
    private static Length ReadCoordinate(PptxPartReader reader, PptxValueReader values, EffectListReadDetails.Builder details, string attribute)
    {
        if (reader.GetAttribute(attribute) is null)
        {
            return Length.Zero;
        }

        details.AddDeclared(Key(reader, attribute));
        return values.TryReadCoordinate(attribute, CoordinateType.PositiveCoordinate, out Length value) ? value : Length.Zero;
    }

    private static Angle ReadAngle(PptxPartReader reader, PptxValueReader values, EffectListReadDetails.Builder details, string attribute, AngleType type, Angle defaultValue)
    {
        if (reader.GetAttribute(attribute) is null)
        {
            return defaultValue;
        }

        details.AddDeclared(Key(reader, attribute));
        return values.TryReadAngle(attribute, type, out Angle value) ? value : defaultValue;
    }

    private static Ratio ReadPercentage(
        PptxPartReader reader,
        PptxValueReader values,
        EffectListReadDetails.Builder details,
        string attribute,
        PercentageType type,
        Ratio defaultValue)
    {
        if (reader.GetAttribute(attribute) is null)
        {
            return defaultValue;
        }

        details.AddDeclared(Key(reader, attribute));
        return values.TryReadPercentage(attribute, type, out Ratio value) ? value : defaultValue;
    }

    private static bool ReadBoolean(PptxPartReader reader, PptxValueReader values, EffectListReadDetails.Builder details, string attribute, bool defaultValue)
    {
        if (reader.GetAttribute(attribute) is null)
        {
            return defaultValue;
        }

        details.AddDeclared(Key(reader, attribute));
        return values.TryReadBoolean(attribute, out bool value) ? value : defaultValue;
    }

    // ST_RectAlignment with the default b: a token outside the type is b with PS1002, and kept.
    private static RectAlignment ReadAlignment(PptxReadContext context, PptxPartReader reader, EffectListReadDetails.Builder details)
    {
        string? token = reader.GetAttribute("algn");
        if (token is null)
        {
            return RectAlignment.Bottom;
        }

        string key = Key(reader, "algn");
        details.AddDeclared(key);
        if (TryParseRectAlignment(token, out RectAlignment alignment))
        {
            return alignment;
        }

        FillReader.ReportUnknownToken(context, reader, "algn");
        details.AddUnknownToken(key, token);
        return RectAlignment.Bottom;
    }

    // The color choice of a glow or shadow; the reader ends at the end of the effect. No color reads as ImpliedColor, recorded.
    private static ColorSpec ReadColor(PptxPartReader reader, PptxValueReader values, EffectListReadDetails.Builder details)
    {
        string element = reader.LocalName;
        ColorSpec? color = DrawingColorReader.ReadChoice(reader, values, new ExtraChoiceCollector(details, element));
        if (color is null)
        {
            details.AddAbsentColor(element);
            return ImpliedColor;
        }

        return color;
    }

    private static void Preserve(PptxPartReader reader, EffectListReadDetails.Builder details, string parent)
    {
        details.Preserve(parent, reader.ReadRawElement(out _));
    }

    // Keeps every child of the effect that the reader is on, which the schema leaves empty, and returns at its end.
    private static void PreserveChildren(PptxPartReader reader, EffectListReadDetails.Builder details)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        string parent = reader.LocalName;
        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            Preserve(reader, details, parent);
        }
    }

    // The sink of the color reader for the choices after the first (PS0406): they are kept with the name of the effect that holds them.
    private sealed class ExtraChoiceCollector : IMcePreservationSink
    {
        private readonly EffectListReadDetails.Builder _details;
        private readonly string _parent;

        public ExtraChoiceCollector(EffectListReadDetails.Builder details, string parent)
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
