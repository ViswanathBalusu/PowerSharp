// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;
using PowerSharp.Rendering.Native.Diagnostics;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Effects;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Islands;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Native;

/// <summary>What the backends of one factory share: the function table and what is kept between pages.</summary>
internal sealed class NativeRasterResources(INativeRenderApi api)
{
    /// <summary>Gets the function table of the library.</summary>
    internal INativeRenderApi Api { get; } = api;

    /// <summary>Gets the display lists that the library has loaded. Each one is released after its <see cref="DisplayList"/> is collected.</summary>
    internal EncodedListCache Lists { get; } = new(api);

    /// <summary>Gets the pixel buffers.</summary>
    internal PinnedSurfacePool Surfaces { get; } = new();
}

/// <summary>
/// Draws pages and raster islands with the core (spec 26 section 3.3, T26.04.05). It is the drawing step of the raster pipeline only: sizing,
/// background, post-processing and encoding are the managed code of every engine (FR-RAS-305, FR-RAS-353).
/// </summary>
/// <remarks>
/// <para>
/// A page that the core cannot draw is drawn by the managed rasterizer, with the same pixels as if there were no core; <see cref="StatusMapper"/>
/// decides which status does this and what is reported. The managed rasterizer also draws, without a report, what cannot be handed over: a
/// display list of a later minor version than the core reads (FR-NAT-075), a page with a picture that cannot be decoded (the managed
/// rasterizer draws its placeholder and reports the picture), a page with an effect whose radius the core had to cut (it reports the effect), and
/// the pages of <see cref="ManagedOnlyFeatures"/>.
/// </para>
/// <para>An instance can draw on several threads at the same time; each has a context of its own (<see cref="ContextPool"/>).</para>
/// </remarks>
internal sealed class NativeRasterBackend : IRasterEngine
{
    // The largest radius that the managed rasterizer draws with, whatever the scale. ManagedOnlyFeatures applies the limit in points.
    private const float MaxEffectRadiusPixels = (float)EffectRadius.MaxDeviceRadius;

    private readonly RasterBackendOptions _options;
    private readonly NativeRasterResources _shared;
    private readonly ContextPool _contexts;
    private readonly ManagedRasterEngine _managed;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="shared">The loaded library.</param>
    /// <param name="options">The validated options of the raster backends.</param>
    /// <param name="native">The options of the core.</param>
    internal NativeRasterBackend(NativeRasterResources shared, RasterBackendOptions options, NativeBackendOptions native)
    {
        _shared = shared;
        _options = options;
        _managed = new ManagedRasterEngine(options);
        ResourceLimits limits = LimitsOf(options);
        _contexts = new ContextPool(shared.Api, radius => ContextOptions.Create(limits, native, radius));
    }

    /// <inheritdoc/>
    public RasterBackendKind Kind => RasterBackendKind.Native;

    /// <inheritdoc/>
    public IRasterSurface RentSurface(int width, int height, ResourceBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        return new NativeRasterSurface(_shared.Surfaces, width, height, budget);
    }

    /// <inheritdoc/>
    public void Draw(DisplayList page, IRasterSurface target, RasterDrawParameters parameters, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(parameters);
        if (target is not NativeRasterSurface own)
        {
            throw new ArgumentException("The surface was not rented from this engine.", nameof(target));
        }

        if (parameters.SkipGlyphs || !CanHandOver(page))
        {
            DrawManaged(page, own, null, parameters, ct);
            return;
        }

        DisplayListValidator.Validate(page);
        ResourceBudget budget = parameters.Budget;
        using var before = SurfaceContent.Capture(own, _managed, budget);
        bool isDrawn = Run(
            page,
            budget,
            (parameters.Antialias, parameters.InterpolationOverride),
            (parameters, own),
            static (api, context, list, state, page) => NativeRenderCall.RenderPage(api, context, list, NativeRenderCall.PageParameters(page.parameters), state, page.own.Describe()),
            ct);
        if (!isDrawn)
        {
            DrawManaged(page, own, before, parameters, ct);
        }
    }

    /// <inheritdoc/>
    public RasterIsland Render(IslandRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();
        if (request.SubListId is not null || !CanHandOver(request.Page))
        {
            return _managed.Render(request, ct);
        }

        IslandRequestValidator.Validate(request);
        ResourceBudget? owned = null;
        ResourceBudget budget = _options.Budget
            ?? (owned = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(_options.Diagnostics ?? DiagnosticsSinks.Null), ct));
        try
        {
            // The same call as in the managed renderer, so that both snap and reduce an island alike.
            IslandGrid grid = IslandResolutionPolicy.Resolve(
                request.Bounds, request.Dpi, _options.Limits.MaxRasterIslandPixels, budget, new DiagnosticLocation(PageIndex: request.Page.Info.Index));
            // A range that is no layer is handed over as a page of its own.
            (DisplayList page, int command) = LayerCommand(request) is { } layer
                ? (request.Page, layer)
                : (IslandPage.Create(request, grid.Placement), NativeRenderCall.WholePage);
            return RenderNative(request, page, command, grid, budget, ct) ?? _managed.Render(request, ct);
        }
        finally
        {
            owned?.Dispose();
        }
    }

    /// <summary>Destroys the contexts of the backend.</summary>
    public void Dispose()
    {
        _contexts.Dispose();
        _managed.Dispose();
    }

    // The limits of the budget with those that the raster options replace.
    private static ResourceLimits LimitsOf(RasterBackendOptions options)
    {
        return (options.Budget?.Limits ?? ResourceLimits.Server) with
        {
            MaxRenderPixels = options.Limits.MaxRenderPixels,
            MaxRasterIslandPixels = options.Limits.MaxRasterIslandPixels,
            MaxRasterLayerDepth = options.Limits.MaxRasterLayerDepth,
            MaxRasterLayerPixels = options.Limits.MaxRasterLayerPixels,
            MaxEffectRadiusPoints = options.Limits.MaxEffectRadiusPoints,
        };
    }

    // The core takes -1 for the page and otherwise the PushLayer whose layer is the island; other ranges have no form there.
    private static int? LayerCommand(IslandRequest request)
    {
        ReadOnlySpan<Command> all = request.Page.Commands;
        if (request.FirstCommand == 0 && request.CommandCount == all.Length)
        {
            return NativeRenderCall.WholePage;
        }

        ReadOnlySpan<Command> commands = request.Commands;
        if (commands.IsEmpty || commands[0].Opcode != Opcode.PushLayer)
        {
            return null;
        }

        int depth = 0;
        for (int i = 0; i < commands.Length; i++)
        {
            depth += commands[i].Opcode switch
            {
                Opcode.PushLayer => 1,
                Opcode.PopLayer => -1,
                _ => 0,
            };
            if (depth == 0)
            {
                return i == commands.Length - 1 ? request.FirstCommand : null;
            }
        }

        return null;
    }

    private bool CanHandOver(DisplayList page)
    {
        return !_shared.Api.IsDisabled
            && !ManagedOnlyFeatures.IsNeeded(page, _options.Limits, _options.ImageMaterializer is not null);
    }

    // SAFETY: the buffer is pinned until the call has returned and covers the stride times the height that the description states.
    private unsafe RasterIsland? RenderNative(IslandRequest request, DisplayList page, int layer, IslandGrid grid, ResourceBudget budget, CancellationToken ct)
    {
        (long stride, long length) = SurfacePool.ComputeLayout(grid.Width, grid.Height, Surface.BytesPerPixel);
        if (length > Array.MaxLength)
        {
            budget.Diagnostics.ThrowLimitExceeded(LimitIds.MemoryBudgetBytes, Math.Min(budget.Limits.MemoryBudgetBytes, Array.MaxLength), length);
        }

        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>((int)length);
        MaterializedImage? image = null;
        try
        {
            buffer.Span.Clear();
            if (request.Background != IslandBackground.Transparent && request.Page.Background is { } background)
            {
                (byte red, byte green, byte blue, byte alpha) = SoftMaskRenderer.PremultipliedBackdrop(background);
                MemoryMarshal.Cast<byte, Rgba32>(buffer.Span[..(int)length]).Fill(new Rgba32(red, green, blue, alpha));
            }

            bool isDrawn;
            using (System.Buffers.MemoryHandle pin = buffer.Memory.Pin())
            {
                PsSurfaceDesc target = new()
                {
                    Pixels = (byte*)pin.Pointer,
                    Width = (uint)grid.Width,
                    Height = (uint)grid.Height,
                    Stride = (nuint)stride,
                    Format = PinnedSurfacePool.FormatRgba8Premultiplied,
                };
                PsIslandParams parameters = NativeRenderCall.IslandParameters(grid.DeviceTransform, layer, request.Background == IslandBackground.Backdrop);
                isDrawn = Run(
                    page,
                    budget,
                    (true, null),
                    (parameters, target),
                    static (api, context, list, state, island) => NativeRenderCall.RenderIsland(api, context, list, island.parameters, state, island.target),
                    ct);
            }

            if (!isDrawn)
            {
                return null;
            }

            image = new MaterializedImage(buffer, new Size2I(grid.Width, grid.Height), (int)stride);
            var island = new RasterIsland(image, grid.Placement, grid.Dpi);
            image = null;
            buffer = null!;
            return island;
        }
        finally
        {
            image?.Dispose();
            buffer?.Dispose();
        }
    }

    // Runs one call of the core. False: the managed rasterizer has to draw, and what there is to report has been reported.
    // The arguments of the call are passed on, because a delegate that captures them is made anew for each page (NFR-NAT-006).
    private bool Run<TArguments>(
        DisplayList page,
        ResourceBudget budget,
        (bool Antialias, ImageInterpolation? Interpolation) settings,
        TArguments arguments,
        Func<INativeRenderApi, NativeContext, NativeListHandle, RenderCallState, TArguments, PsStatus> call,
        CancellationToken ct)
    {
        INativeRenderApi api = _shared.Api;
        DiagnosticsReporter reporter = budget.Diagnostics;
        CancellationCheckpoint checkpoint = budget.CreateCheckpoint(1);
        ct.ThrowIfCancellationRequested();
        checkpoint.Check();
        if (_contexts.Rent(MaxEffectRadiusPixels, out NativeContext? context) is not { } created)
        {
            return false;
        }

        if (created != PsStatus.Ok || context is null)
        {
            return Decide(new NativeCallResult(created, LibraryVersion: api.LibraryVersion, IsContextCreation: true), reporter, ct);
        }

        try
        {
            PsStatus status = _shared.Lists.Get(page, context.Handle, out EncodedList encoded);
            if (status != PsStatus.Ok)
            {
                return Decide(new NativeCallResult(status, api.LastError(context.Handle), LibraryVersion: api.LibraryVersion), reporter, ct);
            }

            if (encoded.MinorVersion > api.DisplayListMaxMinor)
            {
                return false;
            }

            // One token that can be cancelled needs no source that joins the two (NFR-NAT-006).
            using CancellationTokenSource? linked = ct.CanBeCanceled && budget.Cancellation.CanBeCanceled && ct != budget.Cancellation
                ? CancellationTokenSource.CreateLinkedTokenSource(ct, budget.Cancellation)
                : null;
            CancellationToken token = linked?.Token ?? (ct.CanBeCanceled ? ct : budget.Cancellation);
            using var images = new PageImages(page, _options.ImageMaterializer, budget, _options.Limits, settings.Antialias, settings.Interpolation, token);
            using var state = new RenderCallState(page, images, api.SinkFunctions(), token);
            status = call(api, context, encoded.Handle, state, arguments);
            if (status == PsStatus.Ok)
            {
                // The report of a radius that was cut (PS2502) names the effect and its command, which only the managed rasterizer knows.
                return state.DegradedFlags == 0;
            }

            if (status == PsStatus.Cancelled || (status == PsStatus.Callback && state.Captured is OperationCanceledException))
            {
                // Tells a token of the caller from the time limit of the budget, as the managed rasterizer does between commands.
                ct.ThrowIfCancellationRequested();
                checkpoint.Check();
            }

            if (status == PsStatus.Callback && state.HasImageFailure)
            {
                return false;
            }

            return Decide(new NativeCallResult(status, api.LastError(context.Handle), state.Captured, api.LibraryVersion), reporter, ct);
        }
        finally
        {
            _contexts.Return(context);
        }
    }

    private bool Decide(in NativeCallResult result, DiagnosticsReporter reporter, CancellationToken ct)
    {
        NativeStatusAction action = StatusMapper.Apply(result, reporter, ct);
        if (action == NativeStatusAction.DisableCore)
        {
            _shared.Api.Disable();
        }

        return action == NativeStatusAction.Succeed;
    }

    private void DrawManaged(DisplayList page, NativeRasterSurface target, SurfaceContent? before, RasterDrawParameters parameters, CancellationToken ct)
    {
        using IRasterSurface managed = before is null
            ? SurfaceContent.CopyOf(target, _managed, parameters.Budget)
            : before.ToManaged(target.Width, target.Height, _managed, parameters.Budget);
        _managed.Draw(page, managed, parameters, ct);
        SurfaceContent.Copy(managed, target);
    }

    /// <summary>
    /// What a surface held before the core drew into it. A call that fails late leaves a part of the page there, and the managed rasterizer has to
    /// start from the same pixels. A surface normally holds one colour, the background, and then only that is kept.
    /// </summary>
    private sealed class SurfaceContent(uint colour, IRasterSurface? copy) : IDisposable
    {
        private IRasterSurface? _copy = copy;

        internal static SurfaceContent Capture(NativeRasterSurface surface, ManagedRasterEngine managed, ResourceBudget budget)
        {
            ReadOnlySpan<uint> first = MemoryMarshal.Cast<byte, uint>(surface.GetRow(0));
            bool isUniform = !first.ContainsAnyExcept(first[0]);
            for (int y = 1; isUniform && y < surface.Height; y++)
            {
                isUniform = surface.GetRow(y).SequenceEqual(surface.GetRow(0));
            }

            return new SurfaceContent(first[0], isUniform ? null : CopyOf(surface, managed, budget));
        }

        internal static IRasterSurface CopyOf(NativeRasterSurface surface, ManagedRasterEngine managed, ResourceBudget budget)
        {
            IRasterSurface copy = managed.RentSurface(surface.Width, surface.Height, budget);
            Copy(surface, copy);
            return copy;
        }

        internal static void Copy(IRasterSurface source, IRasterSurface target)
        {
            for (int y = 0; y < source.Height; y++)
            {
                source.GetRow(y).CopyTo(target.GetRow(y));
            }
        }

        // Gets the content as a surface of the managed engine. The caller disposes it.
        internal IRasterSurface ToManaged(int width, int height, ManagedRasterEngine managed, ResourceBudget budget)
        {
            if (Interlocked.Exchange(ref _copy, null) is { } kept)
            {
                return kept;
            }

            IRasterSurface surface = managed.RentSurface(width, height, budget);
            for (int y = 0; y < height; y++)
            {
                MemoryMarshal.Cast<byte, uint>(surface.GetRow(y)).Fill(colour);
            }

            return surface;
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref _copy, null)?.Dispose();
        }
    }
}

/// <summary>A surface of the core: a pinned buffer whose size is charged to the memory budget of the render (FR-NAT-096).</summary>
internal sealed class NativeRasterSurface : IRasterSurface
{
    private readonly ResourceBudget _budget;
    private readonly PinnedSurface _surface;
    private readonly long _charged;
    private int _disposed;

    internal NativeRasterSurface(PinnedSurfacePool pool, int width, int height, ResourceBudget budget)
    {
        (_, long length) = SurfacePool.ComputeLayout(width, height, Surface.BytesPerPixel);
        if (length > PinnedSurfacePool.MaxSurfaceBytes)
        {
            budget.Diagnostics.ThrowLimitExceeded(LimitIds.MemoryBudgetBytes, Math.Min(budget.Limits.MemoryBudgetBytes, PinnedSurfacePool.MaxSurfaceBytes), length);
        }

        budget.Charge(LimitIds.MemoryBudgetBytes, length);
        _budget = budget;
        _charged = length;
        try
        {
            _surface = pool.Rent(width, height);
        }
        catch
        {
            budget.Release(LimitIds.MemoryBudgetBytes, length);
            throw;
        }

        // A rented buffer holds the pixels of an earlier page.
        _surface.Pixels.Clear();
    }

    public int Width => _surface.Width;

    public int Height => _surface.Height;

    public Span<byte> GetRow(int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
        return _surface.Pixels.Slice(y * _surface.Stride, Width * Surface.BytesPerPixel);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _surface.Dispose();
            _budget.Release(LimitIds.MemoryBudgetBytes, _charged);
        }
    }

    internal PsSurfaceDesc Describe()
    {
        return _surface.Describe();
    }
}
