// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;
using PowerSharp.Rendering.Raster.Clipping;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Effects;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Paints;
using PowerSharp.Rendering.Raster.Strokes;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Rendering.Raster.Text;

namespace PowerSharp.Rendering.Raster;

/// <summary>
/// Everything that the command executor and its drawing handlers need to render one page into one surface: the target surface and its
/// pool, the drawing state, the limits, the diagnostics, the resource budget, the antialias flag and the interpolation override
/// (spec 25 section 3.2, FR-RAS-002, FR-RAS-006).
/// </summary>
/// <remarks>
/// <para>
/// A context belongs to one render on one thread. The raster pipeline creates it after it has sized and rented the page surface, passes it to
/// <see cref="CommandExecutor.RenderToSurface(DisplayList, RenderContext)"/>, and returns the surfaces of the pool when the render ends.
/// The context does not own the pool, the surface or the budget.
/// </para>
/// <para>
/// While a page renders, <see cref="Page"/> is the display list that is being executed, so that handlers can read its resources; the
/// executor clears it when the page completes, fails or is cancelled, so that no display list is kept after a page (spec 25, T25.08.03).
/// A context can render several pages one after the other.
/// </para>
/// </remarks>
internal sealed class RenderContext
{
    private readonly CancellationCheckpoint _checkpoint;
    private FillRenderer? _fills;
    private StrokeRasterizer? _strokes;
    private GlyphRunRenderer? _glyphs;
    private PatternTileRenderer? _patterns;
    private ShapeGradientCache? _shapeGradients;
    private Images.ImageSource? _images;
    private LayerStack? _layers;
    private bool _sharesImages;

    /// <summary>Initializes a context.</summary>
    /// <param name="surfaces">The pool of the render, from which the page surface was rented and from which layer surfaces are rented.</param>
    /// <param name="target">The page surface that the commands draw into.</param>
    /// <param name="budget">The resource budget of the operation: memory, the <c>MaxDuration</c> timer and the abort flag of its reporter.</param>
    /// <param name="limits">The limits of the rasterizer.</param>
    /// <param name="diagnostics">The reporter that receives the <c>PS25xx</c> diagnostics, or <see langword="null"/> for the reporter of <paramref name="budget"/>.</param>
    /// <param name="deviceTransform">
    /// The transform from page space (points) to device space (pixels) that the commands start with (spec 25 section 6.1), or
    /// <see langword="null"/> for the identity.
    /// </param>
    /// <param name="antialias"><see langword="false"/> to sample every edge at pixel centres (<c>RasterOptions.Antialias</c>).</param>
    /// <param name="interpolationOverride">The resampling filter that replaces the one of every image command, or <see langword="null"/> to honour each command (RR-RAS-007).</param>
    /// <param name="subListDepth">The sub-lists that are being drawn around the first command: 0 for a page, more for a pattern tile.</param>
    /// <param name="cancellation">The token of the caller, checked between commands with the signals of <paramref name="budget"/> (FR-RAS-006).</param>
    /// <param name="simd">The compositing kernels of the backend instance (FR-RAS-046), or <see langword="null"/> to follow the hardware.</param>
    /// <exception cref="ArgumentNullException"><paramref name="surfaces"/>, <paramref name="target"/>, <paramref name="budget"/> or <paramref name="limits"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An entry of <paramref name="deviceTransform"/> is NaN or infinite.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="target"/> was returned to its pool.</exception>
    internal RenderContext(
        SurfacePool surfaces,
        Surface target,
        ResourceBudget budget,
        RasterLimits limits,
        DiagnosticsReporter? diagnostics = null,
        Matrix3x2? deviceTransform = null,
        bool antialias = true,
        ImageInterpolation? interpolationOverride = null,
        RasterSimd? simd = null,
        int subListDepth = 0,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(surfaces);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(limits);
        ObjectDisposedException.ThrowIf(target.IsDisposed, target);
        Matrix3x2 device = deviceTransform ?? Matrix3x2.Identity;
        if (!IsFinite(device))
        {
            throw new ArgumentOutOfRangeException(nameof(deviceTransform), device, "The device transform must have finite entries.");
        }

        Surfaces = surfaces;
        Target = target;
        Budget = budget;
        Limits = limits;
        Diagnostics = diagnostics ?? budget.Diagnostics;
        DeviceTransform = device;
        Antialias = antialias;
        InterpolationOverride = interpolationOverride;
        Cancellation = cancellation;
        Simd = simd ?? RasterSimd.Automatic;
        State = new RasterState(device, new RectangleF(0f, 0f, target.Width, target.Height), target, subListDepth);
        Clips = new ClipStack(budget, new RectClip(0, 0, target.Width, target.Height), RectClip.Of(target.Window));

        // Interval 1: Check looks at the signals every time, and the executor calls it once per command.
        _checkpoint = budget.CreateCheckpoint(1);
    }

    /// <summary>Gets the pool that layer, mask and effect surfaces are rented from.</summary>
    internal SurfacePool Surfaces { get; }

    /// <summary>Gets the page surface. The surface that drawing goes to at a given moment is <see cref="RasterState.Target"/>, which a layer redirects.</summary>
    internal Surface Target { get; }

    /// <summary>Gets the resource budget of the operation.</summary>
    internal ResourceBudget Budget { get; }

    /// <summary>Gets the limits of the rasterizer.</summary>
    internal RasterLimits Limits { get; }

    /// <summary>Gets the reporter of the <c>PS25xx</c> diagnostics.</summary>
    internal DiagnosticsReporter Diagnostics { get; }

    /// <summary>Gets the transform from page space to device space that every page starts with.</summary>
    internal Matrix3x2 DeviceTransform { get; }

    /// <summary>Gets a value that tells whether edges are antialiased; when <see langword="false"/>, coverage is 0 or 255 by pixel-centre sampling.</summary>
    internal bool Antialias { get; }

    /// <summary>Gets the resampling filter that replaces the one of every image command, or <see langword="null"/> to honour each command.</summary>
    internal ImageInterpolation? InterpolationOverride { get; }

    /// <summary>Gets the side of the tiles that the passes of effects run in (<see cref="EffectTiler"/>). It never changes a pixel.</summary>
    internal int EffectTileSize { get; init; } = EffectTiler.TileSize;

    /// <summary>
    /// Gets or sets the pixel of the page, or of the tile, that pixel (0, 0) of the surface being drawn is. Wide blurs count their reduced
    /// samples from the page, so an island and a mask, whose surfaces begin elsewhere, have the pixels of the whole page. Only the low bits
    /// matter, so it may wrap around.
    /// </summary>
    internal (int X, int Y) GridOrigin { get; set; }

    /// <summary>Gets the token of the caller.</summary>
    internal CancellationToken Cancellation { get; }

    /// <summary>Gets the compositing kernels of the backend instance that renders.</summary>
    internal RasterSimd Simd { get; }

    /// <summary>
    /// Gets the renderer of solid fills, created with the first fill of a page and disposed when the page ends, so that its buffers are
    /// kept from path to path and returned to the budget at the end (T25.01.06).
    /// </summary>
    internal FillRenderer Fills => _fills ??= new FillRenderer(Budget, Simd);

    /// <summary>
    /// Gets the rasterizer of strokes, created with the first stroke of a page and disposed when the page ends, so that its outline
    /// buffers are kept from stroke to stroke and returned to the budget at the end (T25.02.01).
    /// </summary>
    internal StrokeRasterizer Strokes => _strokes ??= new StrokeRasterizer(Budget, StrokeOutlineCacheBytes);

    /// <summary>
    /// Gets the most bytes of stroke outline that the page keeps for strokes of the same path and style (FR-RAS-115, T25.02.05); 0
    /// disables the cache. The default is <see cref="StrokeOutlineCache.DefaultCapacityBytes"/>. Set it before the first stroke of a page.
    /// </summary>
    internal long StrokeOutlineCacheBytes { get; init; } = StrokeOutlineCache.DefaultCapacityBytes;

    /// <summary>
    /// Gets whether the dashes of a long path that cannot reach the drawn pixels are outlined all the same (T25.15.05); the default is <see langword="false"/>. The pixels are the same, which the tests
    /// show with it.
    /// </summary>
    internal bool OutlinesEveryDash { get; init; }

    /// <summary>
    /// Gets the renderer of glyph runs and glyph clips, created with the first glyph command of a page and disposed when the page ends, so
    /// that its buffers and the glyph outlines of the page are kept from run to run and released at the end (T25.10.01).
    /// </summary>
    internal GlyphRunRenderer Glyphs => _glyphs ??= new GlyphRunRenderer(Budget, Simd);

    /// <summary>
    /// Gets the glyph coverage mask cache that the render shares with the other renders of its backend instance (FR-RAS-093, T25.10.05), or
    /// <see langword="null"/> (the default) to rasterize every glyph. The backend creates the cache once from
    /// <see cref="RasterBackendOptions.GlyphCacheBytes"/> and the pipeline that creates the contexts of its renders sets this property on
    /// each of them. Unlike the stroke outlines, the masks outlive the page: the context neither owns the cache nor clears it when a page
    /// ends. A cache with capacity 0 behaves like none.
    /// </summary>
    internal GlyphMaskCache? GlyphMasks { get; init; }

    /// <summary>
    /// Gets the tiles of the pattern paints of the page, created with the first pattern and disposed when the page ends, so that a pattern
    /// that fills several shapes renders its tile once and the tile surfaces return to the pool at the end (T25.03.07).
    /// </summary>
    internal PatternTileRenderer Patterns => _patterns ??= new PatternTileRenderer();

    /// <summary>
    /// Gets the distance maps of the shape gradients of the page, created with the first shape gradient and disposed when the page ends,
    /// so that a shape gradient that fills and strokes a shape builds its map once and the maps return to the buffer pool at the end
    /// (T25.03.06).
    /// </summary>
    internal ShapeGradientCache ShapeGradients => _shapeGradients ??= new ShapeGradientCache();

    /// <summary>
    /// Gets the source of the pixels of image resources for the paints that draw images into tiles, or <see langword="null"/> when the
    /// render has none; a pattern with a tile image then draws nothing and reports <c>PS2504</c> (T25.03.07).
    /// </summary>
    internal IImageMaterializer? ImageMaterializer { get; init; }

    /// <summary>
    /// Gets the materialized images of the page, <see langword="null"/> until the first image, and disposed when the page ends
    /// (FR-RAS-171, T25.04.06). A context that renders a tile of a page is given those of the page, which it does not dispose.
    /// </summary>
    internal Images.ImageSource? Images
    {
        get => _images;
        set => _images = value;
    }

    /// <summary>Sets the images of the page that this context renders a part of.</summary>
    internal Images.ImageSource SharedImages
    {
        init
        {
            _images = value;
            _sharesImages = true;
        }
    }

    /// <summary>
    /// Gets or sets a value that tells the executor to draw nothing inside background artifacts
    /// (<c>RasterBackground.Transparent</c>, FR-RAS-282). Set it before the page is executed.
    /// </summary>
    internal bool SkipBackgroundArtifacts { get; set; }

    internal bool SkipGlyphs { get; set; }

    /// <summary>Gets the drawing state: the transform, clip and layer stack, and the surface that drawing goes to.</summary>
    internal RasterState State { get; }

    /// <summary>
    /// Gets the clips that are open: their pixel boxes and coverage masks, built lazily by the first draw that needs them and returned
    /// when their <c>PopClip</c> runs or the page ends (T25.01.07).
    /// </summary>
    internal ClipStack Clips { get; }

    /// <summary>
    /// Gets the layers that are open: their surfaces, rectangles and the allocator that counts their pixels. Their surfaces return to the
    /// pool at <c>PopLayer</c> or, after a failure, when the page ends (T25.05.01).
    /// </summary>
    internal LayerStack Layers => _layers ??= new LayerStack(SharedLayerPixels);

    /// <summary>
    /// Gets the allocator that counts the layer pixels of the render that this context draws a part of, such as a pattern tile, so that
    /// <c>MaxRasterLayerPixels</c> limits them together; <see langword="null"/> for a page.
    /// </summary>
    internal LayerSurfaceAllocator? SharedLayerPixels { get; init; }

    /// <summary>Gets the display list that is being executed, or <see langword="null"/> between pages.</summary>
    internal DisplayList? Page { get; private set; }

    /// <summary>Gets the sub-list whose command is being executed: its index in the sub-list table, or −1 for the page's own commands.</summary>
    internal int SubListIndex { get; private set; } = -1;

    /// <summary>Gets the index of the command that is being executed within its stream (the page or <see cref="SubListIndex"/>).</summary>
    internal int CommandIndex { get; private set; } = -1;

    /// <summary>Gets the location that diagnostics of the current page report: its page index.</summary>
    internal DiagnosticLocation? Location => Page is { } page ? new DiagnosticLocation(PageIndex: page.Info.Index) : null;

    /// <summary>
    /// Throws when the render must stop: the caller's token is cancelled, the operation's budget token is cancelled (its
    /// <c>MaxDuration</c> elapsed, PS0512) or its reporter was asked to abort (FR-RAS-006).
    /// </summary>
    /// <exception cref="OperationCanceledException">The token of the caller or of the budget was cancelled.</exception>
    /// <exception cref="ResourceLimitExceededException">The time budget of the operation is spent.</exception>
    /// <exception cref="DiagnosticAbortedException">The operation was asked to abort.</exception>
    internal void ThrowIfCancellationRequested()
    {
        Cancellation.ThrowIfCancellationRequested();
        _checkpoint.Check();
    }

    /// <summary>Starts executing a page.</summary>
    /// <exception cref="InvalidOperationException">Another page is being executed with this context.</exception>
    internal void BeginPage(DisplayList page)
    {
        if (Page is not null)
        {
            throw new InvalidOperationException("The render context is executing another page; a context renders one page at a time.");
        }

        Page = page;
        SubListIndex = -1;
        CommandIndex = -1;
    }

    /// <summary>Records which command is being executed, for diagnostics.</summary>
    internal void SetPosition(int subListIndex, int commandIndex)
    {
        SubListIndex = subListIndex;
        CommandIndex = commandIndex;
    }

    /// <summary>Ends the page, whatever its outcome: resets the state and forgets the display list.</summary>
    internal void EndPage()
    {
        State.Reset();
        Layers.Reset();
        Clips.Reset();
        _strokes?.Dispose();
        _strokes = null;
        _fills?.Dispose();
        _fills = null;
        _glyphs?.Dispose();
        _glyphs = null;
        _patterns?.Dispose();
        _patterns = null;
        _shapeGradients?.Dispose();
        _shapeGradients = null;
        if (!_sharesImages)
        {
            _images?.Dispose();
            _images = null;
        }

        Page = null;
        SubListIndex = -1;
        CommandIndex = -1;
    }

    private static bool IsFinite(Matrix3x2 m)
    {
        return float.IsFinite(m.M11) && float.IsFinite(m.M12) && float.IsFinite(m.M21)
            && float.IsFinite(m.M22) && float.IsFinite(m.M31) && float.IsFinite(m.M32);
    }
}
