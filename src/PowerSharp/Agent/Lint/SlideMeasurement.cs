// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>
/// The measured layout of one slide (spec 38 FR-AIX-051), what <see cref="ILayoutMeasurement.MeasureSlide"/> returns: the page size and the
/// drawn elements, from back to front. All lengths are in points, with y growing downward (spec 03 section 3).
/// </summary>
/// <remarks>A measurement is immutable and safe to share between threads.</remarks>
public sealed class SlideMeasurement
{
    private readonly Dictionary<ElementRef, ElementMeasurement> _byRef;

    /// <summary>Creates a measurement.</summary>
    /// <param name="pageSize">The size of the slide, with a positive and finite width and height.</param>
    /// <param name="elements">The drawn elements from back to front, each ref at most once; <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageSize"/> is not positive and finite.</exception>
    /// <exception cref="ArgumentException"><paramref name="elements"/> contains <see langword="null"/>, or the same ref twice.</exception>
    public SlideMeasurement(SizeF pageSize, IReadOnlyList<ElementMeasurement>? elements = null)
    {
        if (!pageSize.IsFinite || pageSize.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize), pageSize, "The page size must be positive and finite.");
        }

        ElementMeasurement[] list = elements is null ? [] : [.. elements];
        _byRef = new Dictionary<ElementRef, ElementMeasurement>(list.Length);
        foreach (ElementMeasurement? element in list)
        {
            if (element is null)
            {
                throw new ArgumentException("The elements must not contain null.", nameof(elements));
            }

            if (!_byRef.TryAdd(element.Ref, element))
            {
                throw new ArgumentException("The element " + element.Ref.ToString() + " is measured twice.", nameof(elements));
            }
        }

        PageSize = pageSize;
        Elements = list.AsReadOnly();
    }

    /// <summary>Gets the size of the slide in points.</summary>
    public SizeF PageSize { get; }

    /// <summary>Gets the drawn elements from back to front, so that a later element is drawn over an earlier one.</summary>
    public IReadOnlyList<ElementMeasurement> Elements { get; }

    /// <summary>Looks up an element by its ref.</summary>
    /// <param name="element">The canonical ref of the element, without a text range.</param>
    /// <param name="measurement">The measurement, or <see langword="null"/> when the element was not drawn or its measurement failed.</param>
    /// <returns><see langword="true"/> when the element was measured.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
    public bool TryFind(ElementRef element, [NotNullWhen(true)] out ElementMeasurement? measurement)
    {
        ArgumentNullException.ThrowIfNull(element);
        return _byRef.TryGetValue(element, out measurement);
    }
}

/// <summary>
/// The measured layout of one drawn element of a slide: its bounds and, for an element with text or a picture, what PSL3820 to PSL3827
/// need of it.
/// </summary>
/// <remarks>An element measurement is immutable.</remarks>
public sealed class ElementMeasurement
{
    /// <summary>Creates a measurement.</summary>
    /// <param name="element">The canonical ref of the element, without a text range.</param>
    /// <param name="geometryBounds">The bounds of the shape's geometry after its transform, in slide points.</param>
    /// <param name="visualBounds">The bounds of everything the element draws, outline, arrowheads and effects included, in slide points.</param>
    /// <param name="offPageFraction">The fraction of the area of <paramref name="visualBounds"/> that lies outside the slide, from 0 to 1.</param>
    /// <param name="text">The measured text, or <see langword="null"/> when the element draws none.</param>
    /// <param name="picture">The measured picture, or <see langword="null"/> when the element is not a picture.</param>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="element"/> has a text range.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A rectangle is not finite, or <paramref name="offPageFraction"/> is not a number from 0 to 1.
    /// </exception>
    public ElementMeasurement(
        ElementRef element,
        RectangleF geometryBounds,
        RectangleF visualBounds,
        double offPageFraction,
        TextMeasurement? text = null,
        PictureMeasurement? picture = null)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.Range is not null)
        {
            throw new ArgumentException("The ref of an element has no text range; the ranges belong to the runs of its text.", nameof(element));
        }

        LayoutChecks.Finite(geometryBounds, nameof(geometryBounds));
        LayoutChecks.Finite(visualBounds, nameof(visualBounds));
        if (!(offPageFraction >= 0 && offPageFraction <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(offPageFraction), offPageFraction, "The fraction must be a number from 0 to 1.");
        }

        Ref = element;
        GeometryBounds = geometryBounds;
        VisualBounds = visualBounds;
        OffPageFraction = offPageFraction;
        Text = text;
        Picture = picture;
    }

    /// <summary>Gets the canonical ref of the element, for example <c>slide:257/shape:4</c>.</summary>
    public ElementRef Ref { get; }

    /// <summary>Gets the bounds of the shape's geometry after its transform, in slide points.</summary>
    public RectangleF GeometryBounds { get; }

    /// <summary>Gets the bounds of everything the element draws, outline, arrowheads and effects included, in slide points.</summary>
    public RectangleF VisualBounds { get; }

    /// <summary>Gets the fraction of the area of <see cref="VisualBounds"/> that lies outside the slide, from 0 to 1.</summary>
    public double OffPageFraction { get; }

    /// <summary>Gets the measured text, or <see langword="null"/> when the element draws none. Chart text is not measured here.</summary>
    public TextMeasurement? Text { get; }

    /// <summary>Gets the measured picture, or <see langword="null"/> when the element is not a picture.</summary>
    public PictureMeasurement? Picture { get; }
}

/// <summary>The measured text of a shape: how much of it fits, and the effective size, weight, color and background of its runs.</summary>
/// <remarks>A text measurement is immutable.</remarks>
public sealed class TextMeasurement
{
    /// <summary>Creates a measurement.</summary>
    /// <param name="contentBounds">The bounds of the laid-out text, in slide points.</param>
    /// <param name="availableBounds">The bounds the text may fill: the text rectangle of the shape inside its insets, in slide points.</param>
    /// <param name="overflowPoints">How far the text extends beyond <paramref name="availableBounds"/>, in points, 0 when it fits.</param>
    /// <param name="overflowLines">How many lines do not fit, 0 when the text fits.</param>
    /// <param name="lineCount">The number of lines.</param>
    /// <param name="fontScaleApplied">The scale that autofit applied to the font sizes, above 0 and at most 1; 1 when none.</param>
    /// <param name="runs">The runs with their effective values, in text order; <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A rectangle is not finite, <paramref name="overflowPoints"/> is negative or not finite, a count is negative, or
    /// <paramref name="fontScaleApplied"/> is not above 0 and at most 1.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="runs"/> contains <see langword="null"/>.</exception>
    public TextMeasurement(
        RectangleF contentBounds,
        RectangleF availableBounds,
        double overflowPoints,
        int overflowLines,
        int lineCount,
        double fontScaleApplied = 1,
        IReadOnlyList<TextRunMeasurement>? runs = null)
    {
        LayoutChecks.Finite(contentBounds, nameof(contentBounds));
        LayoutChecks.Finite(availableBounds, nameof(availableBounds));
        if (!(double.IsFinite(overflowPoints) && overflowPoints >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(overflowPoints), overflowPoints, "The overflow must be a finite number that is not negative.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(overflowLines);
        ArgumentOutOfRangeException.ThrowIfNegative(lineCount);
        if (!(fontScaleApplied > 0 && fontScaleApplied <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(fontScaleApplied), fontScaleApplied, "The scale must be above 0 and at most 1.");
        }

        TextRunMeasurement[] list = runs is null ? [] : [.. runs];
        if (Array.IndexOf(list, null) >= 0)
        {
            throw new ArgumentException("The runs must not contain null.", nameof(runs));
        }

        ContentBounds = contentBounds;
        AvailableBounds = availableBounds;
        OverflowPoints = overflowPoints;
        OverflowLines = overflowLines;
        LineCount = lineCount;
        FontScaleApplied = fontScaleApplied;
        Runs = list.AsReadOnly();
    }

    /// <summary>Gets the bounds of the laid-out text in slide points.</summary>
    public RectangleF ContentBounds { get; }

    /// <summary>Gets the bounds the text may fill, the text rectangle of the shape inside its insets, in slide points.</summary>
    public RectangleF AvailableBounds { get; }

    /// <summary>Gets how far the text extends beyond <see cref="AvailableBounds"/>, in points; 0 when it fits.</summary>
    public double OverflowPoints { get; }

    /// <summary>Gets how many lines do not fit; 0 when the text fits.</summary>
    public int OverflowLines { get; }

    /// <summary>Gets the number of lines of the laid-out text.</summary>
    public int LineCount { get; }

    /// <summary>Gets the scale that autofit applied to the font sizes, above 0 and at most 1; 1 when none was applied.</summary>
    public double FontScaleApplied { get; }

    /// <summary>
    /// Gets the runs with their effective values, in text order: one entry for each maximal range of text that has the same size, weight,
    /// color and backgrounds.
    /// </summary>
    public IReadOnlyList<TextRunMeasurement> Runs { get; }
}

/// <summary>A range of text with one effective size, weight, color and background, which the contrast and size rules (PSL3823, PSL3824) check.</summary>
/// <remarks>A run measurement is immutable.</remarks>
public sealed class TextRunMeasurement
{
    /// <summary>Creates a measurement.</summary>
    /// <param name="element">The ref of the text range, for example <c>slide:257/shape:4/text@10..25</c>.</param>
    /// <param name="fontSizePoints">The font size in points as it is drawn, with the autofit scale applied; above 0.</param>
    /// <param name="isBold">Whether the text is drawn bold.</param>
    /// <param name="color">The text color as it is drawn, with its alpha.</param>
    /// <param name="backgrounds">
    /// The effective background colors behind the text, at least one, sampled where the background varies, in a fixed order; their alpha is
    /// ignored.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> or <paramref name="backgrounds"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="element"/> has no text range, or <paramref name="backgrounds"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontSizePoints"/> is not a finite number above 0.</exception>
    public TextRunMeasurement(ElementRef element, double fontSizePoints, bool isBold, ColorF color, IReadOnlyList<ColorF> backgrounds)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(backgrounds);
        if (element.Range is null)
        {
            throw new ArgumentException("The ref of a run has a text range, as in slide:257/shape:4/text@10..25.", nameof(element));
        }

        if (!(double.IsFinite(fontSizePoints) && fontSizePoints > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(fontSizePoints), fontSizePoints, "The font size must be a finite number above 0.");
        }

        if (backgrounds.Count == 0)
        {
            throw new ArgumentException("A run has at least one background color.", nameof(backgrounds));
        }

        Ref = element;
        FontSizePoints = fontSizePoints;
        IsBold = isBold;
        Color = color;
        ColorF[] samples = [.. backgrounds];
        Backgrounds = samples.AsReadOnly();
    }

    /// <summary>Gets the ref of the text range, for example <c>slide:257/shape:4/text@10..25</c>.</summary>
    public ElementRef Ref { get; }

    /// <summary>Gets the font size in points as it is drawn, with the autofit scale applied.</summary>
    public double FontSizePoints { get; }

    /// <summary>Gets a value indicating whether the text is drawn bold.</summary>
    public bool IsBold { get; }

    /// <summary>Gets the text color as it is drawn, with its alpha.</summary>
    public ColorF Color { get; }

    /// <summary>Gets the effective background colors behind the text, at least one; their alpha is ignored.</summary>
    public IReadOnlyList<ColorF> Backgrounds { get; }
}

/// <summary>What the picture rules (PSL3826, PSL3827) need of a picture: the size it is drawn at and the pixels it shows.</summary>
/// <remarks>A picture measurement is immutable.</remarks>
public sealed class PictureMeasurement
{
    /// <summary>Creates a measurement.</summary>
    /// <param name="destination">The size the visible part of the picture is drawn at, before rotation, in points; positive and finite.</param>
    /// <param name="sourcePixelWidth">The width in pixels of the part of the source image that is shown, after cropping; at least 1.</param>
    /// <param name="sourcePixelHeight">The height in pixels of the part of the source image that is shown, after cropping; at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="destination"/> is not positive and finite, or a pixel count is below 1.
    /// </exception>
    public PictureMeasurement(SizeF destination, int sourcePixelWidth, int sourcePixelHeight)
    {
        if (!destination.IsFinite || destination.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(destination), destination, "The destination size must be positive and finite.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(sourcePixelWidth, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(sourcePixelHeight, 1);
        Destination = destination;
        SourcePixelWidth = sourcePixelWidth;
        SourcePixelHeight = sourcePixelHeight;
    }

    /// <summary>Gets the size the visible part of the picture is drawn at, before rotation, in points.</summary>
    public SizeF Destination { get; }

    /// <summary>Gets the width in pixels of the part of the source image that is shown, after cropping.</summary>
    public int SourcePixelWidth { get; }

    /// <summary>Gets the height in pixels of the part of the source image that is shown, after cropping.</summary>
    public int SourcePixelHeight { get; }
}

/// <summary>Argument checks shared by the measurement types.</summary>
internal static class LayoutChecks
{
    /// <summary>Throws when a rectangle is not finite.</summary>
    /// <param name="rectangle">The rectangle.</param>
    /// <param name="name">The parameter name.</param>
    internal static void Finite(RectangleF rectangle, string name)
    {
        if (!rectangle.IsFinite)
        {
            throw new ArgumentOutOfRangeException(name, rectangle, "The rectangle must be finite.");
        }
    }
}
