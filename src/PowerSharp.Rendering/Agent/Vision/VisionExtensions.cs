// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Vision;

/// <summary>Pictures for models that see (spec 38 section 8).</summary>
public static class VisionExtensions
{
    /// <summary>
    /// Renders a slide as large as the pixel budget allows, with a numbered badge on each element and a map from the numbers to refs (FR-AIX-060).
    /// </summary>
    /// <remarks>
    /// The same slide, options and fonts always give the same image. A hidden slide is rendered too. Without <see cref="VisionRenderOptions.Marks"/> the
    /// image is the plain slide and the map is the same but for the badges.
    /// </remarks>
    /// <param name="slide">The slide, in a presentation, which must not change during the call.</param>
    /// <param name="options">The options, or <see langword="null"/> for a PNG image with marks on the top-level shapes.</param>
    /// <param name="cancellationToken">A token that cancels the rendering.</param>
    /// <returns>The image.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="slide"/> is not in a presentation, an option is invalid, or the slide does not draw the element of <see cref="VisionRenderOptions.Crop"/>.
    /// </exception>
    /// <exception cref="ChartElementException">
    /// <see cref="VisionRenderOptions.Crop"/> names a part of a chart that the chart does not draw (<c>PSA1701</c>) or cannot have (<c>PSA1702</c>).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <example>
    /// <code>VisionImage image = slide.RenderForVision();
    /// File.WriteAllBytes("slide.png", image.Data.Span);
    /// ElementRef third = image.Marks.Entries[2].Ref;</code>
    /// </example>
    public static VisionImage RenderForVision(this Slide slide, VisionRenderOptions? options = null, CancellationToken cancellationToken = default)
    {
        return VisionRenderer.Render(slide, options ?? new VisionRenderOptions(), fonts: null, cancellationToken);
    }

    /// <summary>Renders a slide with the fonts of a host.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="options">The options.</param>
    /// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
    /// <param name="cancellationToken">A token that cancels the rendering.</param>
    internal static VisionImage RenderForVision(this Slide slide, VisionRenderOptions options, IFontProvider? fonts, CancellationToken cancellationToken)
    {
        return VisionRenderer.Render(slide, options, fonts, cancellationToken);
    }

    /// <summary>Renders many slides into one image, each with its number and ref, to look over a deck at little cost (FR-AIX-174).</summary>
    /// <param name="presentation">The presentation, which must not change during the call.</param>
    /// <param name="options">The options, or <see langword="null"/> for all slides that are not hidden.</param>
    /// <param name="cancellationToken">A token that cancels the rendering.</param>
    /// <returns>The sheet.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// An option is invalid, no slide is selected, or the budget leaves less than <see cref="ContactSheet.MinSlideWidth"/> pixels for a slide.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static ContactSheet RenderContactSheet(this Presentation presentation, ContactSheetOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return ContactSheetRenderer.Render(presentation, options ?? new ContactSheetOptions(), fonts: null, cancellationToken);
    }

    /// <summary>
    /// Renders the settled state of every click step of a slide into one image, each labelled with its step and with its own map from mark numbers to refs
    /// (FR-ANI-955).
    /// </summary>
    /// <param name="slide">The slide, in a presentation, which must not change during the call.</param>
    /// <param name="options">The options, or <see langword="null"/> for a PNG image with marks on the top-level shapes.</param>
    /// <param name="cancellationToken">A token that cancels the rendering.</param>
    /// <returns>The sheet; a slide without clicks has the one step 0.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="slide"/> is not in a presentation, an option is invalid, or the budget leaves less than <see cref="ContactSheet.MinSlideWidth"/> pixels for a step.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static StepSheet RenderStepSheet(this Slide slide, StepSheetOptions? options = null, CancellationToken cancellationToken = default)
    {
        return StepSheetRenderer.Render(slide, options ?? new StepSheetOptions(), fonts: null, cancellationToken);
    }

    /// <summary>Compares two images of a slide, outlines what changed and lists the shapes that changed (FR-AIX-175).</summary>
    /// <remarks>
    /// Take the first image before an edit and the second after it, both without marks and with the same options. A shape is listed when the model of it changed,
    /// also when nothing of that is visible; what a layout or theme changes is outlined and lists no shape.
    /// </remarks>
    /// <param name="before">The earlier image, made with <see cref="VisionRenderOptions.Marks"/> off.</param>
    /// <param name="after">The later image, made with <see cref="VisionRenderOptions.Marks"/> off.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The comparison.</returns>
    /// <exception cref="ArgumentNullException">An image is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An image has marks or is a contact sheet, the images show different regions or sizes, or an option is invalid.</exception>
    /// <example>
    /// <code>var plain = new VisionRenderOptions { Marks = false };
    /// VisionImage before = slide.RenderForVision(plain);
    /// _ = presentation.Apply(operations);
    /// VisionDiff diff = before.RenderDiff(slide.RenderForVision(plain));</code>
    /// </example>
    public static VisionDiff RenderDiff(this VisionImage before, VisionImage after, VisionDiffOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        return DiffRenderer.Compare(before, after, options ?? new VisionDiffOptions());
    }
}
