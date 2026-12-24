// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;
using OdfLength = PowerSharp.Formats.Odf.Values.OdfLength;

namespace PowerSharp.Formats.Odf.Text;

/// <summary>
/// Maps the text properties of ODF styles (<c>style:text-properties</c>) to the run properties of the model (T23.08.04, FR-ODP-196, FR-ODP-197): the
/// <see cref="IOdfTextExtension.FormatRun"/> of an <see cref="OdfTextReader"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is declared.</b> A run declares what the style of its paragraph and the styles of its spans resolve to, where that differs from what the
/// model inherits (spec 23 section 6.2 step 4, <see cref="TextStyleEmitter"/>): the paragraph against <c>inherited</c> (the same resolution for the
/// placeholder of the layout or master, or <see cref="TextStyleEmitter.ModelDefaultLayers"/>), each span against what encloses it. The properties of
/// a group (the four of an underline, the two of a line-through, font variant and transform, language with script and country) map as a whole, from the
/// values the places resolve to, when any of them is declared.
/// </para>
/// <para>
/// <b>Mapping.</b> <c>style:font-name</c> and its Asian and complex variants resolve through the font-face declarations to <see cref="TextFont"/>s
/// (<c>fo:font-family</c> and its variants stand in when a style gives no face name); <c>fo:font-size</c> is a length or a percentage of the parent's size
/// (the style's parent, then the enclosing paragraph or span; 18 pt when nothing gives a size); <c>fo:font-weight</c> of 600 and above is bold;
/// <c>fo:font-style</c> italic and oblique are italic; the underline follows table 5.7 (<see cref="UnderlineMap"/>); a line-through is single or double
/// whatever its line style; <c>fo:font-variant</c> small-caps is small capitals and <c>fo:text-transform</c> uppercase all capitals;
/// <c>style:text-position</c> gives the baseline shift (<c>super</c> is 33 %, <c>sub</c> -33 %, a percentage as written; the second value, the size
/// of the shifted text, has no model counterpart); <c>fo:letter-spacing</c> is the character spacing (<c>normal</c> is 0);
/// <c>style:letter-kerning</c> true is a kerning threshold of 1 pt, which is every size the model allows, and false is 0 pt, kerning off;
/// <c>fo:language</c>, <c>fo:script</c> and <c>fo:country</c> make the BCP 47 tag (<c>none</c> is left out); <c>fo:background-color</c> is the highlight
/// (<c>transparent</c> declares none); <c>fo:color</c> with <c>loext:opacity</c> is the fill of the text, <c>style:use-window-font-color</c> the first text
/// color of the theme (<see cref="WindowFontColor"/> tells what that is on a dark fill), and <c>style:text-underline-color</c> the fill of the underline.
/// </para>
/// <para>
/// <b>Preserved only (PS2325).</b> <c>fo:text-shadow</c> other than <c>none</c> and <c>style:text-outline</c> true are not mapped yet and are reported, like
/// the properties of FR-ODP-197 (<c>fo:text-transform</c> lowercase and capitalize,
/// <c>style:font-relief</c>, <c>style:text-scale</c>, <c>style:text-rotation-angle</c>, <c>style:text-emphasize</c>, <c>style:text-combine</c>, Asian and
/// complex sizes, weights and styles that differ from the Latin ones); the style names stay as preserved data (FR-ODP-058), which is what the ODP
/// writer reuses. A value that the model has no exact counterpart of (a dotted line-through, a double dotted underline) is reported the same way.
/// </para>
/// <para>
/// <b>Cache.</b> What a paragraph style with its span styles maps to is worked out once per combination of names; applying it to a run sets the values.
/// A mapper belongs to one text body (its shape's text style and the formatting that it inherits) and one thread.
/// </para>
/// </remarks>
internal sealed class OdfTextPropertiesMapper : IOdfTextExtension
{
    private const OdfPropertyGroup TextGroup = OdfPropertyGroup.Text;
    private const long MaxSizeCentipoints = 400_000;
    private const long MinSizeCentipoints = 100;
    private const double DefaultSizePoints = 18;
    private const string None = "none";

    private static readonly OdfPropertySpec s_fontName = new(TextGroup, OdfNamespace.Style, "font-name");
    private static readonly OdfPropertySpec s_fontNameAsian = new(TextGroup, OdfNamespace.Style, "font-name-asian");
    private static readonly OdfPropertySpec s_fontNameComplex = new(TextGroup, OdfNamespace.Style, "font-name-complex");
    private static readonly OdfPropertySpec s_fontFamily = new(TextGroup, OdfNamespace.Fo, "font-family");
    private static readonly OdfPropertySpec s_fontFamilyAsian = new(TextGroup, OdfNamespace.Style, "font-family-asian");
    private static readonly OdfPropertySpec s_fontFamilyComplex = new(TextGroup, OdfNamespace.Style, "font-family-complex");
    private static readonly OdfPropertySpec s_fontSize = new(TextGroup, OdfNamespace.Fo, "font-size", OdfValueKind.LengthOrPercent);
    private static readonly OdfPropertySpec s_fontSizeAsian = new(TextGroup, OdfNamespace.Style, "font-size-asian", OdfValueKind.LengthOrPercent);
    private static readonly OdfPropertySpec s_fontSizeComplex = new(TextGroup, OdfNamespace.Style, "font-size-complex", OdfValueKind.LengthOrPercent);
    private static readonly OdfPropertySpec s_fontWeight = new(TextGroup, OdfNamespace.Fo, "font-weight");
    private static readonly OdfPropertySpec s_fontWeightAsian = new(TextGroup, OdfNamespace.Style, "font-weight-asian");
    private static readonly OdfPropertySpec s_fontWeightComplex = new(TextGroup, OdfNamespace.Style, "font-weight-complex");
    private static readonly OdfPropertySpec s_fontStyle = new(TextGroup, OdfNamespace.Fo, "font-style");
    private static readonly OdfPropertySpec s_fontStyleAsian = new(TextGroup, OdfNamespace.Style, "font-style-asian");
    private static readonly OdfPropertySpec s_fontStyleComplex = new(TextGroup, OdfNamespace.Style, "font-style-complex");
    private static readonly OdfPropertySpec s_underlineStyle = new(TextGroup, OdfNamespace.Style, "text-underline-style");
    private static readonly OdfPropertySpec s_underlineType = new(TextGroup, OdfNamespace.Style, "text-underline-type");
    private static readonly OdfPropertySpec s_underlineWidth = new(TextGroup, OdfNamespace.Style, "text-underline-width");
    private static readonly OdfPropertySpec s_underlineColor = new(TextGroup, OdfNamespace.Style, "text-underline-color");
    private static readonly OdfPropertySpec s_underlineMode = new(TextGroup, OdfNamespace.Style, "text-underline-mode");
    private static readonly OdfPropertySpec s_lineThroughStyle = new(TextGroup, OdfNamespace.Style, "text-line-through-style");
    private static readonly OdfPropertySpec s_lineThroughType = new(TextGroup, OdfNamespace.Style, "text-line-through-type");
    private static readonly OdfPropertySpec s_lineThroughText = new(TextGroup, OdfNamespace.Style, "text-line-through-text");
    private static readonly OdfPropertySpec s_color = new(TextGroup, OdfNamespace.Fo, "color", OdfValueKind.Color);
    private static readonly OdfPropertySpec s_useWindowFontColor = new(TextGroup, OdfNamespace.Style, "use-window-font-color", OdfValueKind.Boolean);
    private static readonly OdfPropertySpec s_fontVariant = new(TextGroup, OdfNamespace.Fo, "font-variant");
    private static readonly OdfPropertySpec s_textTransform = new(TextGroup, OdfNamespace.Fo, "text-transform");
    private static readonly OdfPropertySpec s_textPosition = new(TextGroup, OdfNamespace.Style, "text-position");
    private static readonly OdfPropertySpec s_letterSpacing = new(TextGroup, OdfNamespace.Fo, "letter-spacing", OdfValueKind.Length);
    private static readonly OdfPropertySpec s_letterKerning = new(TextGroup, OdfNamespace.Style, "letter-kerning", OdfValueKind.Boolean);
    private static readonly OdfPropertySpec s_language = new(TextGroup, OdfNamespace.Fo, "language");
    private static readonly OdfPropertySpec s_country = new(TextGroup, OdfNamespace.Fo, "country");
    private static readonly OdfPropertySpec s_script = new(TextGroup, OdfNamespace.Fo, "script");
    private static readonly OdfPropertySpec s_backgroundColor = new(TextGroup, OdfNamespace.Fo, "background-color", OdfValueKind.Color);
    private static readonly OdfPropertySpec s_textShadow = new(TextGroup, OdfNamespace.Fo, "text-shadow");
    private static readonly OdfPropertySpec s_textOutline = new(TextGroup, OdfNamespace.Style, "text-outline", OdfValueKind.Boolean);
    private static readonly OdfPropertySpec s_opacity = new(TextGroup, OdfNamespace.Loext, "opacity", OdfValueKind.Percent);
    private static readonly OdfPropertySpec s_fontRelief = new(TextGroup, OdfNamespace.Style, "font-relief");
    private static readonly OdfPropertySpec s_textScale = new(TextGroup, OdfNamespace.Style, "text-scale", OdfValueKind.Percent);
    private static readonly OdfPropertySpec s_textRotationAngle = new(TextGroup, OdfNamespace.Style, "text-rotation-angle", OdfValueKind.Angle);
    private static readonly OdfPropertySpec s_textEmphasize = new(TextGroup, OdfNamespace.Style, "text-emphasize");
    private static readonly OdfPropertySpec s_textCombine = new(TextGroup, OdfNamespace.Style, "text-combine");

    private static readonly IReadOnlyList<OdfPropertySpec> s_properties =
    [
        s_fontName, s_fontNameAsian, s_fontNameComplex, s_fontFamily, s_fontFamilyAsian, s_fontFamilyComplex,
        s_fontSize, s_fontSizeAsian, s_fontSizeComplex,
        s_fontWeight, s_fontWeightAsian, s_fontWeightComplex,
        s_fontStyle, s_fontStyleAsian, s_fontStyleComplex,
        s_underlineStyle, s_underlineType, s_underlineWidth, s_underlineColor, s_underlineMode,
        s_lineThroughStyle, s_lineThroughType, s_lineThroughText,
        s_color, s_useWindowFontColor, s_fontVariant, s_textTransform, s_textPosition, s_letterSpacing, s_letterKerning,
        s_language, s_country, s_script, s_backgroundColor, s_textShadow, s_textOutline, s_opacity,
        s_fontRelief, s_textScale, s_textRotationAngle, s_textEmphasize, s_textCombine,
    ];

    private readonly OperationScope _scope;
    private readonly OdfLoadReportBuilder _losses;
    private readonly TextStyleEmitter _emitter;
    private readonly OdfStyleResolver _resolver;
    private readonly OdfFontFaces _fonts;
    private readonly OdfStyleLayers? _container;
    private readonly OdfStyleLayers? _inherited;
    private readonly Dictionary<string, RunFormat> _cache = new(StringComparer.Ordinal);

    /// <summary>Initializes a mapper for the text of one shape.</summary>
    /// <param name="scope">The operation scope: diagnostics and cancellation.</param>
    /// <param name="emitter">The emitter that resolves the layers of paragraphs and spans.</param>
    /// <param name="resolver">The resolver of the document's styles, for the parent chains of a relative font size.</param>
    /// <param name="fonts">The font-face declarations of the document.</param>
    /// <param name="container">The places of the shape that contains the text (<see cref="ShapeStyleEmitter.ResolveTextLayers"/>), or <see langword="null"/> for none.</param>
    /// <param name="inherited">The places the model's inherited formatting comes from, or <see langword="null"/> when nothing is known and every resolved value is declared.</param>
    /// <param name="losses">Where approximations are reported, or <see langword="null"/> for the diagnostics of the scope alone.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/>, <paramref name="emitter"/>, <paramref name="resolver"/> or <paramref name="fonts"/> is <see langword="null"/>.</exception>
    public OdfTextPropertiesMapper(
        OperationScope scope,
        TextStyleEmitter emitter,
        OdfStyleResolver resolver,
        OdfFontFaces fonts,
        OdfStyleLayers? container = null,
        OdfStyleLayers? inherited = null,
        OdfLoadReportBuilder? losses = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(emitter);
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(fonts);
        _scope = scope;
        _losses = losses ?? new OdfLoadReportBuilder(scope, enabled: false);
        _emitter = emitter;
        _resolver = resolver;
        _fonts = fonts;
        _container = container;
        _inherited = inherited;
    }

    /// <summary>Gets the text properties that the mapper looks at, in a stable order.</summary>
    public static IReadOnlyList<OdfPropertySpec> Properties => s_properties;

    /// <summary>Declares the run properties of a run, a line break or the end of an empty paragraph (<see cref="IOdfTextExtension.FormatRun"/>).</summary>
    /// <param name="target">The run properties to declare on.</param>
    /// <param name="paragraph">The style names of the paragraph.</param>
    /// <param name="spans">The style names of the enclosing spans, outermost first.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> or <paramref name="spans"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">A style chain is longer than the limit (PS0511).</exception>
    public void FormatRun(RunProperties target, in OdfParagraphStyleRefs paragraph, IReadOnlyList<OdfSpanStyleRefs> spans)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(spans);
        string key = KeyOf(paragraph, spans);
        if (!_cache.TryGetValue(key, out RunFormat? format))
        {
            format = Compute(paragraph, spans);
            _cache.Add(key, format);
        }

        format.ApplyTo(target);
    }

    private static string KeyOf(in OdfParagraphStyleRefs paragraph, IReadOnlyList<OdfSpanStyleRefs> spans)
    {
        var key = new StringBuilder();
        _ = key.Append((int)paragraph.Source).Append('|').Append(paragraph.StyleName).Append('|').Append(paragraph.ClassNames).Append('|').Append(paragraph.CondStyleName);
        foreach (OdfSpanStyleRefs span in spans)
        {
            _ = key.Append('/').Append((int)span.Source).Append('|').Append(span.StyleName);
        }

        return key.ToString();
    }

    private static bool IsValue(string? value, string expected)
    {
        return string.Equals(value?.Trim(), expected, StringComparison.Ordinal);
    }

    private static bool? ParseWeight(string value)
    {
        string text = value.Trim();
        if (string.Equals(text, "normal", StringComparison.Ordinal))
        {
            return false;
        }

        if (string.Equals(text, "bold", StringComparison.Ordinal))
        {
            return true;
        }

        return OdfNumber.TryParseInt32(text, out int weight) && weight is >= 100 and <= 900 ? weight >= 600 : null;
    }

    private static bool? ParseSlant(string value)
    {
        string text = value.Trim();
        if (string.Equals(text, "normal", StringComparison.Ordinal))
        {
            return false;
        }

        return text is "italic" or "oblique" ? true : null;
    }

    private static string TitleCase(string text)
    {
        return text.Length == 0 ? text : string.Concat(char.ToUpperInvariant(text[0]).ToString(), text[1..].ToLowerInvariant());
    }

    private RunFormat Compute(OdfParagraphStyleRefs paragraph, IReadOnlyList<OdfSpanStyleRefs> spans)
    {
        var format = new RunFormat();
        DiagnosticLocation? location = paragraph.Location;
        OdfStyleLayers layers = _emitter.ResolveParagraphLayers(paragraph, _container);

        // What a relative size of the paragraph is relative to: the formatting beyond the paragraph's own styles.
        Length inheritedSize = (_inherited is null ? null : SizeOf(_inherited, Length.FromPoints(DefaultSizePoints))) ?? Length.FromPoints(DefaultSizePoints);
        OdfStyleLayers beyond = _emitter.ResolveParagraphLayers(new OdfParagraphStyleRefs(null, null, null, paragraph.Source), _container);
        Length reference = SizeOf(beyond, inheritedSize) ?? inheritedSize;

        Collect(format, layers, _inherited, ref reference, location, paragraph.Source);
        foreach (OdfSpanStyleRefs span in spans)
        {
            OdfStyleLayers next = _emitter.ResolveSpanLayers(span, layers);
            Collect(format, next, layers, ref reference, span.Location ?? location, span.Source);
            layers = next;
        }

        return format;
    }

    // Maps what the layers declare against what the parent layers give, and moves the reference size on to the size these layers resolve to.
    private void Collect(RunFormat format, OdfStyleLayers layers, OdfStyleLayers? parent, ref Length reference, DiagnosticLocation? location, OdfStyleSource source)
    {
        OdfEmittedProperties emitted = layers.Emit(s_properties, parent);
        Length? size = SizeOf(layers, reference);
        if (emitted.Count > 0)
        {
            MapFonts(format, layers, emitted, source);
            MapSize(format, layers, emitted, reference, location);
            MapWeightAndSlant(format, layers, emitted, location);
            MapUnderline(format, layers, emitted, location);
            MapLineThrough(format, layers, emitted, location);
            MapCaps(format, layers, emitted, location);
            MapPosition(format, layers, emitted, location);
            MapSpacingAndKerning(format, layers, emitted, location);
            MapLanguage(format, layers, emitted, location);
            MapHighlight(format, layers, emitted, location);
            MapColor(format, layers, emitted, location);
            ReportUnmapped(layers, emitted, location);
        }

        if (size is { } resolved)
        {
            reference = resolved;
        }
    }

    // ---- Fonts and size ----

    private void MapFonts(RunFormat format, OdfStyleLayers layers, OdfEmittedProperties emitted, OdfStyleSource source)
    {
        if (emitted.Contains(s_fontName) || emitted.Contains(s_fontFamily))
        {
            format.Latin = FontOf(layers, s_fontName, s_fontFamily, source) ?? format.Latin;
        }

        if (emitted.Contains(s_fontNameAsian) || emitted.Contains(s_fontFamilyAsian))
        {
            format.EastAsian = FontOf(layers, s_fontNameAsian, s_fontFamilyAsian, source) ?? format.EastAsian;
        }

        if (emitted.Contains(s_fontNameComplex) || emitted.Contains(s_fontFamilyComplex))
        {
            format.Complex = FontOf(layers, s_fontNameComplex, s_fontFamilyComplex, source) ?? format.Complex;
        }
    }

    // style:font-name names a font-face declaration and wins over fo:font-family of the same layer; a family that a style defines beats a font name that only a default style gives.
    private TextFont? FontOf(OdfStyleLayers layers, OdfPropertySpec name, OdfPropertySpec family, OdfStyleSource source)
    {
        bool hasName = layers.TryResolve(name, out OdfEmittedValue byName);
        bool hasFamily = layers.TryResolve(family, out OdfEmittedValue byFamily);
        if (hasName && !(hasFamily && byFamily.Origin < byName.Origin))
        {
            return _fonts.Resolve(byName.Value.Trim(), byName.Style?.Source ?? source)?.ToTextFont();
        }

        if (hasFamily)
        {
            IReadOnlyList<string> families = OdfFontFace.ParseFamilyList(byFamily.Value);
            if (families.Count > 0)
            {
                return new TextFont(families[0]);
            }
        }

        return null;
    }

    private Length? SizeOf(OdfStyleLayers layers, Length reference)
    {
        return layers.TryResolve(s_fontSize, out OdfEmittedValue value) && TryResolveSize(value, reference, out Length size) ? size : null;
    }

    // A length is itself; a percentage is of the size the style's parents give, then of the reference (the enclosing paragraph or span).
    private bool TryResolveSize(OdfEmittedValue value, Length reference, out Length size)
    {
        if (OdfLength.TryParse(value.Value, out size))
        {
            return true;
        }

        size = default;
        if (!OdfPercent.TryParse(value.Value, out Ratio ratio))
        {
            return false;
        }

        var ratios = new List<Ratio> { ratio };
        Length baseSize = reference;
        if (value.Style is { } style)
        {
            OdfStyleChain chain = _resolver.GetChain(style);
            string? parentValue = null;
            for (int i = 1; i < chain.Styles.Count && ratios.Count <= 64; i++)
            {
                if (!chain.Styles[i].TryGetProperty(TextGroup, OdfNamespace.Fo, "font-size", out string found))
                {
                    continue;
                }

                if (OdfPercent.TryParse(found, out Ratio more))
                {
                    ratios.Add(more);
                    continue;
                }

                parentValue = found;
                break;
            }

            if (parentValue is null && chain.DefaultStyle is { } defaultStyle && defaultStyle.TryGetProperty(TextGroup, OdfNamespace.Fo, "font-size", out string defaultValue))
            {
                parentValue = OdfPercent.TryParse(defaultValue, out _) ? null : defaultValue;
            }

            if (parentValue is not null && OdfLength.TryParse(parentValue, out Length parentLength))
            {
                baseSize = parentLength;
            }
        }

        for (int i = ratios.Count - 1; i >= 0; i--)
        {
            if (!OdfPercent.TryResolve(ratios[i], baseSize, out baseSize))
            {
                return false;
            }
        }

        size = baseSize;
        return true;
    }

    private void MapSize(RunFormat format, OdfStyleLayers layers, OdfEmittedProperties emitted, Length reference, DiagnosticLocation? location)
    {
        if (emitted.Contains(s_fontSize) && layers.TryResolve(s_fontSize, out OdfEmittedValue value))
        {
            if (!TryResolveSize(value, reference, out Length size) || size.ToCentipoints() is < MinSizeCentipoints or > MaxSizeCentipoints)
            {
                OdfValueSupport.ReportInvalid(_scope, "fo:font-size", location);
            }
            else
            {
                format.Size = Length.FromCentipoints(size.ToCentipoints());
            }
        }

        if (emitted.Contains(s_fontSizeAsian) && DiffersFromLatinSize(layers, s_fontSizeAsian, reference))
        {
            ReportPreservedOnly("font-size-asian", location);
        }

        if (emitted.Contains(s_fontSizeComplex) && DiffersFromLatinSize(layers, s_fontSizeComplex, reference))
        {
            ReportPreservedOnly("font-size-complex", location);
        }
    }

    private bool DiffersFromLatinSize(OdfStyleLayers layers, OdfPropertySpec other, Length reference)
    {
        if (!layers.TryResolve(other, out OdfEmittedValue otherValue) || !layers.TryResolve(s_fontSize, out OdfEmittedValue latin))
        {
            return false;
        }

        return TryResolveSize(otherValue, reference, out Length left) && TryResolveSize(latin, reference, out Length right)
            ? left != right
            : !string.Equals(otherValue.Value.Trim(), latin.Value.Trim(), StringComparison.Ordinal);
    }

    // ---- Weight, slant, underline, line-through, capitals ----

    private void MapWeightAndSlant(RunFormat format, OdfStyleLayers layers, OdfEmittedProperties emitted, DiagnosticLocation? location)
    {
        bool? bold = null;
        if (emitted.Contains(s_fontWeight) && layers.TryResolve(s_fontWeight, out OdfEmittedValue weight))
        {
            bold = ParseWeight(weight.Value);
            if (bold is null)
            {
                OdfValueSupport.ReportInvalid(_scope, "fo:font-weight", location);
            }
            else
            {
                format.Bold = bold;
            }
        }

        if (emitted.Contains(s_fontStyle) && layers.TryResolve(s_fontStyle, out OdfEmittedValue slant))
        {
            bool? italic = ParseSlant(slant.Value);
            if (italic is null)
            {
                OdfValueSupport.ReportInvalid(_scope, "fo:font-style", location);
            }
            else
            {
                format.Italic = italic;
            }
        }

        ReportScriptVariant(layers, emitted, s_fontWeightAsian, s_fontWeight, "font-weight-asian", location);
        ReportScriptVariant(layers, emitted, s_fontWeightComplex, s_fontWeight, "font-weight-complex", location);
        ReportScriptVariant(layers, emitted, s_fontStyleAsian, s_fontStyle, "font-style-asian", location);
        ReportScriptVariant(layers, emitted, s_fontStyleComplex, s_fontStyle, "font-style-complex", location);
    }

    // The Asian and complex weights and slants have no model counterpart: they are reported when they differ from the Latin one.
    private void ReportScriptVariant(OdfStyleLayers layers, OdfEmittedProperties emitted, OdfPropertySpec variant, OdfPropertySpec latin, string name, DiagnosticLocation? location)
    {
        if (!emitted.Contains(variant) || !layers.TryResolve(variant, out OdfEmittedValue other))
        {
            return;
        }

        bool differs = !layers.TryResolve(latin, out OdfEmittedValue main)
            ? !IsValue(other.Value, "normal")
            : latin.LocalName == "font-weight"
                ? ParseWeight(other.Value) != ParseWeight(main.Value)
                : ParseSlant(other.Value) != ParseSlant(main.Value);
        if (differs)
        {
            ReportPreservedOnly(name, location);
        }
    }

    private void MapUnderline(RunFormat format, OdfStyleLayers layers, OdfEmittedProperties emitted, DiagnosticLocation? location)
    {
        if (!emitted.Contains(s_underlineStyle) && !emitted.Contains(s_underlineType) && !emitted.Contains(s_underlineWidth) && !emitted.Contains(s_underlineMode))
        {
            return;
        }

        string? style = Resolve(layers, s_underlineStyle);
        string? type = Resolve(layers, s_underlineType);
        if (style is null && type is null)
        {
            return;
        }

        if (UnderlineMap.TryFromAttributes(style, type, Resolve(layers, s_underlineWidth), Resolve(layers, s_underlineMode), out TextUnderline underline, out bool approximated))
        {
            format.Underline = underline;
            if (approximated)
            {
                ReportPreservedOnly("underline", location);
            }
        }
        else
        {
            OdfValueSupport.ReportInvalid(_scope, "style:text-underline-style", location);
        }
    }

    private void MapLineThrough(RunFormat format, OdfStyleLayers layers, OdfEmittedProperties emitted, DiagnosticLocation? location)
    {
        if (!emitted.Contains(s_lineThroughStyle) && !emitted.Contains(s_lineThroughType))
        {
            return;
        }

        string? style = Resolve(layers, s_lineThroughStyle)?.Trim();
        string? type = Resolve(layers, s_lineThroughType)?.Trim();
        if (style is null && type is null)
        {
            return;
        }

        bool styleKnown = style is null || style is "none" or "solid" or "dotted" or "dash" or "long-dash" or "dot-dash" or "dot-dot-dash" or "wave";
        bool typeKnown = type is null || type is "none" or "single" or "double";
        if (!styleKnown || !typeKnown)
        {
            OdfValueSupport.ReportInvalid(_scope, "style:text-line-through-style", location);
            return;
        }

        if (style == None || type == None)
        {
            format.Strike = TextStrike.None;
            return;
        }

        format.Strike = type == "double" ? TextStrike.Double : TextStrike.Single;
        if (style is not null && style != "solid")
        {
            ReportPreservedOnly("line-through-style", location);
        }
    }

    private void MapCaps(RunFormat format, OdfStyleLayers layers, OdfEmittedProperties emitted, DiagnosticLocation? location)
    {
        if (!emitted.Contains(s_fontVariant) && !emitted.Contains(s_textTransform))
        {
            return;
        }

        string? variant = Resolve(layers, s_fontVariant)?.Trim();
        string? transform = Resolve(layers, s_textTransform)?.Trim();
        if (transform is "lowercase" or "capitalize")
        {
            ReportPreservedOnly("text-transform", location);
        }

        if (transform == "uppercase")
        {
            format.Caps = TextCaps.All;
        }
        else if (variant == "small-caps")
        {
            format.Caps = TextCaps.Small;
        }
        else if (transform is "lowercase" or "capitalize")
        {
            // The transform has no counterpart; the font variant, if any, says "normal".
            format.Caps = variant == "normal" ? TextCaps.None : format.Caps;
        }
        else if (variant == "normal" || transform == None)
        {
            format.Caps = TextCaps.None;
        }
    }

    // ---- Position, spacing, kerning ----

    private void MapPosition(RunFormat format, OdfStyleLayers layers, OdfEmittedProperties emitted, DiagnosticLocation? location)
    {
        if (!emitted.Contains(s_textPosition) || !layers.TryResolve(s_textPosition, out OdfEmittedValue value))
        {
            return;
        }

        // "<vertical position> [<relative font size>]": the vertical position is super (33 %), sub (-33 %) or a percentage of the font height.
        string[] parts = value.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Ratio shift;
        if (parts.Length == 0)
        {
            OdfValueSupport.ReportInvalid(_scope, "style:text-position", location);
            return;
        }

        if (parts[0] == "super")
        {
            shift = Ratio.FromPercent(33);
        }
        else if (parts[0] == "sub")
        {
            shift = Ratio.FromPercent(-33);
        }
        else if (!OdfPercent.TryParse(parts[0], out shift))
        {
            OdfValueSupport.ReportInvalid(_scope, "style:text-position", location);
            return;
        }

        Ratio limited = shift.Clamp(Ratio.FromPercent(-100), Ratio.One);
        if (limited != shift)
        {
            ReportPreservedOnly("text-position", location);
        }

        format.Baseline = limited;
    }

    private void MapSpacingAndKerning(RunFormat format, OdfStyleLayers layers, OdfEmittedProperties emitted, DiagnosticLocation? location)
    {
        if (emitted.Contains(s_letterSpacing) && layers.TryResolve(s_letterSpacing, out OdfEmittedValue spacing))
        {
            var value = Length.FromCentipoints(0);
            if (IsValue(spacing.Value, "normal"))
            {
                format.Spacing = value;
            }
            else if (OdfLength.TryParse(spacing.Value, out value) && Math.Abs(value.ToCentipoints()) <= MaxSizeCentipoints)
            {
                format.Spacing = Length.FromCentipoints(value.ToCentipoints());
            }
            else
            {
                OdfValueSupport.ReportInvalid(_scope, "fo:letter-spacing", location);
            }
        }

        if (emitted.Contains(s_letterKerning) && layers.TryResolve(s_letterKerning, out OdfEmittedValue kerning))
        {
            // Kerning on is every size the model allows (1 pt and up); off is the threshold 0.
            if (OdfBoolean.TryParse(kerning.Value, out bool on))
            {
                format.KerningMinSize = Length.FromCentipoints(on ? MinSizeCentipoints : 0);
            }
            else
            {
                OdfValueSupport.ReportInvalid(_scope, "style:letter-kerning", location);
            }
        }
    }

    // ---- Language and highlight ----

    private void MapLanguage(RunFormat format, OdfStyleLayers layers, OdfEmittedProperties emitted, DiagnosticLocation? location)
    {
        if (!emitted.Contains(s_language) && !emitted.Contains(s_country) && !emitted.Contains(s_script))
        {
            return;
        }

        string? language = Resolve(layers, s_language)?.Trim();
        if (string.IsNullOrEmpty(language) || IsValue(language, None))
        {
            return;
        }

        string tag = language.ToLowerInvariant();
        string? script = Resolve(layers, s_script)?.Trim();
        if (!string.IsNullOrEmpty(script) && !IsValue(script, None))
        {
            tag += "-" + TitleCase(script);
        }

        string? country = Resolve(layers, s_country)?.Trim();
        if (!string.IsNullOrEmpty(country) && !IsValue(country, None))
        {
            tag += "-" + country.ToUpperInvariant();
        }

        if (LanguageTag.IsWellFormed(tag))
        {
            format.Language = tag;
        }
        else
        {
            OdfValueSupport.ReportInvalid(_scope, "fo:language", location);
        }
    }

    private void MapHighlight(RunFormat format, OdfStyleLayers layers, OdfEmittedProperties emitted, DiagnosticLocation? location)
    {
        if (!emitted.Contains(s_backgroundColor) || !layers.TryResolve(s_backgroundColor, out OdfEmittedValue value) || IsValue(value.Value, "transparent"))
        {
            return;
        }

        if (OdfColor.TryParse(value.Value, out Rgb24 color))
        {
            format.Highlight = ColorSpec.FromSrgb(color);
        }
        else
        {
            OdfValueSupport.ReportInvalid(_scope, "fo:background-color", location);
        }
    }

    private void MapColor(RunFormat format, OdfStyleLayers layers, OdfEmittedProperties emitted, DiagnosticLocation? location)
    {
        if (emitted.Contains(s_color) || emitted.Contains(s_useWindowFontColor) || emitted.Contains(s_opacity))
        {
            if (IsTrue(layers, s_useWindowFontColor) && layers.IsNearest(s_useWindowFontColor, s_color))
            {
                // The color that the window has for text is the first text color of the theme, which a free shape inherits. LibreOffice writes an opacity of 0%
                // next to it, which means nothing.
                format.Fill = format.Fill is null && _inherited?.HasChain != true ? null : new SolidFill(ColorSpec.FromScheme(SchemeColor.Text1));
            }
            else if (layers.TryResolve(s_color, out OdfEmittedValue value))
            {
                if (!OdfColor.TryParse(value.Value, out Rgb24 color))
                {
                    OdfValueSupport.ReportInvalid(_scope, "fo:color", location);
                }
                else
                {
                    var spec = ColorSpec.FromSrgb(color);
                    if (Resolve(layers, s_opacity) is { } opacity && OdfPercent.TryParse(opacity, out Ratio ratio) && ratio >= Ratio.Zero && ratio < Ratio.One)
                    {
                        spec = spec.WithAlpha(ratio);
                    }

                    format.Fill = new SolidFill(spec);
                }
            }
        }

        if (emitted.Contains(s_underlineColor) && Resolve(layers, s_underlineColor) is { } underline)
        {
            if (IsValue(underline, "font-color"))
            {
                format.UnderlineFill = new UnderlineFill.FollowText();
            }
            else if (OdfColor.TryParse(underline, out Rgb24 color))
            {
                format.UnderlineFill = new UnderlineFill.Explicit(new SolidFill(ColorSpec.FromSrgb(color)));
            }
            else
            {
                OdfValueSupport.ReportInvalid(_scope, "style:text-underline-color", location);
            }
        }
    }

    // ---- What the model cannot hold yet ----

    private void ReportUnmapped(OdfStyleLayers layers, OdfEmittedProperties emitted, DiagnosticLocation? location)
    {
        if (emitted.Contains(s_textShadow) && Resolve(layers, s_textShadow) is { } shadow && !IsValue(shadow, None))
        {
            ReportPreservedOnly("text-shadow", location);
        }

        if (emitted.Contains(s_textOutline) && IsTrue(layers, s_textOutline))
        {
            ReportPreservedOnly("text-outline", location);
        }

        // FR-ODP-197: no model equivalent at all.
        ReportIfNot(layers, emitted, s_fontRelief, None, "font-relief", location);
        ReportIfNot(layers, emitted, s_textEmphasize, None, "text-emphasize", location);
        ReportIfNot(layers, emitted, s_textCombine, None, "text-combine", location);
        if (emitted.Contains(s_textScale) && Resolve(layers, s_textScale) is { } scale && !(OdfPercent.TryParse(scale, out Ratio scaleRatio) && scaleRatio == Ratio.One))
        {
            ReportPreservedOnly("text-scale", location);
        }

        if (emitted.Contains(s_textRotationAngle) && Resolve(layers, s_textRotationAngle) is { } angle && !IsZeroAngle(angle))
        {
            ReportPreservedOnly("text-rotation-angle", location);
        }

        if (emitted.Contains(s_lineThroughText) && Resolve(layers, s_lineThroughText) is { Length: > 0 })
        {
            ReportPreservedOnly("text-line-through-text", location);
        }
    }

    private void ReportIfNot(OdfStyleLayers layers, OdfEmittedProperties emitted, OdfPropertySpec property, string neutral, string name, DiagnosticLocation? location)
    {
        if (emitted.Contains(property) && Resolve(layers, property) is { } value && !IsValue(value, neutral))
        {
            ReportPreservedOnly(name, location);
        }
    }

    private static bool IsZeroAngle(string text)
    {
        return OdfAngle.TryParse(text, false, out Angle angle, out _) && angle == default;
    }

    private static bool IsTrue(OdfStyleLayers layers, OdfPropertySpec property)
    {
        return Resolve(layers, property) is { } value && OdfBoolean.TryParse(value, out bool flag) && flag;
    }

    private static string? Resolve(OdfStyleLayers layers, OdfPropertySpec property)
    {
        return layers.TryResolve(property, out OdfEmittedValue value) ? value.Value : null;
    }

    private void ReportPreservedOnly(string name, DiagnosticLocation? location)
    {
        _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, location, deduplicationKey: "odf.text.property." + name);
    }

    /// <summary>What one paragraph style with its span styles maps to.</summary>
    private sealed class RunFormat
    {
        public TextFont? Latin { get; set; }

        public TextFont? EastAsian { get; set; }

        public TextFont? Complex { get; set; }

        public Length? Size { get; set; }

        public bool? Bold { get; set; }

        public bool? Italic { get; set; }

        public TextUnderline? Underline { get; set; }

        public TextStrike? Strike { get; set; }

        public TextCaps? Caps { get; set; }

        public Ratio? Baseline { get; set; }

        public Length? Spacing { get; set; }

        public Length? KerningMinSize { get; set; }

        public string? Language { get; set; }

        public ColorSpec? Highlight { get; set; }

        public Fill? Fill { get; set; }

        public UnderlineFill? UnderlineFill { get; set; }

        public void ApplyTo(RunProperties target)
        {
            if (Latin is not null)
            {
                target.Latin = Latin;
            }

            if (EastAsian is not null)
            {
                target.EastAsian = EastAsian;
            }

            if (Complex is not null)
            {
                target.ComplexScript = Complex;
            }

            if (Size is { } size)
            {
                target.Size = size;
            }

            if (Bold is { } bold)
            {
                target.Bold = bold;
            }

            if (Italic is { } italic)
            {
                target.Italic = italic;
            }

            if (Underline is { } underline)
            {
                target.Underline = underline;
            }

            if (Strike is { } strike)
            {
                target.Strike = strike;
            }

            if (Caps is { } caps)
            {
                target.Caps = caps;
            }

            if (Baseline is { } baseline)
            {
                target.Baseline = baseline;
            }

            if (Spacing is { } spacing)
            {
                target.Spacing = spacing;
            }

            if (KerningMinSize is { } kerning)
            {
                target.KerningMinSize = kerning;
            }

            if (Language is not null)
            {
                target.Language = Language;
            }

            if (Highlight is not null)
            {
                target.Highlight = Highlight;
            }

            if (Fill is not null)
            {
                target.Fill = Fill;
            }

            if (UnderlineFill is not null)
            {
                target.UnderlineFill = UnderlineFill;
            }
        }
    }
}
