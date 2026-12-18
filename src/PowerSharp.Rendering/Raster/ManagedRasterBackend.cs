// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Islands;
using PowerSharp.Rendering.Raster.Text;

namespace PowerSharp.Rendering.Raster;

/// <summary>
/// The managed rasterizer: the reference implementation of the raster semantics of spec 03 section 6, which draws display lists into
/// pooled premultiplied surfaces and renders raster islands for vector backends (spec 25, FR-RAS-001).
/// </summary>
/// <remarks>
/// <para>
/// The backend declares every <see cref="BackendCapabilities"/> flag except <see cref="BackendCapabilities.SweepGradients"/> and
/// <see cref="BackendCapabilities.CompositeOperators"/>, which are added with the M3 paint features (T25.21.03), so that
/// <see cref="BackendRunner"/> rewrites those constructs for it until then.
/// </para>
/// <para>
/// An instance holds no state between pages other than the document that is open and the caches of its options. Drawing pages is added by
/// the raster pipeline (T25.09.08); until then <see cref="RenderPage"/> checks its arguments, honours cancellation and then throws
/// <see cref="NotSupportedException"/>. <see cref="Render"/> renders raster islands (T25.06.01).
/// </para>
/// </remarks>
public sealed class ManagedRasterBackend : IDisplayListBackend, IRasterIslandRenderer
{
    // Every flag that the rasterizer draws natively. The two M3 flags are left out until T25.21.03; the list is explicit so that a flag
    // that is added to the enum is a decision here and not a silent claim.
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
        | BackendCapabilities.Isolation;

    private readonly RasterIslandRenderer _islands;
    private int _documentOpen;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="options">The limits, budget, materializer, diagnostics sink and glyph cache budget, or <see langword="null"/> for <see cref="RasterBackendOptions.Default"/>.</param>
    /// <exception cref="ArgumentException">The options are invalid (<see cref="RasterBackendOptions.Validate"/>).</exception>
    public ManagedRasterBackend(RasterBackendOptions? options = null)
    {
        RasterBackendOptions resolved = options ?? RasterBackendOptions.Default;
        resolved.Validate();
        Options = resolved;
        Simd = RasterSimd.Select(resolved.ForcedSimdWidth);
        GlyphMasks = new GlyphMaskCache(resolved.GlyphCacheBytes);
        _islands = new RasterIslandRenderer(resolved, Simd, GlyphMasks);
    }

    /// <summary>
    /// Gets the constructs that the rasterizer draws natively: every <see cref="BackendCapabilities"/> flag except
    /// <see cref="BackendCapabilities.SweepGradients"/> and <see cref="BackendCapabilities.CompositeOperators"/> (T25.21.03).
    /// </summary>
    public BackendCapabilities Capabilities => Supported;

    /// <summary>Gets the validated options of the backend.</summary>
    internal RasterBackendOptions Options { get; }

    /// <summary>Gets the compositing kernels of this instance, chosen once from <see cref="RasterBackendOptions.ForcedSimdWidth"/> (FR-RAS-046).</summary>
    internal RasterSimd Simd { get; }

    /// <summary>
    /// Gets the glyph coverage mask cache of this instance, sized by <see cref="RasterBackendOptions.GlyphCacheBytes"/> and shared by every
    /// render of the instance, on any thread (FR-RAS-093, T25.10.05). The pipeline that creates the <c>RenderContext</c> of a render sets
    /// <c>RenderContext.GlyphMasks</c> to it.
    /// </summary>
    internal GlyphMaskCache GlyphMasks { get; }

    /// <summary>Starts a document. A document that was left open by a failed render is abandoned.</summary>
    /// <param name="info">The document properties; the rasterizer renders pages independently and uses none of them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="info"/> is <see langword="null"/>.</exception>
    public void BeginDocument(DocumentInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        Volatile.Write(ref _documentOpen, 1);
    }

    /// <summary>Renders the next page of the document.</summary>
    /// <param name="page">The page, already rewritten for <see cref="Capabilities"/>.</param>
    /// <param name="ct">The token that stops the render.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No document was begun.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    /// <exception cref="NotSupportedException">Always, once the arguments and the state are checked: drawing is added by T25.08.03 and T25.09.08.</exception>
    public void RenderPage(DisplayList page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (Volatile.Read(ref _documentOpen) == 0)
        {
            throw new InvalidOperationException("No document is open; call BeginDocument before RenderPage.");
        }

        ct.ThrowIfCancellationRequested();
        throw new NotSupportedException("The managed rasterizer cannot draw pages yet: command execution is added by T25.08.03 and the page pipeline by T25.09.08.");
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
        return _islands.Render(request, ct);
    }
}
