// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Odf.Styles;

/// <summary>The style names that a shape or frame refers to (FR-ODP-053), as its attributes carry them.</summary>
/// <param name="PresentationStyleName"><c>presentation:style-name</c>, a style of the presentation family: the outline, title and notes styles of the master for a placeholder, or an automatic style that has one as its parent; <see langword="null"/> when the shape has none.</param>
/// <param name="GraphicStyleName"><c>draw:style-name</c>, a style of the graphic family: the automatic style of the shape or frame, or a common style; <see langword="null"/> when the shape has none.</param>
/// <param name="TextStyleName"><c>draw:text-style-name</c>, a style of the paragraph family that supplies the default text formatting of the shape's text (<see cref="TextStyleEmitter"/>); <see langword="null"/> when the shape has none.</param>
/// <param name="Source">The file that contains the shape: automatic style names are scoped to it.</param>
/// <param name="Location">Where the shape is, for the report of a name that no style has (PS2306), or <see langword="null"/>.</param>
internal readonly record struct OdfShapeStyleRefs(
    string? PresentationStyleName,
    string? GraphicStyleName,
    string? TextStyleName,
    OdfStyleSource Source,
    DiagnosticLocation? Location = null);

/// <summary>
/// Resolves the graphic and presentation styles of a shape and finds the properties that the reader must declare on the model (FR-ODP-053,
/// FR-ODP-056, spec 23 section 6.2): a shape's value of a property is declared only when it differs from the value that the model would inherit, so an
/// unformatted placeholder gets no declared values and a freely formatted shape gets the values that its styles define.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> The places a property is looked for are, in order: the chain of the presentation style (the style and its parents), the chain of the
/// graphic style, the default style of the graphic family (FR-ODP-056), and then the ODF default of the property if the property specification has one.
/// The first place that defines the property wins and properties merge individually (FR-ODP-052). A name that no style of its family has is reported
/// (PS2306) and the chain is left out, so the shape resolves against the places that remain; an automatic style is looked for in the file that contains
/// the shape before the common styles (<see cref="OdfStyleIndex.TryFind(string, string?, OdfStyleSource, out OdfStyle)"/>).
/// </para>
/// <para>
/// <b>What the model inherits.</b> For a placeholder that is what its layout or master placeholder resolves to (<see cref="EmitPlaceholder"/>, the
/// same resolution of the placeholder's own style names); for any other shape it is the default graphic style, which the reader writes into the model as
/// the defaults of the presentation (<see cref="EmitFreeShape"/>, FR-ODP-056). Values are compared as the property specification says (a length of
/// <c>1cm</c> equals one of <c>10mm</c>, a color's digits are case-insensitive); a value that is relative to the parent's value (a percentage) is
/// compared as a percentage, because the parent's value is not known here, so equal percentages of different parents count as equal.
/// </para>
/// <para>
/// <b>Limits of this layer.</b> It works on ODF values (the text of the attributes). It does not convert them: the mappers of fills, strokes, effects
/// and text areas read <see cref="OdfEmittedValue.Value"/>. The presentation style is looked at before the graphic style as spec 23 section 6.2 step 2
/// orders them, which is the order of the lookup and not a statement about which of the two a producer meant to win: a document in which the
/// automatic graphic style of a placeholder repeats a property that the presentation style also defines resolves to the presentation style's value.
/// </para>
/// </remarks>
internal sealed class ShapeStyleEmitter
{
    private const string GraphicFamily = "graphic";

    private static readonly IReadOnlyList<OdfPropertySpec> s_standardProperties = BuildStandardProperties();

    private readonly OdfStyleResolver _resolver;
    private readonly OdfStyleIndex _index;

    /// <summary>Initializes an emitter.</summary>
    /// <param name="resolver">The resolver of the document's styles.</param>
    /// <param name="index">The index the resolver reads.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public ShapeStyleEmitter(OdfStyleResolver resolver, OdfStyleIndex index)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(index);
        _resolver = resolver;
        _index = index;
    }

    /// <summary>
    /// Gets the properties of graphic and presentation styles that the mappers of FR-ODP-160 to FR-ODP-174 and FR-ODP-125 read: fill, stroke and
    /// markers, shadow, glow and soft edges, the text-area properties and the frame limits. A mapper that needs another property passes its own list.
    /// </summary>
    public static IReadOnlyList<OdfPropertySpec> StandardProperties => s_standardProperties;

    /// <summary>Gets the places the default formatting of shapes comes from: the default graphic style alone (FR-ODP-056), which is what a shape that names no style gets.</summary>
    /// <returns>The places.</returns>
    public OdfStyleLayers ModelDefaultLayers()
    {
        return OdfStyleLayers.Create(_resolver, _index).WithDefault(GraphicFamily);
    }

    /// <summary>Gets the places the properties of a shape are looked for, in order (spec 23 section 6.2 step 2).</summary>
    /// <param name="refs">The style names of the shape.</param>
    /// <returns>The presentation chain, the graphic chain and the default graphic style.</returns>
    /// <exception cref="ResourceLimitExceededException">A chain is longer than <see cref="OdpLimits.MaxStyleChainDepth"/> (PS0511).</exception>
    public OdfStyleLayers ResolveLayers(OdfShapeStyleRefs refs)
    {
        var layers = OdfStyleLayers.Create(_resolver, _index);
        if (_resolver.TryFindReferenced(OdfStyleFamily.Presentation, refs.PresentationStyleName, refs.Source, refs.Location, out OdfStyle presentation))
        {
            layers = layers.WithChain(presentation);
        }

        if (_resolver.TryFindReferenced(OdfStyleFamily.Graphic, refs.GraphicStyleName, refs.Source, refs.Location, out OdfStyle graphic))
        {
            layers = layers.WithChain(graphic);
        }

        return layers.WithDefault(GraphicFamily);
    }

    /// <summary>
    /// Gets the places the text of a shape takes its formatting from when its own paragraphs and spans define nothing: the shape's text style
    /// (<c>draw:text-style-name</c>), then the places of <see cref="ResolveLayers"/>, because the graphic and presentation styles of a shape carry
    /// text and paragraph properties too. The result is what <see cref="TextStyleEmitter"/> takes as the container of a paragraph.
    /// </summary>
    /// <param name="refs">The style names of the shape.</param>
    /// <returns>The places.</returns>
    /// <exception cref="ResourceLimitExceededException">A chain is longer than <see cref="OdpLimits.MaxStyleChainDepth"/> (PS0511).</exception>
    public OdfStyleLayers ResolveTextLayers(OdfShapeStyleRefs refs)
    {
        var layers = OdfStyleLayers.Create(_resolver, _index);
        if (_resolver.TryFindReferenced(OdfStyleFamily.Paragraph, refs.TextStyleName, refs.Source, refs.Location, out OdfStyle text))
        {
            layers = layers.WithChain(text);
        }

        return layers.Append(ResolveLayers(refs));
    }

    /// <summary>Finds the declared properties of a shape that is not a placeholder: the values that differ from the default graphic style (FR-ODP-053, FR-ODP-056).</summary>
    /// <param name="refs">The style names of the shape.</param>
    /// <param name="properties">The properties to look at, or <see langword="null"/> for <see cref="StandardProperties"/>.</param>
    /// <returns>The declared values.</returns>
    /// <exception cref="ResourceLimitExceededException">A chain is longer than <see cref="OdpLimits.MaxStyleChainDepth"/> (PS0511).</exception>
    public OdfEmittedProperties EmitFreeShape(OdfShapeStyleRefs refs, IReadOnlyList<OdfPropertySpec>? properties = null)
    {
        return Emit(refs, ModelDefaultLayers(), properties);
    }

    /// <summary>
    /// Finds the declared properties of a placeholder: the values that differ from what its layout or master placeholder resolves to. The inherited
    /// side resolves the style names of the layout or master placeholder exactly as the shape's own are, so a placeholder whose styles are children of
    /// those of the master placeholder and that adds nothing has no declared values.
    /// </summary>
    /// <param name="refs">The style names of the placeholder on the slide.</param>
    /// <param name="inheritedFrom">The style names of the layout or master placeholder it inherits from; they are read in the file that <see cref="OdfShapeStyleRefs.Source"/> of that value names.</param>
    /// <param name="properties">The properties to look at, or <see langword="null"/> for <see cref="StandardProperties"/>.</param>
    /// <returns>The declared values.</returns>
    /// <exception cref="ResourceLimitExceededException">A chain is longer than <see cref="OdpLimits.MaxStyleChainDepth"/> (PS0511).</exception>
    public OdfEmittedProperties EmitPlaceholder(OdfShapeStyleRefs refs, OdfShapeStyleRefs inheritedFrom, IReadOnlyList<OdfPropertySpec>? properties = null)
    {
        return Emit(refs, ResolveLayers(inheritedFrom), properties);
    }

    /// <summary>Finds the declared properties of a shape against any inherited places.</summary>
    /// <param name="refs">The style names of the shape.</param>
    /// <param name="inherited">The places the model's inherited value comes from, or <see langword="null"/> when nothing is known and every resolved value is declared.</param>
    /// <param name="properties">The properties to look at, or <see langword="null"/> for <see cref="StandardProperties"/>.</param>
    /// <returns>The declared values.</returns>
    /// <exception cref="ResourceLimitExceededException">A chain is longer than <see cref="OdpLimits.MaxStyleChainDepth"/> (PS0511).</exception>
    public OdfEmittedProperties Emit(OdfShapeStyleRefs refs, OdfStyleLayers? inherited, IReadOnlyList<OdfPropertySpec>? properties = null)
    {
        return ResolveLayers(refs).Emit(properties ?? s_standardProperties, inherited);
    }

    private static IReadOnlyList<OdfPropertySpec> BuildStandardProperties()
    {
        const OdfPropertyGroup Group = OdfPropertyGroup.Graphic;
        return
        [
            // Fill (FR-ODP-160 to FR-ODP-167).
            new(Group, OdfNamespace.Draw, "fill"),
            new(Group, OdfNamespace.Draw, "fill-color", OdfValueKind.Color),
            new(Group, OdfNamespace.Draw, "opacity", OdfValueKind.Percent),
            new(Group, OdfNamespace.Draw, "opacity-name"),
            new(Group, OdfNamespace.Draw, "fill-gradient-name"),
            new(Group, OdfNamespace.Draw, "gradient-step-count", OdfValueKind.Number),
            new(Group, OdfNamespace.Draw, "fill-hatch-name"),
            new(Group, OdfNamespace.Draw, "fill-hatch-solid", OdfValueKind.Boolean),
            new(Group, OdfNamespace.Draw, "fill-image-name"),
            new(Group, OdfNamespace.Style, "repeat"),
            new(Group, OdfNamespace.Draw, "fill-image-width", OdfValueKind.LengthOrPercent),
            new(Group, OdfNamespace.Draw, "fill-image-height", OdfValueKind.LengthOrPercent),
            new(Group, OdfNamespace.Draw, "fill-image-ref-point"),
            new(Group, OdfNamespace.Draw, "fill-image-ref-point-x", OdfValueKind.Percent),
            new(Group, OdfNamespace.Draw, "fill-image-ref-point-y", OdfValueKind.Percent),
            new(Group, OdfNamespace.Draw, "tile-repeat-offset"),
            new(Group, OdfNamespace.Draw, "fill-use-slide-background", OdfValueKind.Boolean),

            // Stroke and markers (FR-ODP-168 to FR-ODP-170).
            new(Group, OdfNamespace.Draw, "stroke"),
            new(Group, OdfNamespace.Draw, "stroke-dash"),
            new(Group, OdfNamespace.Svg, "stroke-width", OdfValueKind.Length),
            new(Group, OdfNamespace.Svg, "stroke-color", OdfValueKind.Color),
            new(Group, OdfNamespace.Svg, "stroke-opacity", OdfValueKind.Percent),
            new(Group, OdfNamespace.Draw, "stroke-linejoin"),
            new(Group, OdfNamespace.Svg, "stroke-linecap"),
            new(Group, OdfNamespace.Draw, "marker-start"),
            new(Group, OdfNamespace.Draw, "marker-end"),
            new(Group, OdfNamespace.Draw, "marker-start-width", OdfValueKind.Length),
            new(Group, OdfNamespace.Draw, "marker-end-width", OdfValueKind.Length),
            new(Group, OdfNamespace.Draw, "marker-start-center", OdfValueKind.Boolean),
            new(Group, OdfNamespace.Draw, "marker-end-center", OdfValueKind.Boolean),

            // Shadow, glow and soft edges (FR-ODP-172, FR-ODP-173).
            new(Group, OdfNamespace.Draw, "shadow"),
            new(Group, OdfNamespace.Draw, "shadow-offset-x", OdfValueKind.Length),
            new(Group, OdfNamespace.Draw, "shadow-offset-y", OdfValueKind.Length),
            new(Group, OdfNamespace.Draw, "shadow-color", OdfValueKind.Color),
            new(Group, OdfNamespace.Draw, "shadow-opacity", OdfValueKind.Percent),
            new(Group, OdfNamespace.Draw, "shadow-blur", OdfValueKind.Length),
            new(Group, OdfNamespace.Loext, "shadow-blur", OdfValueKind.Length),
            new(Group, OdfNamespace.Loext, "glow-radius", OdfValueKind.Length),
            new(Group, OdfNamespace.Loext, "glow-color", OdfValueKind.Color),
            new(Group, OdfNamespace.Loext, "glow-transparency", OdfValueKind.Percent),
            new(Group, OdfNamespace.Loext, "softedge-radius", OdfValueKind.Length),

            // Text area (FR-ODP-174) and frame limits (FR-ODP-125).
            new(Group, OdfNamespace.Draw, "textarea-horizontal-align"),
            new(Group, OdfNamespace.Draw, "textarea-vertical-align"),
            new(Group, OdfNamespace.Fo, "padding-left", OdfValueKind.Length),
            new(Group, OdfNamespace.Fo, "padding-right", OdfValueKind.Length),
            new(Group, OdfNamespace.Fo, "padding-top", OdfValueKind.Length),
            new(Group, OdfNamespace.Fo, "padding-bottom", OdfValueKind.Length),
            new(Group, OdfNamespace.Draw, "auto-grow-height", OdfValueKind.Boolean),
            new(Group, OdfNamespace.Draw, "auto-grow-width", OdfValueKind.Boolean),
            new(Group, OdfNamespace.Draw, "fit-to-size"),
            new(Group, OdfNamespace.Style, "shrink-to-fit", OdfValueKind.Boolean),
            new(Group, OdfNamespace.Fo, "wrap-option"),
            new(Group, OdfNamespace.Style, "writing-mode"),
            new(Group, OdfNamespace.Fo, "min-height", OdfValueKind.LengthOrPercent),
            new(Group, OdfNamespace.Fo, "min-width", OdfValueKind.LengthOrPercent),
            new(Group, OdfNamespace.Fo, "max-height", OdfValueKind.LengthOrPercent),
            new(Group, OdfNamespace.Fo, "max-width", OdfValueKind.LengthOrPercent),
            new(Group, OdfNamespace.Draw, "corner-radius", OdfValueKind.Length),
        ];
    }
}
