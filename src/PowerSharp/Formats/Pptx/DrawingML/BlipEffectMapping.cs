// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>An effect child of <c>a:blip</c> or another child that no member maps, kept as the raw XML of the file where it stood among the image effects (SR-FMT-032, SR-FMT-111).</summary>
/// <param name="EffectsBefore">How many image effects of the chain preceded the element in the file; the writer puts it in front of the effect at that index of the model chain, or after the last one.</param>
/// <param name="Xml">The element as raw XML.</param>
internal readonly record struct BlipPreservedChild(int EffectsBefore, string Xml);

/// <summary>
/// What an image effect of a blip holds that its record cannot: the elements inside the effect that no member maps, the raw <c>a:cont</c> of an alpha-modulate effect until the
/// effect DAG mapping of T10.03.03 reads it, the details of the fill of a fill-overlay effect and the blend token that is not in its type. The record is the one in
/// <see cref="Blip.Effects"/>: the writer finds its details by reference, so they follow the effect when the chain is reordered and are dropped with an effect that is replaced.
/// </summary>
internal sealed class BlipEffectDetails
{
    /// <summary>Initializes the details of one effect.</summary>
    /// <param name="effect">The effect record, as the reader created it.</param>
    /// <param name="preserved">The elements that no member maps, with the local name of the element that held each.</param>
    /// <param name="containerXml">The <c>a:cont</c> element of an alpha-modulate effect as raw XML, or <see langword="null"/>.</param>
    /// <param name="fillDetails">The details of the fill of a fill-overlay effect, or <see langword="null"/>.</param>
    /// <param name="blendToken">The <c>blend</c> token of a fill-overlay effect that is not in its type, or <see langword="null"/>.</param>
    public BlipEffectDetails(ImageEffect effect, ImmutableArray<FillPreservedElement> preserved, string? containerXml, FillReadDetails? fillDetails, string? blendToken)
    {
        Effect = effect;
        Preserved = preserved.IsDefault ? [] : preserved;
        ContainerXml = containerXml;
        FillDetails = fillDetails;
        BlendToken = blendToken;
    }

    /// <summary>Gets the effect record that the details belong to.</summary>
    public ImageEffect Effect { get; }

    /// <summary>Gets the elements that no member maps, in document order, with the local name of the element that held each (<c>clrFrom</c>, <c>duotone</c> and so on).</summary>
    public ImmutableArray<FillPreservedElement> Preserved { get; }

    /// <summary>Gets the <c>a:cont</c> of an <see cref="AlphaModulateEffect"/> as raw XML, which the writer gives back while the effect is the one that was read.</summary>
    public string? ContainerXml { get; }

    /// <summary>Gets what the fill of a <see cref="FillOverlayImageEffect"/> cannot hold, or <see langword="null"/>.</summary>
    public FillReadDetails? FillDetails { get; }

    /// <summary>Gets the <c>blend</c> token of a <see cref="FillOverlayImageEffect"/> that is not a value of <c>ST_BlendMode</c>, which the record holds as <see cref="BlendMode.Over"/>.</summary>
    public string? BlendToken { get; }
}

/// <summary>
/// Maps the image effects of <c>a:blip</c> to the records of <see cref="Blip.Effects"/> and back (spec 10 section 5.8, SR-FMT-032, SR-FMT-080 to SR-FMT-089). <see cref="BlipReader"/>
/// calls <see cref="IsEffect"/> on each child of <c>a:blip</c> and <see cref="Read"/> on the effects; <see cref="BlipWriter"/> calls <see cref="WriteEffects"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> The 17 effect elements of <c>CT_Blip</c> map in document order, wherever they stand among the other children: <c>a:alphaBiLevel@thresh</c> and
/// <c>a:biLevel@thresh</c> (<c>ST_PositiveFixedPercentage</c>, required), <c>a:alphaCeiling</c>, <c>a:alphaFloor</c> and <c>a:grayscl</c>, <c>a:alphaInv</c> with its optional color,
/// <c>a:alphaMod</c> with its <c>a:cont</c>, <c>a:alphaModFix@amt</c> (<c>ST_PositivePercentage</c>, default 100,000), <c>a:alphaRepl@a</c>, <c>a:blur</c> (<c>rad</c>, default 0;
/// <c>grow</c>, default true), <c>a:clrChange</c> (<c>useA</c>, default true; <c>a:clrFrom</c>, <c>a:clrTo</c>), <c>a:clrRepl</c>, <c>a:duotone</c> (two colors), <c>a:fillOverlay</c>
/// (<c>blend</c>; the fill), <c>a:hsl</c>, <c>a:lum</c> and <c>a:tint</c> (attributes default 0). A value outside the range of its type is clamped and a missing or invalid one reads as
/// the schema default, both reported by the value reader; a missing required child color is read as a color without a value, and a missing <c>a:cont</c> as an empty container, with PS0410;
/// a missing fill of <c>a:fillOverlay</c> is <see cref="Fill.None"/>, with PS0410. A <c>blend</c> token that is not in <c>ST_BlendMode</c> reads as <see cref="BlendMode.Over"/> with PS1002 and
/// is kept in <see cref="BlipEffectDetails.BlendToken"/>.
/// </para>
/// <para>
/// <b>What stays beside the records.</b> An element inside an effect that the schema does not have, and every color after the one a color child allows (PS0406), is kept as raw XML in
/// <see cref="BlipEffectDetails.Preserved"/> and written at the end of the element that held it. The <c>a:cont</c> of <c>a:alphaMod</c> is mapped to the type and name of its
/// <see cref="EffectContainer"/>, and the element as a whole is kept as raw XML until the effect DAG mapping (T10.03.03) reads the children of the container. A child of <c>a:blip</c> that
/// is not an image effect is kept by <see cref="BlipReader"/> where it stood (<see cref="BlipPreservedChild"/>). More than <see cref="MaxImageEffectsPerBlip"/> effects are kept in the
/// same way, not mapped, with PS1011.
/// </para>
/// <para>
/// <b>Writing.</b> The effects are written in the order of the model chain (SR-FMT-089), each with the attributes of its element in schema order and the attributes that hold the schema
/// default left out; the required attributes are always written. An effect that was read carries its <see cref="BlipEffectDetails"/>.
/// </para>
/// </remarks>
internal static class BlipEffectMapping
{
    /// <summary>
    /// The most image effects of one blip that are mapped and applied (spec 10 section 8). The generated resource limits of chapter 05 have no member for it yet, so it is a constant
    /// until they have.
    /// </summary>
    internal const int MaxImageEffectsPerBlip = 64;

    private const string AlphaBiLevelName = "alphaBiLevel";
    private const string AlphaCeilingName = "alphaCeiling";
    private const string AlphaFloorName = "alphaFloor";
    private const string AlphaInverseName = "alphaInv";
    private const string AlphaModulateName = "alphaMod";
    private const string AlphaModulateFixedName = "alphaModFix";
    private const string AlphaReplaceName = "alphaRepl";
    private const string BiLevelName = "biLevel";
    private const string BlurName = "blur";
    private const string ColorChangeName = "clrChange";
    private const string ColorReplaceName = "clrRepl";
    private const string DuotoneName = "duotone";
    private const string FillOverlayName = "fillOverlay";
    private const string GrayscaleName = "grayscl";
    private const string HslName = "hsl";
    private const string LuminanceName = "lum";
    private const string TintName = "tint";
    private const string ContainerName = "cont";
    private const string ColorFromName = "clrFrom";
    private const string ColorToName = "clrTo";

    private static readonly PptxAttributeOrder s_thresholdOrder = new("thresh");
    private static readonly PptxAttributeOrder s_amountOrder = new("amt");
    private static readonly PptxAttributeOrder s_alphaOrder = new("a");
    private static readonly PptxAttributeOrder s_blurOrder = new("rad", "grow");
    private static readonly PptxAttributeOrder s_colorChangeOrder = new("useA");
    private static readonly PptxAttributeOrder s_blendOrder = new("blend");
    private static readonly PptxAttributeOrder s_hslOrder = new("hue", "sat", "lum");
    private static readonly PptxAttributeOrder s_luminanceOrder = new("bright", "contrast");
    private static readonly PptxAttributeOrder s_tintOrder = new("hue", "amt");
    private static readonly PptxAttributeOrder s_containerOrder = new("type", "name");

    // PS0410 and PS0406 are owned by chapter 04 and are not among the generated descriptors of this assembly; the readers of values and colors declare them the same way.
    private static readonly DiagnosticDescriptor s_missingValue = new(
        DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
        "InvalidValue",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("A value could not be parsed for its type, or a required value is missing; the default is used."),
        "ps0410");

    private static readonly DiagnosticDescriptor s_extraColorElement = new(
        DiagnosticCode.Parse("PS0406", CultureInfo.InvariantCulture),
        "ExtraColorElement",
        DiagnosticSeverity.Info,
        DiagnosticCategory.UnexpectedContent,
        CompositeFormatTemplate.Parse("More than one color choice where one is allowed; the first is used, the others preserved."),
        "ps0406");

    /// <summary>Tells whether the reader is on one of the 17 image-effect elements of <c>CT_Blip</c> in the DrawingML namespace.</summary>
    /// <param name="reader">The reader.</param>
    /// <returns><see langword="true"/> when the current node is an image-effect element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public static bool IsEffect(PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.NodeType == System.Xml.XmlNodeType.Element
            && string.Equals(reader.NamespaceURI, PptxNames.DrawingMl, StringComparison.Ordinal)
            && reader.LocalName is AlphaBiLevelName or AlphaCeilingName or AlphaFloorName or AlphaInverseName or AlphaModulateName or AlphaModulateFixedName
                or AlphaReplaceName or BiLevelName or BlurName or ColorChangeName or ColorReplaceName or DuotoneName or FillOverlayName or GrayscaleName
                or HslName or LuminanceName or TintName;
    }

    /// <summary>Reads the image-effect element that the reader is on (SR-FMT-080 to SR-FMT-088).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of an image effect. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
    /// <param name="values">The value reader of <paramref name="reader"/>.</param>
    /// <param name="host">The part that holds the element, for the image relationships of the fill of a fill-overlay effect.</param>
    /// <param name="details">What the effect record cannot hold, or <see langword="null"/> when it holds the element completely.</param>
    /// <returns>The effect.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on an image-effect element.</exception>
    public static ImageEffect Read(PptxReadContext context, PptxPartReader reader, PptxValueReader values, IBlipReadHost host, out BlipEffectDetails? details)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(host);
        if (!IsEffect(reader))
        {
            throw new ArgumentException("The reader must be on the start tag of an image-effect element of a:blip.", nameof(reader));
        }

        var scan = new EffectScan(context, reader, values, host);
        ImageEffect effect = scan.Read();
        details = scan.GetDetails(effect);
        return effect;
    }

    /// <summary>Registers on the root of the part the namespaces that <see cref="WriteEffects"/> uses: those of the fill of a fill-overlay effect.</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="effects">The image effects of the blip.</param>
    /// <param name="read">What the reader kept beside the blip, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="namespaces"/> or <paramref name="effects"/> is <see langword="null"/>.</exception>
    public static void RegisterNamespaces(NamespaceOrder namespaces, IReadOnlyList<ImageEffect> effects, BlipReadDetails? read)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        ArgumentNullException.ThrowIfNull(effects);
        foreach (ImageEffect effect in effects)
        {
            if (effect is FillOverlayImageEffect overlay)
            {
                FillWriter.RegisterNamespaces(namespaces, overlay.Fill, FindDetails(read, effect)?.FillDetails);
            }
        }
    }

    /// <summary>
    /// Writes the image effects of a blip in the order of the model chain (SR-FMT-089), with the elements that the reader kept among them in the place where they stood: in front of the
    /// effect at the index of the number of effects that preceded them, or after the last effect when the chain has become shorter.
    /// </summary>
    /// <param name="writer">The part writer, with <c>a:blip</c> open and its attributes written.</param>
    /// <param name="effects">The image effects of the blip.</param>
    /// <param name="read">What the reader kept beside the blip, or <see langword="null"/> for a blip that was not read.</param>
    /// <param name="host">The part that is written, for the image relationships of the fill of a fill-overlay effect.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>, except <paramref name="read"/>.</exception>
    public static void WriteEffects(PptxXmlWriter writer, IReadOnlyList<ImageEffect> effects, BlipReadDetails? read, IBlipWriteHost host, string prefix)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(effects);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(prefix);
        ImmutableArray<BlipPreservedChild> children = read?.Children ?? [];
        int next = 0;
        for (int i = 0; i < effects.Count; i++)
        {
            while (next < children.Length && children[next].EffectsBefore <= i)
            {
                writer.Writer.WriteRaw(children[next++].Xml);
            }

            WriteEffect(writer, effects[i], FindDetails(read, effects[i]), host, prefix);
        }

        while (next < children.Length)
        {
            writer.Writer.WriteRaw(children[next++].Xml);
        }
    }

    private static BlipEffectDetails? FindDetails(BlipReadDetails? read, ImageEffect effect)
    {
        if (read is null)
        {
            return null;
        }

        foreach (BlipEffectDetails details in read.EffectDetails)
        {
            if (ReferenceEquals(details.Effect, effect))
            {
                return details;
            }
        }

        return null;
    }

    // ---- writing -------------------------------------------------------------------------------------------------------------------------

    private static void WriteEffect(PptxXmlWriter writer, ImageEffect effect, BlipEffectDetails? details, IBlipWriteHost host, string prefix)
    {
        switch (effect)
        {
            case AlphaBiLevelEffect alphaBiLevel:
                writer.StartElement(prefix, AlphaBiLevelName, s_thresholdOrder);
                writer.WritePercentage("thresh", alphaBiLevel.Threshold, PercentageType.PositiveFixedPercentage);
                break;
            case AlphaCeilingEffect:
                writer.StartElement(prefix, AlphaCeilingName);
                break;
            case AlphaFloorEffect:
                writer.StartElement(prefix, AlphaFloorName);
                break;
            case AlphaInverseEffect alphaInverse:
                writer.StartElement(prefix, AlphaInverseName);
                if (alphaInverse.Color is { } inverseColor)
                {
                    DrawingColorWriter.WriteChoice(writer, inverseColor, prefix);
                }

                break;
            case AlphaModulateEffect alphaModulate:
                writer.StartElement(prefix, AlphaModulateName);
                WriteContainer(writer, alphaModulate.Container, details, prefix);
                break;
            case AlphaModulateFixedEffect alphaModulateFixed:
                writer.StartElement(prefix, AlphaModulateFixedName, s_amountOrder);
                writer.WritePercentage("amt", alphaModulateFixed.Amount, PercentageType.PositivePercentage, Ratio.One);
                break;
            case AlphaReplaceEffect alphaReplace:
                writer.StartElement(prefix, AlphaReplaceName, s_alphaOrder);
                writer.WritePercentage("a", alphaReplace.Alpha, PercentageType.PositiveFixedPercentage);
                break;
            case BiLevelEffect biLevel:
                writer.StartElement(prefix, BiLevelName, s_thresholdOrder);
                writer.WritePercentage("thresh", biLevel.Threshold, PercentageType.PositiveFixedPercentage);
                break;
            case BlurImageEffect blur:
                writer.StartElement(prefix, BlurName, s_blurOrder);
                writer.WriteCoordinate("rad", blur.Radius, CoordinateType.PositiveCoordinate, Length.Zero);
                writer.WriteBoolean("grow", blur.Grow, true);
                break;
            case ColorChangeEffect colorChange:
                writer.StartElement(prefix, ColorChangeName, s_colorChangeOrder);
                writer.WriteBoolean("useA", colorChange.UseAlpha, true);
                WriteColorHolder(writer, ColorFromName, colorChange.From, details, prefix);
                WriteColorHolder(writer, ColorToName, colorChange.To, details, prefix);
                break;
            case ColorReplaceEffect colorReplace:
                writer.StartElement(prefix, ColorReplaceName);
                DrawingColorWriter.WriteChoice(writer, colorReplace.Color, prefix);
                break;
            case DuotoneEffect duotone:
                writer.StartElement(prefix, DuotoneName);
                DrawingColorWriter.WriteChoice(writer, duotone.Color1, prefix);
                DrawingColorWriter.WriteChoice(writer, duotone.Color2, prefix);
                break;
            case FillOverlayImageEffect fillOverlay:
                writer.StartElement(prefix, FillOverlayName, s_blendOrder);
                writer.WriteAttribute("blend", GetBlendToken(fillOverlay.Blend, details));
                _ = FillWriter.Write(writer, fillOverlay.Fill, host, details?.FillDetails, prefix);
                break;
            case GrayscaleEffect:
                writer.StartElement(prefix, GrayscaleName);
                break;
            case HslEffect hsl:
                writer.StartElement(prefix, HslName, s_hslOrder);
                writer.WriteAngle("hue", hsl.Hue, AngleType.PositiveFixedAngle, Angle.Zero);
                writer.WritePercentage("sat", hsl.Saturation, PercentageType.FixedPercentage, Ratio.Zero);
                writer.WritePercentage("lum", hsl.Luminance, PercentageType.FixedPercentage, Ratio.Zero);
                break;
            case LuminanceEffect luminance:
                writer.StartElement(prefix, LuminanceName, s_luminanceOrder);
                writer.WritePercentage("bright", luminance.Brightness, PercentageType.FixedPercentage, Ratio.Zero);
                writer.WritePercentage("contrast", luminance.Contrast, PercentageType.FixedPercentage, Ratio.Zero);
                break;
            case TintEffect tint:
                writer.StartElement(prefix, TintName, s_tintOrder);
                writer.WriteAngle("hue", tint.Hue, AngleType.PositiveFixedAngle, Angle.Zero);
                writer.WritePercentage("amt", tint.Amount, PercentageType.FixedPercentage, Ratio.Zero);
                break;
            default:
                throw new ArgumentException("The image effect is not one of the 17 records of chapter 10.", nameof(effect));
        }

        WritePreserved(writer, details, GetElementName(effect));
        writer.EndElement();
    }

    private static string GetElementName(ImageEffect effect)
    {
        return effect switch
        {
            AlphaBiLevelEffect => AlphaBiLevelName,
            AlphaCeilingEffect => AlphaCeilingName,
            AlphaFloorEffect => AlphaFloorName,
            AlphaInverseEffect => AlphaInverseName,
            AlphaModulateEffect => AlphaModulateName,
            AlphaModulateFixedEffect => AlphaModulateFixedName,
            AlphaReplaceEffect => AlphaReplaceName,
            BiLevelEffect => BiLevelName,
            BlurImageEffect => BlurName,
            ColorChangeEffect => ColorChangeName,
            ColorReplaceEffect => ColorReplaceName,
            DuotoneEffect => DuotoneName,
            FillOverlayImageEffect => FillOverlayName,
            GrayscaleEffect => GrayscaleName,
            HslEffect => HslName,
            LuminanceEffect => LuminanceName,
            _ => TintName,
        };
    }

    private static void WriteColorHolder(PptxXmlWriter writer, string name, ColorSpec color, BlipEffectDetails? details, string prefix)
    {
        writer.StartElement(prefix, name);
        DrawingColorWriter.WriteChoice(writer, color, prefix);
        WritePreserved(writer, details, name);
        writer.EndElement();
    }

    // The a:cont of an alpha-modulate effect: the raw element of the file while the effect is the one that was read, otherwise the container of the model, whose children the
    // effect DAG mapping (T10.03.03) writes.
    private static void WriteContainer(PptxXmlWriter writer, EffectContainer container, BlipEffectDetails? details, string prefix)
    {
        if (details?.ContainerXml is { } raw)
        {
            writer.Writer.WriteRaw(raw);
            return;
        }

        writer.StartElement(prefix, ContainerName, s_containerOrder);
        writer.WriteAttribute("type", container.Type == EffectContainerType.Tree ? "tree" : "sib", "sib");
        if (container.Name is { } name)
        {
            writer.WriteAttribute("name", name);
        }

        writer.EndElement();
    }

    private static void WritePreserved(PptxXmlWriter writer, BlipEffectDetails? details, string parent)
    {
        if (details is null)
        {
            return;
        }

        foreach (FillPreservedElement element in details.Preserved)
        {
            if (string.Equals(element.Parent, parent, StringComparison.Ordinal))
            {
                writer.Writer.WriteRaw(element.Xml);
            }
        }
    }

    // ST_BlendMode; the token that the reader kept is written while the record still holds Over, which the reader read it as.
    private static string GetBlendToken(BlendMode blend, BlipEffectDetails? details)
    {
        if (blend == BlendMode.Over && details?.BlendToken is { } kept)
        {
            return kept;
        }

        return blend switch
        {
            BlendMode.Multiply => "mult",
            BlendMode.Screen => "screen",
            BlendMode.Darken => "darken",
            BlendMode.Lighten => "lighten",
            _ => "over",
        };
    }

    // ---- reading -------------------------------------------------------------------------------------------------------------------------

    // Reads one effect element: attributes first, then the children, as the position of the reader requires.
    private sealed class EffectScan
    {
        private readonly PptxReadContext _context;
        private readonly PptxPartReader _reader;
        private readonly PptxValueReader _values;
        private readonly IBlipReadHost _host;
        private List<FillPreservedElement>? _preserved;
        private string? _containerXml;
        private FillReadDetails? _fillDetails;
        private string? _blendToken;

        public EffectScan(PptxReadContext context, PptxPartReader reader, PptxValueReader values, IBlipReadHost host)
        {
            _context = context;
            _reader = reader;
            _values = values;
            _host = host;
        }

        public ImageEffect Read()
        {
            return _reader.LocalName switch
            {
                AlphaBiLevelName => new AlphaBiLevelEffect(ReadThreshold()),
                AlphaCeilingName => Empty(new AlphaCeilingEffect()),
                AlphaFloorName => Empty(new AlphaFloorEffect()),
                AlphaInverseName => ReadAlphaInverse(),
                AlphaModulateName => ReadAlphaModulate(),
                AlphaModulateFixedName => ReadAlphaModulateFixed(),
                AlphaReplaceName => new AlphaReplaceEffect(ReadRequiredPercentage("a")),
                BiLevelName => new BiLevelEffect(ReadThreshold()),
                BlurName => ReadBlur(),
                ColorChangeName => ReadColorChange(),
                ColorReplaceName => ReadColorReplace(),
                DuotoneName => ReadDuotone(),
                FillOverlayName => ReadFillOverlay(),
                GrayscaleName => Empty(new GrayscaleEffect()),
                HslName => ReadHsl(),
                LuminanceName => ReadLuminance(),
                _ => ReadTint(),
            };
        }

        public BlipEffectDetails? GetDetails(ImageEffect effect)
        {
            if (_preserved is null && _containerXml is null && _fillDetails is null && _blendToken is null)
            {
                return null;
            }

            // A fill without details adds nothing to keep.
            FillReadDetails? fillDetails = _fillDetails is { IsEmpty: false } ? _fillDetails : null;
            if (_preserved is null && _containerXml is null && fillDetails is null && _blendToken is null)
            {
                return null;
            }

            return new BlipEffectDetails(effect, _preserved is null ? [] : [.. _preserved], _containerXml, fillDetails, _blendToken);
        }

        // ---- attributes ----------------------------------------------------------------------------------------------------------------

        private Ratio ReadRequiredPercentage(string attribute)
        {
            Ratio value = _values.TryReadPercentage(attribute, PercentageType.PositiveFixedPercentage, out Ratio read, required: true) ? read : Ratio.Zero;
            KeepChildren();
            return value;
        }

        private Ratio ReadThreshold()
        {
            return ReadRequiredPercentage("thresh");
        }

        private Ratio ReadPercentage(string attribute, PercentageType type, Ratio fallback)
        {
            return _values.TryReadPercentage(attribute, type, out Ratio value) ? value : fallback;
        }

        private Angle ReadHue()
        {
            return _values.TryReadAngle("hue", AngleType.PositiveFixedAngle, out Angle value) ? value : Angle.Zero;
        }

        // ---- the effects -----------------------------------------------------------------------------------------------------------------

        private ImageEffect Empty(ImageEffect effect)
        {
            KeepChildren();
            return effect;
        }

        private AlphaInverseEffect ReadAlphaInverse()
        {
            ColorSpec? color = DrawingColorReader.ReadChoice(_reader, _values, new PreservedSink(this, AlphaInverseName));
            return new AlphaInverseEffect(color);
        }

        private AlphaModulateFixedEffect ReadAlphaModulateFixed()
        {
            Ratio amount = ReadPercentage("amt", PercentageType.PositivePercentage, Ratio.One);
            KeepChildren();
            return new AlphaModulateFixedEffect(amount);
        }

        private BlurImageEffect ReadBlur()
        {
            Length radius = _values.TryReadCoordinate("rad", CoordinateType.PositiveCoordinate, out Length read) ? read : Length.Zero;
            bool grow = !_values.TryReadBoolean("grow", out bool value) || value;
            KeepChildren();
            return new BlurImageEffect(radius, grow);
        }

        private HslEffect ReadHsl()
        {
            Angle hue = ReadHue();
            Ratio saturation = ReadPercentage("sat", PercentageType.FixedPercentage, Ratio.Zero);
            Ratio luminance = ReadPercentage("lum", PercentageType.FixedPercentage, Ratio.Zero);
            KeepChildren();
            return new HslEffect(hue, saturation, luminance);
        }

        private LuminanceEffect ReadLuminance()
        {
            Ratio brightness = ReadPercentage("bright", PercentageType.FixedPercentage, Ratio.Zero);
            Ratio contrast = ReadPercentage("contrast", PercentageType.FixedPercentage, Ratio.Zero);
            KeepChildren();
            return new LuminanceEffect(brightness, contrast);
        }

        private TintEffect ReadTint()
        {
            Angle hue = ReadHue();
            Ratio amount = ReadPercentage("amt", PercentageType.FixedPercentage, Ratio.Zero);
            KeepChildren();
            return new TintEffect(hue, amount);
        }

        private ColorReplaceEffect ReadColorReplace()
        {
            ColorSpec? color = DrawingColorReader.ReadChoice(_reader, _values, new PreservedSink(this, ColorReplaceName));
            return new ColorReplaceEffect(color ?? MissingColor(ColorReplaceName + ":color"));
        }

        private ColorChangeEffect ReadColorChange()
        {
            bool useAlpha = !_values.TryReadBoolean("useA", out bool value) || value;
            ColorSpec? from = null;
            ColorSpec? to = null;
            bool hasFrom = false;
            bool hasTo = false;
            if (!_reader.IsEmptyElement)
            {
                int depth = _reader.Depth;
                while (FillReader.NextChild(_reader, depth))
                {
                    if (!hasFrom && IsDrawingMl(ColorFromName))
                    {
                        hasFrom = true;
                        from = DrawingColorReader.ReadChoice(_reader, _values, new PreservedSink(this, ColorFromName));
                    }
                    else if (!hasTo && IsDrawingMl(ColorToName))
                    {
                        hasTo = true;
                        to = DrawingColorReader.ReadChoice(_reader, _values, new PreservedSink(this, ColorToName));
                    }
                    else
                    {
                        Preserve(ColorChangeName);
                    }
                }
            }

            return new ColorChangeEffect(from ?? MissingColor("clrChange:clrFrom"), to ?? MissingColor("clrChange:clrTo"), useAlpha);
        }

        // a:duotone: two color children; each further element goes to the preserved elements, a color with PS0406.
        private DuotoneEffect ReadDuotone()
        {
            ColorSpec? first = null;
            ColorSpec? second = null;
            if (!_reader.IsEmptyElement)
            {
                int depth = _reader.Depth;
                while (FillReader.NextChild(_reader, depth))
                {
                    if (second is null && DrawingColorReader.IsColorModel(_reader))
                    {
                        ColorSpec color = DrawingColorReader.ReadColorElement(_reader, _values);
                        if (first is null)
                        {
                            first = color;
                        }
                        else
                        {
                            second = color;
                        }

                        continue;
                    }

                    if (DrawingColorReader.IsColorModel(_reader))
                    {
                        _reader.Report(s_extraColorElement);
                    }

                    Preserve(DuotoneName);
                }
            }

            return new DuotoneEffect(first ?? MissingColor("duotone:color"), second ?? MissingColor("duotone:color"));
        }

        private AlphaModulateEffect ReadAlphaModulate()
        {
            EffectContainer? container = null;
            if (!_reader.IsEmptyElement)
            {
                int depth = _reader.Depth;
                while (FillReader.NextChild(_reader, depth))
                {
                    if (container is null && IsDrawingMl(ContainerName))
                    {
                        container = ReadContainer();
                    }
                    else
                    {
                        Preserve(AlphaModulateName);
                    }
                }
            }

            if (container is null)
            {
                _context.Scope.Diagnostics.Report(s_missingValue, _reader.CurrentLocation(), default, "alphaMod:cont");
                container = new EffectContainer();
            }

            return new AlphaModulateEffect(container);
        }

        // The type and name of a:cont go to the container; the element, with the children that the container model does not hold yet, is kept as raw XML.
        private EffectContainer ReadContainer()
        {
            EffectContainerType type = EffectContainerType.Sibling;
            if (_reader.GetAttribute("type") is { } token)
            {
                switch (token)
                {
                    case "sib":
                        break;
                    case "tree":
                        type = EffectContainerType.Tree;
                        break;
                    default:
                        FillReader.ReportUnknownToken(_context, _reader, "type");
                        break;
                }
            }

            string? name = _reader.GetAttribute("name");
            _containerXml = _reader.ReadRawElement(out _);
            return new EffectContainer(type, name);
        }

        private FillOverlayImageEffect ReadFillOverlay()
        {
            BlendMode blend = ReadBlend();
            Fill? fill = null;
            bool hasFill = false;
            if (!_reader.IsEmptyElement)
            {
                int depth = _reader.Depth;
                while (FillReader.NextChild(_reader, depth))
                {
                    if (!hasFill && FillReader.IsFillChoice(_reader))
                    {
                        hasFill = true;
                        FillReadResult result = FillReader.Read(_context, _reader, _host);
                        fill = result.Fill;
                        _fillDetails = result.Details;
                    }
                    else
                    {
                        Preserve(FillOverlayName);
                    }
                }
            }

            if (!hasFill)
            {
                _context.Scope.Diagnostics.Report(s_missingValue, _reader.CurrentLocation(), default, "fillOverlay:fill");
            }

            return new FillOverlayImageEffect(fill ?? Fill.None, blend);
        }

        // ST_BlendMode, required: a missing value is Over with PS0410, a token outside the type is Over with PS1002 and the token kept.
        private BlendMode ReadBlend()
        {
            if (!_values.TryReadString("blend", out string? token, required: true))
            {
                return BlendMode.Over;
            }

            BlendMode? blend = token switch
            {
                "over" => BlendMode.Over,
                "mult" => BlendMode.Multiply,
                "screen" => BlendMode.Screen,
                "darken" => BlendMode.Darken,
                "lighten" => BlendMode.Lighten,
                _ => null,
            };

            if (blend is { } known)
            {
                return known;
            }

            FillReader.ReportUnknownToken(_context, _reader, "blend");
            _blendToken = token;
            return BlendMode.Over;
        }

        // ---- helpers -------------------------------------------------------------------------------------------------------------------

        private bool IsDrawingMl(string localName)
        {
            return string.Equals(_reader.NamespaceURI, PptxNames.DrawingMl, StringComparison.Ordinal) && string.Equals(_reader.LocalName, localName, StringComparison.Ordinal);
        }

        // A color that the file left out where the schema requires one: a color without a value, as the reader of colors reads an a:srgbClr without val, with PS0410.
        private ColorSpec MissingColor(string what)
        {
            _context.Scope.Diagnostics.Report(s_missingValue, _reader.CurrentLocation(), default, what);
            return ColorSpec.FromUnknown(string.Empty);
        }

        // Keeps the child that the reader is on, which the schema does not have at this place, with the name of the element that holds it.
        private void Preserve(string parent)
        {
            (_preserved ??= []).Add(new FillPreservedElement(parent, _reader.ReadRawElement(out _)));
        }

        // Keeps every child of the element that the reader is on, which the schema leaves empty, and returns at its end.
        private void KeepChildren()
        {
            if (_reader.IsEmptyElement)
            {
                return;
            }

            string parent = _reader.LocalName;
            int depth = _reader.Depth;
            while (FillReader.NextChild(_reader, depth))
            {
                Preserve(parent);
            }
        }

        // The sink of the color reader for the choices after the first (PS0406): they are kept with the name of the element that holds them.
        private sealed class PreservedSink : IMcePreservationSink
        {
            private readonly EffectScan _scan;
            private readonly string _parent;

            public PreservedSink(EffectScan scan, string parent)
            {
                _scan = scan;
                _parent = parent;
            }

            public void OnIgnoredElement(string rawXml, int childIndex)
            {
                (_scan._preserved ??= []).Add(new FillPreservedElement(_parent, rawXml));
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
}
