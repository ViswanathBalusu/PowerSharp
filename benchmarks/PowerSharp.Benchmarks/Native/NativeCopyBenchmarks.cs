// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Native;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;

namespace PowerSharp.Benchmarks.Native;

/// <summary>
/// The managed memory of a page that the native core draws (T26.18.03, NFR-NAT-006): the core draws into the buffer of the surface, so a page of
/// 8.3 MB allocates less than a kilobyte. <c>ZeroCopyTests</c> checks the limit; the harness reports the bytes and the time.
/// </summary>
/// <remarks>
/// The project copies the library of the computer from <c>native/target/release</c> beside the program when <c>cargo build --release --locked</c> has
/// built it. Without it there is no benchmark here.
/// </remarks>
public static class NativeCopyBenchmarks
{
    private const int Width = 1920;
    private const int Height = 1080;

    /// <summary>Gets the benchmark, or nothing without the library.</summary>
    /// <returns>The benchmarks.</returns>
    public static IReadOnlyList<IBenchmark> Create()
    {
        IRasterBackendFactory factory = NativeRenderCore.CreateFactory(new NativeBackendOptions(NativeMode.Prefer, MaxThreads: 1));
        return factory.IsAvailable
            ? [Micro.Of("native.page.copy", "raster", () => new PageState(factory), static state => state.Draw(), "NFR-NAT-006")]
            : [];
    }

    private sealed class PageState : IDisposable
    {
        private readonly ResourceBudget _budget = new(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
        private readonly IRasterEngine _engine;
        private readonly IRasterSurface _surface;
        private readonly RasterDrawParameters _parameters;
        private readonly DisplayList _page = Page();

        public PageState(IRasterBackendFactory factory)
        {
            _engine = factory.CreateEngine(RasterBackendOptions.Default);
            _surface = _engine.RentSurface(Width, Height, _budget);
            _parameters = new RasterDrawParameters { Budget = _budget };
        }

        public void Draw()
        {
            _engine.Draw(_page, _surface, _parameters, CancellationToken.None);
        }

        public void Dispose()
        {
            _surface.Dispose();
            _engine.Dispose();
            _budget.Dispose();
        }

        private static DisplayList Page()
        {
            var builder = new DisplayListBuilder(new SizeF(Width, Height));
            builder.FillPath(
                builder.AddPath(new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(Width, 0f)).LineTo(new Vector2(Width, Height)).LineTo(new Vector2(0f, Height)).Close().ToPath()),
                builder.AddPaint(new SolidPaint(new ColorF(0f, 0.2f, 0.6f, 1f))),
                FillRule.NonZero);
            return builder.Build();
        }
    }
}
