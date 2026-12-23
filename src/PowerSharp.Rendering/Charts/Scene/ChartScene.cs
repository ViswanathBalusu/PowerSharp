// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using DiagnosticDescriptors = PowerSharp.Rendering.Diagnostics.DiagnosticDescriptors;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// What the elements of a chart are drawn with. All places are points from the corner of the chart. It offers shapes and text only, so that no chart kind can
/// draw an image of itself (FR-CHR-215).
/// </summary>
internal sealed class ChartScene
{
    private readonly ElementContext _element;
    private readonly Matrix3x2 _toPage;
    private readonly ChartElementPainter _painter;
    private readonly ChartTextEmitter _texts;
    private bool _isInShapes;

    internal ChartScene(ElementContext element, Matrix3x2 toPage, ChartRenderInput input, ChartFrameLayout layout, ChartTextMeasurer text, ChartRenderParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(element);
        _element = element;
        _toPage = toPage;
        _painter = new ChartElementPainter(element);
        _texts = new ChartTextEmitter(element, toPage);
        Input = input;
        Layout = layout;
        Text = text;
        Parameters = parameters;
    }

    internal ChartRenderInput Input { get; }

    internal ChartFrameLayout Layout { get; }

    /// <summary>Gets what measures texts before <see cref="Draw(ChartPlacedText)"/>.</summary>
    internal ChartTextMeasurer Text { get; }

    internal ChartRenderParameters Parameters { get; }

    /// <summary>Gets the formats of the points and the shared paths.</summary>
    internal ChartFormatCache Formats { get; } = new();

    internal CancellationToken CancellationToken => _element.Page.CancellationToken;

    /// <summary>Draws many shapes in one space, which saves two commands for each. No text can be drawn meanwhile.</summary>
    internal void DrawShapes(Action<ChartScene> draw)
    {
        ArgumentNullException.ThrowIfNull(draw);
        if (_isInShapes)
        {
            draw(this);
            return;
        }

        using BuilderScope space = _element.Builder.Transform(_toPage);
        _isInShapes = true;
        try
        {
            draw(this);
        }
        finally
        {
            _isInShapes = false;
        }
    }

    /// <summary>Draws a shape.</summary>
    internal void Paint(Path path, ChartElementStyle style, FillRule fillRule = FillRule.NonZero)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (style.IsEmpty)
        {
            return;
        }

        if (_isInShapes)
        {
            _painter.Paint(path, style, _toPage, fillRule);
            return;
        }

        using BuilderScope space = _element.Builder.Transform(_toPage);
        _painter.Paint(path, style, _toPage, fillRule);
    }

    /// <summary>Draws a shape around the origin at a place. Equal shapes share one path in the display list.</summary>
    internal void PaintAt(Path path, Vector2 position, ChartElementStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (style.IsEmpty)
        {
            return;
        }

        var place = Matrix3x2.CreateTranslation(position);
        using BuilderScope space = _element.Builder.Transform(_isInShapes ? place : place * _toPage);
        _painter.Paint(path, style, place * _toPage);
    }

    /// <summary>Paints a path that has a space of its own.</summary>
    /// <param name="path">The path.</param>
    /// <param name="toChart">From the space of the path to the chart.</param>
    /// <param name="style">The format; its lengths are those of the path.</param>
    internal void PaintIn(Path path, Matrix3x2 toChart, ChartElementStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (style.IsEmpty)
        {
            return;
        }

        using BuilderScope space = _element.Builder.Transform(_isInShapes ? toChart : toChart * _toPage);
        _painter.Paint(path, style, toChart * _toPage);
    }

    /// <summary>Gets the color that a declared one is on this page.</summary>
    internal ColorF Resolve(ColorSpec color)
    {
        return _element.Page.Colors.Resolve(color);
    }

    /// <summary>Gets the natural size of a picture in points, or <see langword="null"/> when it cannot be drawn.</summary>
    internal (double Width, double Height)? GetPictureSize(PictureFill picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        PageBuildState page = _element.Page;
        return ImageResourceFactory.Create(page, picture.Blip, new RectangleF(0, 0, 1, 1), page.Colors.Theme, elementRef: _element.Ref) is { DpiX: > 0, DpiY: > 0 } image
            ? (image.PixelSize.Width * 72 / image.DpiX, image.PixelSize.Height * 72 / image.DpiY)
            : null;
    }

    /// <summary>Draws the box of a text and the text in its middle.</summary>
    internal void Draw(ChartPlacedText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (_isInShapes)
        {
            throw new InvalidOperationException("Text is drawn outside of DrawShapes.");
        }

        Paint(ChartAreaLayout.GetOutline(text.Bounds), text.Style);
        if (ChartTagging.IsDrawn(text.Text.Input))
        {
            _texts.Emit(text.Text, text.Bounds);
        }
    }

    /// <summary>Reports a layout of the file that was changed (PS1704), once for each reason.</summary>
    internal void ReportNormalized(string reason)
    {
        _element.Page.ReportOnce(DiagnosticDescriptors.InvalidLayoutInputWasNormalized, _element.Ref + reason, _element.Ref, [new KeyValuePair<string, string>("reason", reason)]);
    }

    /// <summary>Reports that a trendline cannot be computed from its data (PS1703), once for the chart.</summary>
    internal void ReportUncomputedTrendline()
    {
        _element.Page.ReportOnce(DiagnosticDescriptors.TrendlineCouldNotBeComputed, _element.Ref, _element.Ref, []);
    }

    /// <summary>Reports that not all of the chart is drawn (PS1707), once for the chart.</summary>
    internal void ReportLimit()
    {
        _element.Page.ReportOnce(DiagnosticDescriptors.RenderingLimitOfSection82, _element.Ref, _element.Ref);
    }

    /// <summary>Clips what follows to a path of the chart until the scope is closed.</summary>
    internal void PushClip(Path path)
    {
        DisplayListBuilder builder = _element.Builder;

        // The clip is in the space of the page, as texts are.
        builder.PushClip(builder.AddPath(PathTransform.Transform(path, _toPage)));
    }

    /// <summary>Opens a scope that ends the clips in it.</summary>
    internal EmissionScope OpenScope()
    {
        return EmissionScope.Open(_element.Builder);
    }
}
