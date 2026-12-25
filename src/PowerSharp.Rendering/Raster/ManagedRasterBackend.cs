// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Text;

namespace PowerSharp.Rendering.Raster;

/// <summary>
/// The managed rasterizer: the reference implementation of the raster semantics of spec 03 section 6, which draws display lists into
/// pooled premultiplied surfaces and renders raster islands for vector backends (spec 25, FR-RAS-001).
/// </summary>
/// <remarks>
/// <para>
/// The backend declares every <see cref="BackendCapabilities"/> flag, so the fallback planner leaves every construct as it is for
/// raster output (FR-RAS-001).
/// </para>
/// <para>
/// Layers, blend modes and composite operators follow the W3C Recommendation Compositing and Blending Level 1; groups that are isolated or knock out, and soft masks, follow the
/// transparency model of ISO 32000-2, clause 11. Colours are blended in sRGB with premultiplied alpha and 8 bits for each channel. The same page and options give the same bytes on
/// every platform and at every degree of parallelism.
/// </para>
/// <para>
/// Lengths of a page are points (1/72 inch), sizes of images are pixels, and a page is drawn at <c>dots per inch ÷ 72</c> pixels for each point. The diagnostics are <c>PS2501</c> (size
/// reduced), <c>PS2502</c> (layer or effect limit), <c>PS2503</c> (geometry that is not finite left out), <c>PS2504</c> (image not decoded), <c>PS2505</c> (alpha flattened) and
/// <c>PS2508</c> (pixel format changed); they go to <see cref="RasterBackendOptions.Diagnostics"/>.
/// </para>
/// <para>
/// An instance holds no state between pages other than the document that is open and the glyph masks, so the <c>Render</c> methods can run on
/// several threads at once.
/// </para>
/// </remarks>
#pragma warning disable CA1001 // The managed engine holds managed memory only; its Dispose does nothing.
public sealed class ManagedRasterBackend : IDisplayListBackend, IRasterIslandRenderer, IDisplayListRasterizer
#pragma warning restore CA1001
{
    // Every flag that the rasterizer draws natively; the list is explicit so that a flag that is added to the enum is a decision here
    // and not a silent claim.
    private const BackendCapabilities Supported =
        BackendCapabilities.BlendModes
        | BackendCapabilities.SoftMasks
        | BackendCapabilities.Effects
        | BackendCapabilities.RectGradients
        | BackendCapabilities.ShapeGradients
        | BackendCapabilities.PatternPaint
        | BackendCapabilities.ImageTiling
        | BackendCapabilities.TextAsGlyphs
        | BackendCapabilities.Links
        | BackendCapabilities.StructureTags
        | BackendCapabilities.Isolation
        | BackendCapabilities.SweepGradients
        | BackendCapabilities.CompositeOperators;

    private readonly ManagedRasterEngine _engine;
    private int _documentOpen;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="options">The limits, budget, materializer, diagnostics sink and glyph cache budget, or <see langword="null"/> for <see cref="RasterBackendOptions.Default"/>.</param>
    /// <exception cref="ArgumentException">The options are invalid (<see cref="RasterBackendOptions.Validate"/>).</exception>
    public ManagedRasterBackend(RasterBackendOptions? options = null)
    {
        RasterBackendOptions resolved = options ?? RasterBackendOptions.Default;
        resolved.Validate();
        Options = resolved;
        _engine = new ManagedRasterEngine(resolved);
    }

    /// <summary>Gets the constructs that the rasterizer draws natively: every <see cref="BackendCapabilities"/> flag.</summary>
    public BackendCapabilities Capabilities => Supported;

    /// <summary>Gets the validated options of the backend.</summary>
    internal RasterBackendOptions Options { get; }

    /// <summary>Gets the compositing kernels of this instance, chosen once from <see cref="RasterBackendOptions.ForcedSimdWidth"/> (FR-RAS-046).</summary>
    internal RasterSimd Simd => _engine.Simd;

    /// <summary>
    /// Gets the glyph coverage mask cache of this instance, sized by <see cref="RasterBackendOptions.GlyphCacheBytes"/> and shared by every
    /// render of the instance, on any thread (FR-RAS-093, T25.10.05).
    /// </summary>
    internal GlyphMaskCache GlyphMasks => _engine.GlyphMasks;

    /// <summary>Starts a document. A document that was left open by a failed render is abandoned.</summary>
    /// <param name="info">The document properties; the rasterizer renders pages independently and uses none of them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="info"/> is <see langword="null"/>.</exception>
    public void BeginDocument(DocumentInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        Volatile.Write(ref _documentOpen, 1);
    }

    /// <summary>Renders the next page of the document with <see cref="RasterBackendOptions.PageOptions"/> and gives it to <see cref="RasterBackendOptions.PageSink"/>.</summary>
    /// <param name="page">The page, already rewritten for <see cref="Capabilities"/>.</param>
    /// <param name="ct">The token that stops the render.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No document was begun, or the options have no page sink.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public void RenderPage(DisplayList page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (Volatile.Read(ref _documentOpen) == 0)
        {
            throw new InvalidOperationException("No document is open; call BeginDocument before RenderPage.");
        }

        ct.ThrowIfCancellationRequested();
        Action<RenderedImage> sink = Options.PageSink
            ?? throw new InvalidOperationException("The pages of a document go to RasterBackendOptions.PageSink, which is not set.");
        sink(Render(page, Options.PageOptions, ct));
    }

    /// <summary>Renders a page to an image. No document has to be open.</summary>
    /// <param name="page">The page.</param>
    /// <param name="options">The size, format and colours of the image, or <see langword="null"/> for a PNG at 96 dots per inch.</param>
    /// <param name="ct">The token that stops the render.</param>
    /// <returns>The image; the caller disposes it.</returns>
    /// <remarks><see cref="RasterOptions.Backend"/> and <see cref="RasterOptions.BackendOptions"/> are not used: this is the managed backend, with the options that it was created with.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option or the page is invalid.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">A limit whose action is to fail was exceeded.</exception>
    public RenderedImage Render(DisplayList page, RasterOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        return RasterPipeline.Render(page, options ?? new RasterOptions(), _engine, Options, presentationVersion: 0, ct);
    }

    /// <summary>Draws a page into a premultiplied image of a given size that starts transparent; the background colour of the page is not drawn.</summary>
    /// <param name="list">The page, which is stretched to the size.</param>
    /// <param name="size">The size of the image in pixels, at least 1 × 1.</param>
    /// <param name="ct">The token that stops the render.</param>
    /// <returns>The image, <see cref="PixelFormat.Rgba32Premultiplied"/>; the caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="list"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="size"/> has a side below 1, or the page is invalid.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The size is above a limit; it is never reduced.</exception>
    public RasterImage Rasterize(DisplayList list, PixelSize size, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(list);
        return RasterPipeline.Rasterize(list, size, _engine, Options, ct);
    }

    /// <summary>Finishes the document.</summary>
    /// <exception cref="InvalidOperationException">No document was begun.</exception>
    public void EndDocument()
    {
        if (Interlocked.Exchange(ref _documentOpen, 0) == 0)
        {
            throw new InvalidOperationException("No document is open; call BeginDocument before EndDocument.");
        }
    }

    /// <summary>
    /// Renders a raster island for a vector backend: the commands of the request, within its bounds snapped to the pixel grid of its
    /// resolution, as premultiplied RGBA8 with transparency (FR-RAS-260, FR-RAS-265, T25.06.01).
    /// </summary>
    /// <param name="request">The island to render.</param>
    /// <param name="ct">The token that stops the render.</param>
    /// <returns>The island with its placement on the grid; the caller disposes it.</returns>
    /// <remarks>
    /// The method is safe for concurrent use. The memory is charged to <see cref="RasterBackendOptions.Budget"/>, or to a budget of its own
    /// with the <c>Server</c> limits when the options have none.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The display list of the request is invalid, or its commands are not whole scopes (for example a range that starts at a
    /// <c>PopLayer</c> or ends before the <c>PopLayer</c> that matches its <c>PushLayer</c>), or its bounds are too far from the page origin.
    /// </exception>
    /// <exception cref="NotSupportedException">The request asks for the backdrop under the layer (<see cref="IslandBackground.Backdrop"/>), which T25.06.03 adds.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The island is above <c>MaxRasterIslandPixels</c> or the memory budget.</exception>
    public RasterIsland Render(IslandRequest request, CancellationToken ct)
    {
        return _engine.Render(request, ct);
    }
}
