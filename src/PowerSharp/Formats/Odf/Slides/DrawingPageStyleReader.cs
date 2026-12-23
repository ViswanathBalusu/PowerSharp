// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Odf.Formatting;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formats.Odf.Slides;

/// <summary>Reads what the drawing-page style of a page, a notes page or a handout says about the page itself: the background and the display flags.</summary>
internal sealed class DrawingPageStyleReader
{
    private const string DrawingPageFamily = "drawing-page";

    private readonly OdfPartContext _part;
    private readonly OdfFillMapper _fills;

    /// <summary>Initializes the reader.</summary>
    /// <param name="part">The part that holds the pages.</param>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    public DrawingPageStyleReader(OdfPartContext part)
    {
        ArgumentNullException.ThrowIfNull(part);
        _part = part;
        _fills = new OdfFillMapper(part.Document);
    }

    /// <summary>Resolves the style of a page.</summary>
    /// <param name="styleName">The <c>draw:style-name</c>, or <see langword="null"/>.</param>
    /// <param name="location">Where the page is, or <see langword="null"/>.</param>
    /// <returns>The layers: the style, its parents and the default style.</returns>
    public OdfStyleLayers Resolve(string? styleName, DiagnosticLocation? location)
    {
        OdfReadContext document = _part.Document;
        var layers = OdfStyleLayers.Create(document.Resolver, document.Index);
        if (document.Resolver.TryFindReferenced(DrawingPageFamily, styleName, _part.Source, location, out OdfStyle style))
        {
            layers = layers.WithChain(style);
        }

        return layers.WithDefault(DrawingPageFamily);
    }

    /// <summary>Gives a page the background of its style.</summary>
    /// <param name="page">The page.</param>
    /// <param name="layers">The layers of its style.</param>
    /// <param name="size">The size of the page.</param>
    /// <param name="location">Where the page is, or <see langword="null"/>.</param>
    public void ApplyBackground(SlideBase page, OdfStyleLayers layers, Size2D size, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(layers);
        Fill? fill = _fills.Map(layers, OdfPropertyGroup.DrawingPage, _part.Source, location, size, element => OdfResourcePreservation.Preserve(_part, page, element));
        if (fill is not null and not NoFill)
        {
            page.Background.Properties = new BackgroundProperties(fill);
        }
        else if (!ReadFlag(layers, "background-visible", location))
        {
            // The master's background is not shown and the page has none of its own.
            page.Background.Properties = new BackgroundProperties(Fill.None);
        }
    }

    /// <summary>Reads a visibility flag of the page, which is true when nothing sets it.</summary>
    /// <param name="layers">The layers of the style of the page.</param>
    /// <param name="localName">The local name of the <c>presentation:</c> property.</param>
    /// <param name="location">Where the page is, or <see langword="null"/>.</param>
    /// <returns>The flag.</returns>
    public bool ReadFlag(OdfStyleLayers layers, string localName, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(layers);
        return !layers.TryResolve(new OdfPropertySpec(OdfPropertyGroup.DrawingPage, OdfNamespace.Presentation, localName, OdfValueKind.Boolean), out OdfEmittedValue value)
            || !OdfBoolean.TryRead(value.Value, _part.Scope, "presentation:" + localName, location, out bool flag)
            || flag;
    }
}
