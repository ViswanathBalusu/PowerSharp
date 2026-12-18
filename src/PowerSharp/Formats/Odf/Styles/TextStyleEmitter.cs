// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Odf.Styles;

/// <summary>The style names that a paragraph (<c>text:p</c>, <c>text:h</c>) refers to (FR-ODP-054), as its attributes carry them.</summary>
/// <param name="StyleName"><c>text:style-name</c>, a style of the paragraph family; <see langword="null"/> when the paragraph has none.</param>
/// <param name="ClassNames"><c>text:class-names</c> as written: paragraph style names separated by white space; <see langword="null"/> when the paragraph has none.</param>
/// <param name="CondStyleName"><c>text:cond-style-name</c>, the conditional style that <see cref="StyleName"/> was chosen from; <see langword="null"/> when the paragraph has none.</param>
/// <param name="Source">The file that contains the paragraph: automatic style names are scoped to it.</param>
/// <param name="Location">Where the paragraph is, for the report of a name that no style has (PS2306), or <see langword="null"/>.</param>
internal readonly record struct OdfParagraphStyleRefs(
    string? StyleName,
    string? ClassNames,
    string? CondStyleName,
    OdfStyleSource Source,
    DiagnosticLocation? Location = null);

/// <summary>The style name that a span (<c>text:span</c>) refers to, as its attribute carries it.</summary>
/// <param name="StyleName"><c>text:style-name</c>, a style of the text family; <see langword="null"/> when the span has none.</param>
/// <param name="Source">The file that contains the span: automatic style names are scoped to it.</param>
/// <param name="Location">Where the span is, for the report of a name that no style has (PS2306), or <see langword="null"/>.</param>
internal readonly record struct OdfSpanStyleRefs(string? StyleName, OdfStyleSource Source, DiagnosticLocation? Location = null);

/// <summary>
/// Resolves the paragraph and text styles of paragraphs and spans and finds the paragraph and run properties that the reader must declare on the model
/// (FR-ODP-054, spec 23 section 6.2): a value is declared only when it differs from the value the model inherits at that point, so a paragraph with
/// no overrides of its placeholder's formatting declares nothing, and a span declares what it changes of its paragraph.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order for a paragraph.</b> The chain of <c>text:style-name</c> (the style, its parents), the chains of the <c>text:class-names</c> in the
/// order written, the formatting of the shape that contains the paragraph (<see cref="ShapeStyleEmitter.ResolveTextLayers"/>: its text style, its
/// presentation style, its graphic style and the default graphic style; the default graphic style alone when the paragraph is not in a shape), and the
/// default style of the paragraph family. A name that no style has is reported (PS2306) and left out.
/// </para>
/// <para>
/// <b>Order for a span.</b> The chain of the span's text style, then everything that applies to its paragraph. What a span inherits is its
/// paragraph's resolution, so <see cref="EmitSpan"/> declares the run properties in which the span differs from its paragraph and only those.
/// </para>
/// <para>
/// <b>Class and conditional style names.</b> <c>text:style-name</c> is the style that applies; a producer that uses a conditional paragraph style
/// writes the outcome of the conditions there and the name of the conditional style in <c>text:cond-style-name</c>, so that name takes no part in
/// the lookup, unless <c>text:style-name</c> is absent, in which case it stands in for it (its <c>style:map</c> conditions are not evaluated).
/// <c>text:class-names</c> are paragraph styles applied behind <c>text:style-name</c>: they supply only what the paragraph's own chain does not.
/// Both names are kept as preserved data by <see cref="StyleNameMemory"/>. This reading of the two attributes is the default that spec 23 FR-ODP-054
/// leaves open (see the report of the task).
/// </para>
/// </remarks>
internal sealed class TextStyleEmitter
{
    private const string ParagraphFamily = "paragraph";
    private const string GraphicFamily = "graphic";

    private static readonly IReadOnlyList<OdfPropertySpec> s_paragraphProperties = BuildParagraphProperties();
    private static readonly IReadOnlyList<OdfPropertySpec> s_textProperties = BuildTextProperties();
    private static readonly IReadOnlyList<OdfPropertySpec> s_allProperties = [.. s_paragraphProperties, .. s_textProperties];

    private readonly OdfStyleResolver _resolver;
    private readonly OdfStyleIndex _index;

    /// <summary>Initializes an emitter.</summary>
    /// <param name="resolver">The resolver of the document's styles.</param>
    /// <param name="index">The index the resolver reads.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public TextStyleEmitter(OdfStyleResolver resolver, OdfStyleIndex index)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(index);
        _resolver = resolver;
        _index = index;
    }

    /// <summary>Gets the paragraph properties of FR-ODP-195 and FR-ODP-197 (<c>style:paragraph-properties</c>); a mapper that needs another passes its own list.</summary>
    public static IReadOnlyList<OdfPropertySpec> ParagraphProperties => s_paragraphProperties;

    /// <summary>Gets the run properties of FR-ODP-196 and FR-ODP-197 (<c>style:text-properties</c>); a mapper that needs another passes its own list.</summary>
    public static IReadOnlyList<OdfPropertySpec> TextProperties => s_textProperties;

    /// <summary>Gets the places the default formatting of text comes from when no style and no shape applies: the default graphic style and the default paragraph style.</summary>
    /// <returns>The places.</returns>
    public OdfStyleLayers ModelDefaultLayers()
    {
        return OdfStyleLayers.Create(_resolver, _index).WithDefault(GraphicFamily).WithDefault(ParagraphFamily);
    }

    /// <summary>Gets the places the properties of a paragraph are looked for, in order.</summary>
    /// <param name="refs">The style names of the paragraph.</param>
    /// <param name="container">The places of the shape that contains the paragraph (<see cref="ShapeStyleEmitter.ResolveTextLayers"/>), or <see langword="null"/> when there is none.</param>
    /// <returns>The paragraph's chain, the class chains, the container's places, and the default paragraph style.</returns>
    /// <exception cref="ResourceLimitExceededException">A chain is longer than <see cref="OdpLimits.MaxStyleChainDepth"/> (PS0511).</exception>
    public OdfStyleLayers ResolveParagraphLayers(OdfParagraphStyleRefs refs, OdfStyleLayers? container)
    {
        var layers = OdfStyleLayers.Create(_resolver, _index);

        // text:style-name is the style that applies; the conditional style only stands in when it is the only name there is.
        string? applied = string.IsNullOrEmpty(refs.StyleName) ? refs.CondStyleName : refs.StyleName;
        if (_resolver.TryFindReferenced(OdfStyleFamily.Paragraph, applied, refs.Source, refs.Location, out OdfStyle style))
        {
            layers = layers.WithChain(style);
        }

        if (!string.IsNullOrWhiteSpace(refs.ClassNames))
        {
            foreach (string name in SplitNames(refs.ClassNames))
            {
                if (_resolver.TryFindReferenced(OdfStyleFamily.Paragraph, name, refs.Source, refs.Location, out OdfStyle classStyle))
                {
                    layers = layers.WithChain(classStyle);
                }
            }
        }

        layers = container is null ? layers.WithDefault(GraphicFamily) : layers.Append(container);
        return layers.WithDefault(ParagraphFamily);
    }

    /// <summary>Gets the places the properties of a span are looked for, in order: its text style, then the places of its paragraph.</summary>
    /// <param name="refs">The style name of the span.</param>
    /// <param name="paragraph">The places of the paragraph that contains the span (<see cref="ResolveParagraphLayers"/>).</param>
    /// <returns>The places.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paragraph"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A chain is longer than <see cref="OdpLimits.MaxStyleChainDepth"/> (PS0511).</exception>
    public OdfStyleLayers ResolveSpanLayers(OdfSpanStyleRefs refs, OdfStyleLayers paragraph)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        var layers = OdfStyleLayers.Create(_resolver, _index);
        if (_resolver.TryFindReferenced(OdfStyleFamily.Text, refs.StyleName, refs.Source, refs.Location, out OdfStyle style))
        {
            layers = layers.WithChain(style);
        }

        return layers.Append(paragraph);
    }

    /// <summary>Finds the declared paragraph and run properties of a paragraph: the values that differ from what the model inherits.</summary>
    /// <param name="refs">The style names of the paragraph.</param>
    /// <param name="container">The places of the shape that contains the paragraph, or <see langword="null"/>.</param>
    /// <param name="inherited">The places the model's inherited value comes from (the same resolution for the placeholder of the layout or master, or <see cref="ModelDefaultLayers"/>), or <see langword="null"/> when nothing is known and every resolved value is declared.</param>
    /// <param name="properties">The properties to look at, or <see langword="null"/> for <see cref="ParagraphProperties"/> and <see cref="TextProperties"/>.</param>
    /// <returns>The declared values.</returns>
    /// <exception cref="ResourceLimitExceededException">A chain is longer than <see cref="OdpLimits.MaxStyleChainDepth"/> (PS0511).</exception>
    public OdfEmittedProperties EmitParagraph(
        OdfParagraphStyleRefs refs,
        OdfStyleLayers? container,
        OdfStyleLayers? inherited,
        IReadOnlyList<OdfPropertySpec>? properties = null)
    {
        return ResolveParagraphLayers(refs, container).Emit(properties ?? s_allProperties, inherited);
    }

    /// <summary>Finds the declared run properties of a span: the values in which it differs from the paragraph that contains it.</summary>
    /// <param name="refs">The style name of the span.</param>
    /// <param name="paragraph">The places of the paragraph that contains the span (<see cref="ResolveParagraphLayers"/>).</param>
    /// <param name="properties">The properties to look at, or <see langword="null"/> for <see cref="TextProperties"/>.</param>
    /// <returns>The declared values.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paragraph"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A chain is longer than <see cref="OdpLimits.MaxStyleChainDepth"/> (PS0511).</exception>
    public OdfEmittedProperties EmitSpan(OdfSpanStyleRefs refs, OdfStyleLayers paragraph, IReadOnlyList<OdfPropertySpec>? properties = null)
    {
        return ResolveSpanLayers(refs, paragraph).Emit(properties ?? s_textProperties, paragraph);
    }

    private static List<string> SplitNames(string names)
    {
        // The value is a list of names separated by XML white space.
        var result = new List<string>();
        int start = -1;
        for (int i = 0; i <= names.Length; i++)
        {
            bool separator = i == names.Length || names[i] is ' ' or '\t' or '\r' or '\n';
            if (!separator && start < 0)
            {
                start = i;
            }
            else if (separator && start >= 0)
            {
                result.Add(names[start..i]);
                start = -1;
            }
        }

        return result;
    }

    private static IReadOnlyList<OdfPropertySpec> BuildParagraphProperties()
    {
        const OdfPropertyGroup Group = OdfPropertyGroup.Paragraph;
        return
        [
            new(Group, OdfNamespace.Fo, "text-align"),
            new(Group, OdfNamespace.Fo, "text-align-last"),
            new(Group, OdfNamespace.Fo, "margin-left", OdfValueKind.LengthOrPercent),
            new(Group, OdfNamespace.Fo, "margin-right", OdfValueKind.LengthOrPercent),
            new(Group, OdfNamespace.Fo, "text-indent", OdfValueKind.LengthOrPercent),
            new(Group, OdfNamespace.Fo, "margin-top", OdfValueKind.LengthOrPercent),
            new(Group, OdfNamespace.Fo, "margin-bottom", OdfValueKind.LengthOrPercent),
            new(Group, OdfNamespace.Fo, "line-height", OdfValueKind.LengthOrPercent),
            new(Group, OdfNamespace.Style, "line-height-at-least", OdfValueKind.Length),
            new(Group, OdfNamespace.Style, "line-spacing", OdfValueKind.Length),
            new(Group, OdfNamespace.Style, "tab-stop-distance", OdfValueKind.Length),
            new(Group, OdfNamespace.Style, "tab-stops", OdfValueKind.Text, null, IsElement: true),
            new(Group, OdfNamespace.Style, "writing-mode"),
            new(Group, OdfNamespace.Style, "punctuation-wrap"),
            new(Group, OdfNamespace.Style, "line-break"),
            new(Group, OdfNamespace.Fo, "background-color", OdfValueKind.Color),
        ];
    }

    private static IReadOnlyList<OdfPropertySpec> BuildTextProperties()
    {
        const OdfPropertyGroup Group = OdfPropertyGroup.Text;
        return
        [
            new(Group, OdfNamespace.Style, "font-name"),
            new(Group, OdfNamespace.Style, "font-name-asian"),
            new(Group, OdfNamespace.Style, "font-name-complex"),
            new(Group, OdfNamespace.Fo, "font-size", OdfValueKind.LengthOrPercent),
            new(Group, OdfNamespace.Style, "font-size-asian", OdfValueKind.LengthOrPercent),
            new(Group, OdfNamespace.Style, "font-size-complex", OdfValueKind.LengthOrPercent),
            new(Group, OdfNamespace.Fo, "font-weight"),
            new(Group, OdfNamespace.Style, "font-weight-asian"),
            new(Group, OdfNamespace.Style, "font-weight-complex"),
            new(Group, OdfNamespace.Fo, "font-style"),
            new(Group, OdfNamespace.Style, "font-style-asian"),
            new(Group, OdfNamespace.Style, "font-style-complex"),
            new(Group, OdfNamespace.Style, "text-underline-style"),
            new(Group, OdfNamespace.Style, "text-underline-type"),
            new(Group, OdfNamespace.Style, "text-underline-width"),
            new(Group, OdfNamespace.Style, "text-underline-color"),
            new(Group, OdfNamespace.Style, "text-line-through-style"),
            new(Group, OdfNamespace.Style, "text-line-through-type"),
            new(Group, OdfNamespace.Fo, "color", OdfValueKind.Color),
            new(Group, OdfNamespace.Style, "use-window-font-color", OdfValueKind.Boolean),
            new(Group, OdfNamespace.Fo, "font-variant"),
            new(Group, OdfNamespace.Fo, "text-transform"),
            new(Group, OdfNamespace.Style, "text-position"),
            new(Group, OdfNamespace.Fo, "letter-spacing", OdfValueKind.Length),
            new(Group, OdfNamespace.Style, "letter-kerning", OdfValueKind.Boolean),
            new(Group, OdfNamespace.Fo, "language"),
            new(Group, OdfNamespace.Fo, "country"),
            new(Group, OdfNamespace.Fo, "script"),
            new(Group, OdfNamespace.Style, "language-asian"),
            new(Group, OdfNamespace.Style, "country-asian"),
            new(Group, OdfNamespace.Style, "script-asian"),
            new(Group, OdfNamespace.Style, "language-complex"),
            new(Group, OdfNamespace.Style, "country-complex"),
            new(Group, OdfNamespace.Style, "script-complex"),
            new(Group, OdfNamespace.Fo, "background-color", OdfValueKind.Color),
            new(Group, OdfNamespace.Fo, "text-shadow"),
            new(Group, OdfNamespace.Style, "text-outline", OdfValueKind.Boolean),
            new(Group, OdfNamespace.Loext, "opacity", OdfValueKind.Percent),
            new(Group, OdfNamespace.Style, "font-relief"),
            new(Group, OdfNamespace.Style, "text-scale", OdfValueKind.Percent),
            new(Group, OdfNamespace.Style, "text-rotation-angle", OdfValueKind.Angle),
            new(Group, OdfNamespace.Style, "text-emphasize"),
            new(Group, OdfNamespace.Style, "text-combine"),
        ];
    }
}
