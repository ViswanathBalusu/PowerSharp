// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Graphics;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering;

#pragma warning disable RS0026 // Spec 24 section 3.3: the overloads for slides and shapes both take optional options and differ in the type of the first argument.

/// <summary>Pictures of parts of a presentation (spec 24 section 4.6).</summary>
public static class RenderingExtensions
{
    /// <summary>
    /// Makes <see cref="BoundsKind.Visual"/> bounds of the shapes of a presentation include what is drawn outside of their boxes: lines, arrowheads and effects
    /// (FR-SHP-056, FR-FMT-134). Without this call they are the bounds of the turned boxes, because the core library does not draw.
    /// </summary>
    /// <param name="presentation">The presentation. A second call for it does nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <example>
    /// <code>presentation.UseVisualExtents();
    /// Rect2D bounds = shape.GetSlideBounds(BoundsKind.Visual);</code>
    /// </example>
    public static void UseVisualExtents(this Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        presentation.RegisterVisualExtentProvider(FormattingExtentProvider.Instance);
    }

    /// <summary>Renders a small picture of a slide (FR-SCN-384).</summary>
    /// <param name="slide">The slide, in a presentation. A hidden slide is rendered too.</param>
    /// <param name="maxLongEdge">The width of a landscape and the height of a portrait picture in pixels. The other side follows from the shape of the slide and is at least 1.</param>
    /// <param name="cancellationToken">A token that cancels the rendering.</param>
    /// <returns>The picture. The caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="slide"/> is not in a presentation.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxLongEdge"/> is below 1.</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <example>
    /// <code>using RenderedImage image = presentation.Slides[0].RenderThumbnail(320);
    /// image.Save("slide1.png");</code>
    /// </example>
    public static RenderedImage RenderThumbnail(this Slide slide, int maxLongEdge = 256, CancellationToken cancellationToken = default)
    {
        return ThumbnailRenderer.Render(slide, maxLongEdge, fonts: null, cancellationToken);
    }

    /// <summary>Builds the drawing commands of a slide (FR-SCN-490).</summary>
    /// <param name="slide">The slide, in a presentation. A hidden slide is built too.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">A token that cancels the build.</param>
    /// <returns>The commands of the page, in points.</returns>
    /// <remarks>Create one <see cref="RenderSession"/> for several pages; it shares what they have in common.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="slide"/> is not in a presentation.</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static DisplayList BuildDisplayList(this Slide slide, RenderOptions? options = null, CancellationToken cancellationToken = default)
    {
        return BuildScene(slide, options, cancellationToken).DisplayList;
    }

    /// <summary>Builds the page of a slide: its drawing commands and where its elements are (FR-SCN-490).</summary>
    /// <param name="slide">The slide, in a presentation. A hidden slide is built too.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">A token that cancels the build.</param>
    /// <returns>The page.</returns>
    /// <remarks>Create one <see cref="RenderSession"/> for several pages; it shares what they have in common.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="slide"/> is not in a presentation.</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static ScenePage BuildScene(this Slide slide, RenderOptions? options = null, CancellationToken cancellationToken = default)
    {
        (Presentation presentation, PageRef page) = SlidePages.Find(slide);
        using var session = RenderSession.Create(presentation, options);
        return session.BuildPage(page, cancellationToken);
    }

    /// <summary>Renders a slide to an image (FR-SCN-491).</summary>
    /// <param name="slide">The slide, in a presentation. A hidden slide is rendered too.</param>
    /// <param name="options">The size, colors and backend of the image, or <see langword="null"/> for the defaults: 96 dots per inch.</param>
    /// <param name="render">How the page is built, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">A token that cancels the rendering.</param>
    /// <returns>The image. The caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="slide"/> is not in a presentation, or an option is invalid.</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <example>
    /// <code>using RenderedImage image = presentation.Slides[0].RenderToImage(new RasterOptions { Width = 1920 });
    /// image.Save("slide1.png");</code>
    /// </example>
    public static RenderedImage RenderToImage(this Slide slide, RasterOptions? options = null, RenderOptions? render = null, CancellationToken cancellationToken = default)
    {
        (Presentation presentation, PageRef page) = SlidePages.Find(slide);
        RasterOptions raster = options ?? new RasterOptions();
        raster.Validate();
        RenderOptions scene = render ?? new RenderOptions();
        if (scene.Cache is not null && CachingRenderer.Allows(raster))
        {
            return CachingRenderer.RenderImage(presentation, slide, page, raster, scene, fonts: null, cancellationToken);
        }

        using var dispatch = new RasterDispatch(presentation, raster, scene);
        return dispatch.Render(page, cancellationToken);
    }

    /// <summary>Builds the drawing commands of one shape and the shapes in it (FR-SCN-495).</summary>
    /// <param name="shape">The shape, on a slide, layout or master of a presentation. A hidden shape is built too.</param>
    /// <param name="options">What the page shows, or <see langword="null"/> for the defaults: the shape with its line and effects, without a background.</param>
    /// <param name="render">How the page is built, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">A token that cancels the build.</param>
    /// <returns>The commands of the page, in points.</returns>
    /// <remarks>Use <see cref="RenderSession.BuildShapePage"/> for several shapes.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="shape"/> is not on a slide, layout or master of a presentation, or an option is invalid.</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static DisplayList BuildDisplayList(this Shape shape, ShapePageOptions? options = null, RenderOptions? render = null, CancellationToken cancellationToken = default)
    {
        return BuildScene(shape, options, render, cancellationToken).DisplayList;
    }

    /// <summary>Builds the page of one shape and the shapes in it: its drawing commands and where its elements are (FR-SCN-495).</summary>
    /// <param name="shape">The shape, on a slide, layout or master of a presentation. A hidden shape is built too.</param>
    /// <param name="options">What the page shows, or <see langword="null"/> for the defaults: the shape with its line and effects, without a background.</param>
    /// <param name="render">How the page is built, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">A token that cancels the build.</param>
    /// <returns>The page.</returns>
    /// <remarks>Use <see cref="RenderSession.BuildShapePage"/> for several shapes.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="shape"/> is not on a slide, layout or master of a presentation, or an option is invalid.</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static ScenePage BuildScene(this Shape shape, ShapePageOptions? options = null, RenderOptions? render = null, CancellationToken cancellationToken = default)
    {
        (Presentation presentation, ElementRef reference) = SlidePages.Find(shape);
        using var session = RenderSession.Create(presentation, render);
        return session.BuildShapePage(reference, options, cancellationToken);
    }

    /// <summary>Renders one shape and the shapes in it to an image, which is transparent around them (FR-SCN-491).</summary>
    /// <param name="shape">The shape, on a slide, layout or master of a presentation. A hidden shape is rendered too.</param>
    /// <param name="options">What the image shows and its size, or <see langword="null"/> for the defaults: the bounds of the outline at 96 dots per inch.</param>
    /// <param name="render">How the page is built, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">A token that cancels the rendering.</param>
    /// <returns>The image. The caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="shape"/> is not on a slide, layout or master of a presentation, or an option is invalid.</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <example>
    /// <code>var options = new ShapeImageOptions(ShapeImageBounds.Appearance, Raster: new RasterOptions { Width = 400 });
    /// using RenderedImage image = shape.RenderToImage(options);
    /// image.Save("shape.png");</code>
    /// </example>
    public static RenderedImage RenderToImage(this Shape shape, ShapeImageOptions? options = null, RenderOptions? render = null, CancellationToken cancellationToken = default)
    {
        (Presentation presentation, ElementRef reference) = SlidePages.Find(shape);
        ShapeImageOptions used = options ?? new ShapeImageOptions();
        RasterOptions raster = used.Raster ?? new RasterOptions();
        raster.Validate();
        using var dispatch = new RasterDispatch(presentation, raster, render ?? new RenderOptions());
        return dispatch.Render(dispatch.Session.BuildShapePage(reference, new ShapePageOptions(used.Bounds, used.IncludeBackground), cancellationToken), cancellationToken);
    }

    /// <summary>Renders one paragraph of a text to an image, which is transparent around the text (FR-SCN-386).</summary>
    /// <param name="paragraph">The paragraph, in the text of a shape or of a table cell on a slide, layout or master of a presentation.</param>
    /// <param name="options">The size, colors and backend of the image, or <see langword="null"/> for the defaults: 96 dots per inch.</param>
    /// <param name="render">How the page is built, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">A token that cancels the rendering.</param>
    /// <returns>The image. The caller disposes it.</returns>
    /// <remarks>
    /// The image shows the lines of the paragraph as on the slide, with its bullet, highlights and underlines. It is as large as the boxes of its lines, and the lines are
    /// level also when the shape or its text is turned.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="paragraph"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="paragraph"/> is not in the text of a shape or table cell of a presentation, or an option is invalid.</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <example>
    /// <code>using RenderedImage image = shape.TextBody!.Paragraphs[1].RenderToImage(new RasterOptions { Dpi = 192 });
    /// image.Save("paragraph.png");</code>
    /// </example>
    public static RenderedImage RenderToImage(this Paragraph paragraph, RasterOptions? options = null, RenderOptions? render = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        Shape shape = ParagraphImageBuilder.FindShape(paragraph)
            ?? throw new ArgumentException("The paragraph is not in the text of a shape or table cell.", nameof(paragraph));
        (Presentation presentation, ElementRef reference) = SlidePages.Find(shape);
        RasterOptions raster = options ?? new RasterOptions();
        raster.Validate();

        // An image has no logical structure.
        using var dispatch = new RasterDispatch(presentation, raster, (render ?? new RenderOptions()) with { Structure = StructureMode.None });
        return dispatch.Render(dispatch.Session.BuildParagraphPage(reference, paragraph, cancellationToken), cancellationToken);
    }

    /// <summary>
    /// Renders pages to images, one after the other as they are asked for (FR-SCN-492). <see cref="RenderOptions.PageLayout"/> tells whether they are slides, notes pages
    /// or handouts.
    /// </summary>
    /// <remarks>
    /// Nothing is rendered before the first image is asked for. Up to <see cref="RenderOptions.MaxDegreeOfParallelism"/> pages are built ahead. The presentation must not
    /// change until the enumeration ends.
    /// </remarks>
    /// <param name="presentation">The presentation.</param>
    /// <param name="selection">The slides. Hidden ones are left out unless the selection or <paramref name="render"/> includes them.</param>
    /// <param name="options">The size, colors and backend of the images, or <see langword="null"/> for the defaults: 96 dots per inch.</param>
    /// <param name="render">How the pages are built, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">A token that cancels the rendering.</param>
    /// <returns>The images in the order of the pages. The caller disposes each of them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="selection"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is invalid.</exception>
    /// <example>
    /// <code>var notes = new RenderOptions { PageLayout = new NotesPageLayout() };
    /// foreach (RenderedImage image in presentation.RenderPages(PageSelection.AllSlides, render: notes))
    /// {
    ///     using (image)
    ///     {
    ///         image.Save($"notes{++number}.png");
    ///     }
    /// }</code>
    /// </example>
    public static IEnumerable<RenderedImage> RenderPages(
        this Presentation presentation, PageSelection selection, RasterOptions? options = null, RenderOptions? render = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(selection);
        RasterOptions raster = options ?? new RasterOptions();
        raster.Validate();
        return RenderEach(presentation, selection, raster, render ?? new RenderOptions(), cancellationToken);
    }

    private static IEnumerable<RenderedImage> RenderEach(Presentation presentation, PageSelection selection, RasterOptions raster, RenderOptions render, CancellationToken ct)
    {
        using var dispatch = new RasterDispatch(presentation, raster, render);
        RenderSession session = dispatch.Session;
        foreach (ScenePage page in session.BuildPages(session.ListPages(selection, ct), session.Options.MaxDegreeOfParallelism, ct))
        {
            yield return dispatch.Render(page, ct);
        }
    }
}
