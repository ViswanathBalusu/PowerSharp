// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Text;

/// <summary>
/// Maps the paragraph properties of ODF styles onto the declared properties of a paragraph (spec 23 FR-ODP-195): alignment resolved against the writing
/// direction, margins, indent, spacing, line height, tab stops, writing mode, punctuation and line-break rules.
/// </summary>
/// <remarks>
/// <para>
/// <b>Use.</b> The mapper is an <see cref="IOdfTextExtension"/> of <see cref="OdfTextReader"/>: for every paragraph it resolves the paragraph's styles
/// with <see cref="TextStyleEmitter"/> (the paragraph's chain, its classes, the formatting of the shape in <see cref="Container"/>, the defaults) and
/// declares the properties in which the paragraph differs from <see cref="Inherited"/>, the places the model inherits from (FR-ODP-054). A reader serves a
/// whole part and the places differ from shape to shape, so the caller sets <see cref="Container"/> and <see cref="Inherited"/> before it reads the
/// text body of a shape. <see cref="Apply"/> maps an already resolved set for a caller that has its own places (the outline styles of a master).
/// </para>
/// <para>
/// <b>Alignment.</b> <c>fo:text-align</c> is <c>start</c> when nothing sets it. <c>start</c> and <c>end</c> follow the writing direction of the paragraph
/// (<c>style:writing-mode</c> <c>rl-tb</c> or <c>rl</c> is right to left): the model aligns physically, so <c>start</c> is
/// <see cref="TextAlignment.Left"/> for left to right and <see cref="TextAlignment.Right"/> for right to left, and <c>end</c> the other way round.
/// <c>fo:text-align-last</c> <c>justify</c> makes the paragraph <see cref="TextAlignment.Distributed"/>; other values of the last line have no counterpart
/// and are reported with PS2325. The alignment is declared when the paragraph's alignment, last-line alignment or writing mode differs from what the model
/// inherits.
/// </para>
/// <para>
/// <b>Lengths.</b> Margins, indent and spacing are lengths; a percentage there is a percentage of the width of the shape's text area, which the reader
/// does not know, so it is reported with PS2325 and not declared. A margin below 0 or a value above the model's range is clamped with PS2325.
/// <c>fo:line-height</c> is a percentage (<see cref="TextSpacing.FromPercent"/>), <c>normal</c> (100 %) or a length (exact, <see cref="TextSpacing.FromPoints"/>);
/// <c>style:line-height-at-least</c> is taken as an exact height and <c>style:line-spacing</c>, the extra space between lines, as a percentage of a line
/// that is 1.2 times the size of the paragraph's font larger (the line height of the font is not known), both approximated with PS2325; they apply only
/// when no <c>fo:line-height</c> is declared.
/// </para>
/// <para>
/// <b>Tab stops.</b> <c>style:tab-stop</c> positions are relative to the paragraph's left margin (FR-ODP-443); the model's are relative to the left edge of
/// the text area, so the margin that applies to the paragraph (<see cref="LastMarginLeft"/>) is added. A <c>char</c> tab stop is <see cref="TabAlignment.Decimal"/>;
/// leaders have no counterpart (PS2325). The list replaces the inherited one as a whole, and an empty <c>style:tab-stops</c> declares an empty list.
/// </para>
/// <para>
/// <b>Left to the text properties.</b> The paragraph's <c>fo:background-color</c> (FR-ODP-197) is not mapped here. The mapper is not thread-safe.
/// </para>
/// </remarks>
internal sealed class OdfParagraphPropertiesMapper : IOdfTextExtension
{
    internal const double LineHeightFactor = 1.2;

    private const long MaxMarginEmu = 51_206_400;
    private const long MaxSpacingCentipoints = 158_400;

    private static readonly OdfPropertySpec s_textAlign = new(OdfPropertyGroup.Paragraph, OdfNamespace.Fo, "text-align");
    private static readonly OdfPropertySpec s_textAlignLast = new(OdfPropertyGroup.Paragraph, OdfNamespace.Fo, "text-align-last");
    private static readonly OdfPropertySpec s_marginLeft = new(OdfPropertyGroup.Paragraph, OdfNamespace.Fo, "margin-left", OdfValueKind.LengthOrPercent);
    private static readonly OdfPropertySpec s_marginRight = new(OdfPropertyGroup.Paragraph, OdfNamespace.Fo, "margin-right", OdfValueKind.LengthOrPercent);
    private static readonly OdfPropertySpec s_textIndent = new(OdfPropertyGroup.Paragraph, OdfNamespace.Fo, "text-indent", OdfValueKind.LengthOrPercent);
    private static readonly OdfPropertySpec s_marginTop = new(OdfPropertyGroup.Paragraph, OdfNamespace.Fo, "margin-top", OdfValueKind.LengthOrPercent);
    private static readonly OdfPropertySpec s_marginBottom = new(OdfPropertyGroup.Paragraph, OdfNamespace.Fo, "margin-bottom", OdfValueKind.LengthOrPercent);
    private static readonly OdfPropertySpec s_lineHeight = new(OdfPropertyGroup.Paragraph, OdfNamespace.Fo, "line-height", OdfValueKind.LengthOrPercent);
    private static readonly OdfPropertySpec s_lineHeightAtLeast = new(OdfPropertyGroup.Paragraph, OdfNamespace.Style, "line-height-at-least", OdfValueKind.Length);
    private static readonly OdfPropertySpec s_lineSpacing = new(OdfPropertyGroup.Paragraph, OdfNamespace.Style, "line-spacing", OdfValueKind.Length);
    private static readonly OdfPropertySpec s_tabStopDistance = new(OdfPropertyGroup.Paragraph, OdfNamespace.Style, "tab-stop-distance", OdfValueKind.Length);
    private static readonly OdfPropertySpec s_tabStops = new(OdfPropertyGroup.Paragraph, OdfNamespace.Style, "tab-stops", OdfValueKind.Text, null, IsElement: true);
    private static readonly OdfPropertySpec s_writingMode = new(OdfPropertyGroup.Paragraph, OdfNamespace.Style, "writing-mode");
    private static readonly OdfPropertySpec s_punctuationWrap = new(OdfPropertyGroup.Paragraph, OdfNamespace.Style, "punctuation-wrap");
    private static readonly OdfPropertySpec s_lineBreak = new(OdfPropertyGroup.Paragraph, OdfNamespace.Style, "line-break");
    private static readonly OdfPropertySpec s_fontSize = new(OdfPropertyGroup.Text, OdfNamespace.Fo, "font-size", OdfValueKind.LengthOrPercent);

    private static readonly IReadOnlyList<OdfPropertySpec> s_properties =
    [
        s_textAlign,
        s_textAlignLast,
        s_marginLeft,
        s_marginRight,
        s_textIndent,
        s_marginTop,
        s_marginBottom,
        s_lineHeight,
        s_lineHeightAtLeast,
        s_lineSpacing,
        s_tabStopDistance,
        s_tabStops,
        s_writingMode,
        s_punctuationWrap,
        s_lineBreak,
    ];

    private readonly TextStyleEmitter _emitter;
    private readonly OperationScope _scope;
    private readonly OdfLoadReportBuilder _losses;

    /// <summary>Initializes a mapper.</summary>
    /// <param name="emitter">The emitter that resolves paragraph styles.</param>
    /// <param name="scope">The operation scope that receives the diagnostics.</param>
    /// <param name="losses">Where approximations are reported, or <see langword="null"/> for the diagnostics of the scope alone.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OdfParagraphPropertiesMapper(TextStyleEmitter emitter, OperationScope scope, OdfLoadReportBuilder? losses = null)
    {
        ArgumentNullException.ThrowIfNull(emitter);
        ArgumentNullException.ThrowIfNull(scope);
        _emitter = emitter;
        _scope = scope;
        _losses = losses ?? new OdfLoadReportBuilder(scope, enabled: false);
    }

    /// <summary>Gets the properties the mapper looks at: the paragraph properties of FR-ODP-195, in the order of <see cref="TextStyleEmitter.ParagraphProperties"/> without the background color.</summary>
    public static IReadOnlyList<OdfPropertySpec> Properties => s_properties;

    /// <summary>Gets or sets the places of the shape that contains the paragraphs being read (<see cref="ShapeStyleEmitter.ResolveTextLayers"/>), or <see langword="null"/> for none.</summary>
    public OdfStyleLayers? Container { get; set; }

    /// <summary>Gets or sets the places the model inherits the paragraph properties from (the same resolution for the placeholder of the layout or master, or <see cref="TextStyleEmitter.ModelDefaultLayers"/>), or <see langword="null"/> when nothing is known and every resolved value is declared.</summary>
    public OdfStyleLayers? Inherited { get; set; }

    /// <summary>Gets the left margin that applied to the paragraph that was mapped last: the base of its tab stops. Zero before the first paragraph.</summary>
    public Length LastMarginLeft { get; private set; }

    /// <summary>Declares the paragraph properties that the styles of a paragraph resolve to (FR-ODP-195).</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="refs">The style names of the paragraph.</param>
    /// <exception cref="ArgumentNullException"><paramref name="paragraph"/> is <see langword="null"/>.</exception>
    public void FormatParagraph(Paragraph paragraph, in OdfParagraphStyleRefs refs)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        OdfStyleLayers layers = _emitter.ResolveParagraphLayers(refs, Container);
        OdfEmittedProperties emitted = layers.Emit(s_properties, Inherited);
        Apply(paragraph.Properties, layers, emitted, refs.Location);
    }

    /// <summary>Declares the resolved paragraph properties of a style on a set of paragraph properties.</summary>
    /// <param name="target">The properties to declare on.</param>
    /// <param name="layers">The places the style's properties resolve through; they give the values that a declared property depends on (the writing direction for the alignment, the left margin for the tab stops, the font size for the line spacing).</param>
    /// <param name="emitted">The declared values, from <see cref="OdfStyleLayers.Emit"/> with <see cref="Properties"/>.</param>
    /// <param name="location">Where the paragraph or style is, for the diagnostics, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void Apply(ParagraphProperties target, OdfStyleLayers layers, OdfEmittedProperties emitted, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(emitted);
        bool rightToLeft = ResolveDirection(layers);
        if (emitted.TryGet(s_writingMode, out OdfEmittedValue mode))
        {
            DeclareWritingMode(target, mode.Value, location);
        }

        if (emitted.Contains(s_textAlign) || emitted.Contains(s_textAlignLast) || emitted.Contains(s_writingMode))
        {
            DeclareAlignment(target, layers, rightToLeft, location);
        }

        DeclareLengths(target, emitted, location);
        DeclareLineHeight(target, layers, emitted, location);
        LastMarginLeft = ResolveMarginLeft(layers);
        if (emitted.TryGet(s_tabStops, out OdfEmittedValue tabStops))
        {
            DeclareTabStops(target, tabStops, LastMarginLeft, location);
        }

        if (emitted.TryGet(s_tabStopDistance, out OdfEmittedValue distance) && TryLength(distance, location, out Length size))
        {
            target.DefaultTabSize = size.Clamp(Length.Zero, new Length(int.MaxValue));
        }

        if (emitted.TryGet(s_punctuationWrap, out OdfEmittedValue wrap))
        {
            DeclareFlag(wrap.Value, "hanging", "simple", "style:punctuation-wrap", location, value => target.HangingPunctuation = value);
        }

        if (emitted.TryGet(s_lineBreak, out OdfEmittedValue lineBreak))
        {
            DeclareFlag(lineBreak.Value, "strict", "normal", "style:line-break", location, value => target.EastAsianLineBreak = value);
        }
    }

    private static bool? ParseDirection(string? value)
    {
        return value?.Trim() switch
        {
            "lr-tb" or "lr" => false,
            "rl-tb" or "rl" => true,
            _ => null,
        };
    }

    private static bool ResolveDirection(OdfStyleLayers layers)
    {
        return layers.TryResolve(s_writingMode, out OdfEmittedValue value) && ParseDirection(value.Value) == true;
    }

    private static Length ResolveMarginLeft(OdfStyleLayers layers)
    {
        if (layers.TryResolve(s_marginLeft, out OdfEmittedValue value) && OdfLength.TryParse(value.Value, out Length margin))
        {
            return margin.Clamp(Length.Zero, new Length(MaxMarginEmu));
        }

        return Length.Zero;
    }

    private void DeclareWritingMode(ParagraphProperties target, string value, DiagnosticLocation? location)
    {
        string mode = value.Trim();
        if (ParseDirection(mode) is { } rightToLeft)
        {
            target.RightToLeft = rightToLeft;
        }
        else if (mode != "page")
        {
            // Vertical writing is a property of the text body, not of a paragraph; "page" takes the writing mode of the page, which is the model's too.
            _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, location, deduplicationKey: "odf.paragraph.writingMode");
        }
    }

    private void DeclareAlignment(ParagraphProperties target, OdfStyleLayers layers, bool rightToLeft, DiagnosticLocation? location)
    {
        string align = layers.TryResolve(s_textAlign, out OdfEmittedValue alignValue) ? alignValue.Value.Trim() : "start";
        TextAlignment? alignment = align switch
        {
            "left" => TextAlignment.Left,
            "right" => TextAlignment.Right,
            "center" => TextAlignment.Center,
            "justify" => TextAlignment.Justify,
            "start" => rightToLeft ? TextAlignment.Right : TextAlignment.Left,
            "end" => rightToLeft ? TextAlignment.Left : TextAlignment.Right,
            _ => null,
        };
        if (alignment is null)
        {
            OdfValueSupport.ReportInvalid(_scope, "fo:text-align", location);
            return;
        }

        if (layers.TryResolve(s_textAlignLast, out OdfEmittedValue last))
        {
            string lastValue = last.Value.Trim();
            if (lastValue == "justify")
            {
                alignment = TextAlignment.Distributed;
            }
            else if (lastValue != "start")
            {
                _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, location, deduplicationKey: "odf.paragraph.textAlignLast");
            }
        }

        target.Alignment = alignment;
    }

    private void DeclareLengths(ParagraphProperties target, OdfEmittedProperties emitted, DiagnosticLocation? location)
    {
        if (emitted.TryGet(s_marginLeft, out OdfEmittedValue left) && TryLength(left, location, out Length marginLeft))
        {
            target.MarginLeft = ClampMargin(marginLeft, location);
        }

        if (emitted.TryGet(s_marginRight, out OdfEmittedValue right) && TryLength(right, location, out Length marginRight))
        {
            target.MarginRight = ClampMargin(marginRight, location);
        }

        if (emitted.TryGet(s_textIndent, out OdfEmittedValue indent) && TryLength(indent, location, out Length textIndent))
        {
            Length clamped = textIndent.Clamp(new Length(-MaxMarginEmu), new Length(MaxMarginEmu));
            ReportIfClamped(clamped != textIndent, location);
            target.Indent = clamped;
        }

        if (emitted.TryGet(s_marginTop, out OdfEmittedValue top) && TryLength(top, location, out Length before))
        {
            target.SpaceBefore = Spacing(before, location);
        }

        if (emitted.TryGet(s_marginBottom, out OdfEmittedValue bottom) && TryLength(bottom, location, out Length after))
        {
            target.SpaceAfter = Spacing(after, location);
        }
    }

    private void DeclareLineHeight(ParagraphProperties target, OdfStyleLayers layers, OdfEmittedProperties emitted, DiagnosticLocation? location)
    {
        if (emitted.TryGet(s_lineHeight, out OdfEmittedValue height))
        {
            string text = height.Value.Trim();
            if (text == "normal")
            {
                target.LineSpacing = TextSpacing.FromPercent(Ratio.One);
            }
            else if (OdfPercent.TryParse(text, out Ratio percent))
            {
                target.LineSpacing = TextSpacing.FromPercent(percent.Clamp(Ratio.Zero, new Ratio(13_200_000)));
            }
            else if (OdfLength.TryRead(text, _scope, "fo:line-height", location, out Length length))
            {
                target.LineSpacing = Spacing(length, location);
            }

            return;
        }

        if (emitted.TryGet(s_lineHeightAtLeast, out OdfEmittedValue atLeast))
        {
            // The model has no minimum line height: it is taken as an exact one.
            if (TryLength(atLeast, location, out Length minimum))
            {
                target.LineSpacing = Spacing(minimum, location);
                _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, location, deduplicationKey: "odf.paragraph.lineHeightAtLeast");
            }

            return;
        }

        if (emitted.TryGet(s_lineSpacing, out OdfEmittedValue spacing) && TryLength(spacing, location, out Length extra))
        {
            _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, location, deduplicationKey: "odf.paragraph.lineSpacing");
            if (layers.TryResolve(s_fontSize, out OdfEmittedValue fontSize)
                && OdfLength.TryParse(fontSize.Value, out Length size)
                && size.Emu > 0
                && extra.Emu > 0)
            {
                double line = size.Emu * LineHeightFactor;
                double percent = Math.Round((line + extra.Emu) / line * 100.0, 3, MidpointRounding.AwayFromZero);
                target.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(Math.Min(percent, 13_200.0)));
            }
        }
    }

    private void DeclareTabStops(ParagraphProperties target, OdfEmittedValue value, Length margin, DiagnosticLocation? location)
    {
        OdfStyleElement? element = value.Style?.FindPropertyChild(s_tabStops.Group, s_tabStops.Namespace, s_tabStops.LocalName);
        if (element is null)
        {
            return;
        }

        var stops = new List<TabStop>(element.Children.Count);
        foreach (OdfStyleElement child in element.Children)
        {
            if (!child.Is(OdfNamespace.Style, "tab-stop")
                || !OdfLength.TryRead(child.GetAttribute(OdfNamespace.Style, "position"), _scope, "style:position", location, out Length position))
            {
                continue;
            }

            Length absolute = position.Clamp(Length.MinCoordinate, Length.MaxCoordinate) + margin;
            if (!absolute.IsCoordinate32)
            {
                _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, location, deduplicationKey: "odf.paragraph.tabPosition");
                continue;
            }

            stops.Add(new TabStop(absolute, MapTabType(child, location)));
            if (HasLeader(child))
            {
                _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, location, deduplicationKey: "odf.paragraph.tabLeader");
            }
        }

        target.LoadTabStops(stops);
    }

    private TabAlignment MapTabType(OdfStyleElement tabStop, DiagnosticLocation? location)
    {
        switch (tabStop.GetAttribute(OdfNamespace.Style, "type")?.Trim())
        {
            case "center":
                return TabAlignment.Center;
            case "right":
                return TabAlignment.Right;
            case "char":
                string? character = tabStop.GetAttribute(OdfNamespace.Style, "char");
                if (!string.IsNullOrEmpty(character) && character != ".")
                {
                    // The decimal tab of the model aligns on the decimal separator, not on a character of the document's choice.
                    _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, location, deduplicationKey: "odf.paragraph.tabChar");
                }

                return TabAlignment.Decimal;
            default:
                return TabAlignment.Left;
        }
    }

    private static bool HasLeader(OdfStyleElement tabStop)
    {
        string? style = tabStop.GetAttribute(OdfNamespace.Style, "leader-style")?.Trim();
        string? text = tabStop.GetAttribute(OdfNamespace.Style, "leader-text");
        return (!string.IsNullOrEmpty(style) && style != "none") || !string.IsNullOrEmpty(text);
    }

    private void DeclareFlag(string value, string whenTrue, string whenFalse, string attribute, DiagnosticLocation? location, Action<bool> set)
    {
        string text = value.Trim();
        if (text == whenTrue)
        {
            set(true);
        }
        else if (text == whenFalse)
        {
            set(false);
        }
        else
        {
            OdfValueSupport.ReportInvalid(_scope, attribute, location);
        }
    }

    // A length of an attribute that may also be a percentage: a percentage is of the width of the text area, which is not known here.
    private bool TryLength(OdfEmittedValue value, DiagnosticLocation? location, out Length length)
    {
        if (OdfPercent.TryParse(value.Value, out _))
        {
            length = default;
            _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, location, deduplicationKey: "odf.paragraph.percentLength");
            return false;
        }

        bool ok = OdfLength.TryRead(value.Value, _scope, value.Property.QualifiedName, location, out length);
        length = length.Clamp(Length.MinCoordinate, Length.MaxCoordinate);
        return ok;
    }

    private Length ClampMargin(Length value, DiagnosticLocation? location)
    {
        Length clamped = value.Clamp(Length.Zero, new Length(MaxMarginEmu));
        ReportIfClamped(clamped != value, location);
        return clamped;
    }

    private TextSpacing Spacing(Length value, DiagnosticLocation? location)
    {
        long centipoints = Math.Clamp(value.ToCentipoints(), 0, MaxSpacingCentipoints);
        ReportIfClamped(centipoints != value.ToCentipoints(), location);
        return TextSpacing.FromPoints(Length.FromCentipoints(centipoints));
    }

    private void ReportIfClamped(bool clamped, DiagnosticLocation? location)
    {
        if (clamped)
        {
            _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, location, deduplicationKey: "odf.paragraph.range");
        }
    }
}
