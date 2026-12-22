// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Paths;
using PowerSharp.Rendering.Raster.Clipping;
using PowerSharp.Rendering.Raster.Coverage;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Compositing;

/// <summary>
/// The paint of a span composition: a constant premultiplied colour or an <see cref="ISpanShader"/> (spec 25 section 6.4, FR-RAS-046).
/// </summary>
internal readonly struct SpanSource
{
    private readonly byte _red;
    private readonly byte _green;
    private readonly byte _blue;
    private readonly byte _alpha;

    private SpanSource(byte red, byte green, byte blue, byte alpha, ISpanShader? shader)
    {
        _red = red;
        _green = green;
        _blue = blue;
        _alpha = alpha;
        Shader = shader;
    }

    /// <summary>Gets the shader, or <see langword="null"/> for a constant colour.</summary>
    internal ISpanShader? Shader { get; }

    /// <summary>Gets the premultiplied red of a constant colour.</summary>
    internal byte Red => _red;

    /// <summary>Gets the premultiplied green of a constant colour.</summary>
    internal byte Green => _green;

    /// <summary>Gets the premultiplied blue of a constant colour.</summary>
    internal byte Blue => _blue;

    /// <summary>Gets the alpha of a constant colour.</summary>
    internal byte Alpha => _alpha;

    /// <summary>Gets a value that tells whether the source is a constant colour and not a shader.</summary>
    internal bool IsConstant => Shader is null;

    /// <summary>Gets a value that tells whether the source is a constant colour with alpha 0, which changes no pixel.</summary>
    internal bool IsTransparent => Shader is null && _alpha == 0;

    /// <summary>Creates a constant colour source.</summary>
    /// <param name="red">The premultiplied red, at most <paramref name="alpha"/>.</param>
    /// <param name="green">The premultiplied green, at most <paramref name="alpha"/>.</param>
    /// <param name="blue">The premultiplied blue, at most <paramref name="alpha"/>.</param>
    /// <param name="alpha">The alpha.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A colour channel is above <paramref name="alpha"/>, which no premultiplied colour can be.</exception>
    internal static SpanSource Solid(byte red, byte green, byte blue, byte alpha)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(red, alpha);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(green, alpha);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(blue, alpha);
        return new SpanSource(red, green, blue, alpha, null);
    }

    /// <summary>Creates a source that asks a shader for each row segment.</summary>
    /// <param name="shader">The shader.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shader"/> is <see langword="null"/>.</exception>
    internal static SpanSource FromShader(ISpanShader shader)
    {
        ArgumentNullException.ThrowIfNull(shader);
        return new SpanSource(0, 0, 0, 0, shader);
    }
}

/// <summary>
/// Composites the coverage spans of a path onto a surface (spec 25 section 6.4, FR-RAS-046, FR-RAS-006, RR-RAS-003, RR-RAS-012,
/// T25.01.06): source-over on premultiplied RGBA8 in gamma-encoded sRGB, never in linear light.
/// </summary>
/// <remarks>
/// <para>
/// <b>Arithmetic.</b> A run of coverage c from a source colour s becomes s' = div255(s × c) (<see cref="Div255"/>), and each pixel of
/// the run becomes d = s' + div255(d × (255 − α(s'))) on every channel, so a source of alpha 255 under full coverage gives exactly s.
/// The same arithmetic runs in the scalar kernels and in the <see cref="System.Runtime.Intrinsics.Vector128"/> kernels, and
/// <see cref="RasterSimd"/> picks the set once for the compositor, so surfaces are byte-identical whatever the hardware.
/// </para>
/// <para>
/// <b>Skipped and fast runs.</b> A run of zero coverage or of no pixels changes nothing and is skipped; so is every run of a constant
/// colour whose alpha is 0 (or becomes 0 under the coverage, since d + div255(d × 255) = d). A run of full coverage whose source is
/// opaque (a constant colour with alpha 255, or a shader that says <see cref="ISpanShader.IsOpaque"/>) overwrites the pixels without
/// reading them: for a constant colour with a packed store, for a shader by shading straight into the surface. The counters
/// <see cref="FillRuns"/>, <see cref="BlendRuns"/> and <see cref="SkippedRuns"/> count the runs of each kind (a test hook; they have no
/// effect on the output).
/// </para>
/// <para>
/// <b>Shaders.</b> A shader is asked for segments of at most <see cref="MaxShaderSegment"/> pixels, each shaded into a stack buffer
/// that is composited with the run's coverage, or straight into the surface for an opaque run of full coverage.
/// </para>
/// <para>
/// <b>Damaged input.</b> Runs and rows outside the surface are clipped to it, never read or written, whatever the caller passed.
/// <b>Cancellation.</b> <see cref="Composite"/> checks the render's token and budget before the first row and then at least every
/// <see cref="CancellationCheckRows"/> rows (FR-RAS-006). A compositor belongs to one render on one thread.
/// </para>
/// </remarks>
internal sealed class SpanCompositor
{
    /// <summary>The most pixels that a shader is asked for at once.</summary>
    internal const int MaxShaderSegment = 1024;

    /// <summary>The most rows between two cancellation checks of <see cref="Composite"/>.</summary>
    internal const int CancellationCheckRows = 64;

    /// <summary>Initializes a compositor.</summary>
    /// <param name="simd">The kernels to composite with.</param>
    internal SpanCompositor(RasterSimd simd)
    {
        Simd = simd;
    }

    /// <summary>Gets the kernel selection.</summary>
    internal RasterSimd Simd { get; }

    /// <summary>Gets the number of runs that were written without reading the surface (the fill fast path).</summary>
    internal long FillRuns { get; private set; }

    /// <summary>Gets the number of runs that were blended with the pixels under them.</summary>
    internal long BlendRuns { get; private set; }

    /// <summary>Gets the number of runs that were skipped because they cannot change a pixel.</summary>
    internal long SkippedRuns { get; private set; }

    /// <summary>Sets the three run counters to zero.</summary>
    internal void ResetCounters()
    {
        FillRuns = 0;
        BlendRuns = 0;
        SkippedRuns = 0;
    }

    /// <summary>
    /// Sweeps the rows of <paramref name="cells"/> under a fill rule and composites their spans onto a surface. Rows outside the surface
    /// are skipped.
    /// </summary>
    /// <param name="target">The surface to draw into.</param>
    /// <param name="cells">The cells of the path, with the box of the pixels that it may change.</param>
    /// <param name="rule">The fill rule.</param>
    /// <param name="spans">A span list that receives the spans of each row; its content is not kept.</param>
    /// <param name="source">The paint.</param>
    /// <param name="context">The render, checked for cancellation, or <see langword="null"/> to check nothing.</param>
    /// <param name="aliased"><see langword="true"/> when <paramref name="cells"/> hold the pixel-centre crossings of <see cref="AliasedScanConverter"/> and not the cells of the antialiased walk.</param>
    /// <param name="clip">The coverage mask of the clip, or <see langword="null"/> when the clip leaves every pixel of the cells' box fully open; the coverage of every span is multiplied by it before compositing (FR-RAS-072).</param>
    /// <param name="clipped">The span list that receives the spans of a row after the mask was applied; required when <paramref name="clip"/> is given, and its content is not kept.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/>, <paramref name="cells"/> or <paramref name="spans"/> is <see langword="null"/>, or <paramref name="clip"/> is given without <paramref name="clipped"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="target"/> was returned to its pool.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled (FR-RAS-006).</exception>
    internal void Composite(Surface target, CellBuffer cells, FillRule rule, SpanList spans, in SpanSource source, RenderContext? context = null, bool aliased = false, ClipMask? clip = null, SpanList? clipped = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentNullException.ThrowIfNull(spans);
        if (clip is not null)
        {
            ArgumentNullException.ThrowIfNull(clipped);
        }

        if (source.IsTransparent)
        {
            context?.ThrowIfCancellationRequested();
            return;
        }

        LayerRect window = target.Window;
        int first = Math.Max(cells.Top, window.Top);
        int last = Math.Min(cells.Bottom, window.Bottom);
        Span<byte> bytes = target.Bytes;
        int sinceCheck = 0;
        for (int y = first; y < last; y++)
        {
            if (sinceCheck == 0)
            {
                context?.ThrowIfCancellationRequested();
            }

            sinceCheck = (sinceCheck + 1) % CancellationCheckRows;
            if (aliased)
            {
                AliasedScanConverter.SweepRow(cells, y, rule, spans);
            }
            else
            {
                RowSweeper.SweepRow(cells, y, rule, spans);
            }

            if (clip is null)
            {
                CompositeRow(bytes, target, y, spans.Spans, in source);
            }
            else
            {
                clip.Apply(y, spans.Spans, clipped!);
                CompositeRow(bytes, target, y, clipped!.Spans, in source);
            }
        }
    }

    /// <summary>Composites the spans of one row onto a surface.</summary>
    /// <param name="target">The surface to draw into.</param>
    /// <param name="y">The row.</param>
    /// <param name="spans">The spans of the row; the part of a span outside the surface is ignored.</param>
    /// <param name="source">The paint.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="target"/> was returned to its pool.</exception>
    internal void CompositeRow(Surface target, int y, ReadOnlySpan<CoverageSpan> spans, in SpanSource source)
    {
        ArgumentNullException.ThrowIfNull(target);
        CompositeRow(target.Bytes, target, y, spans, in source);
    }

    /// <summary>Composites one run of equal coverage onto a surface.</summary>
    /// <param name="target">The surface to draw into.</param>
    /// <param name="x">The first column.</param>
    /// <param name="y">The row.</param>
    /// <param name="length">The number of pixels.</param>
    /// <param name="coverage">The 8-bit coverage.</param>
    /// <param name="source">The paint.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="target"/> was returned to its pool.</exception>
    internal void CompositeRun(Surface target, int x, int y, int length, byte coverage, in SpanSource source)
    {
        ArgumentNullException.ThrowIfNull(target);
        CompositeRun(target.Bytes, target, x, y, length, coverage, in source);
    }

    private void CompositeRow(Span<byte> bytes, Surface target, int y, ReadOnlySpan<CoverageSpan> spans, in SpanSource source)
    {
        foreach (CoverageSpan span in spans)
        {
            CompositeRun(bytes, target, span.X, y, span.Length, span.Coverage, in source);
        }
    }

    private void CompositeRun(Span<byte> bytes, Surface target, int x, int y, int length, byte coverage, in SpanSource source)
    {
        if (coverage == 0 || length <= 0 || source.IsTransparent)
        {
            SkippedRuns++;
            return;
        }

        // The run, cut to the pixels of the surface; 64-bit arithmetic so that a damaged span cannot overflow.
        LayerRect window = target.Window;
        long left = Math.Max((long)x, (long)window.Left);
        long right = Math.Min((long)x + length, (long)window.Right);
        if (y < window.Top || y >= window.Bottom || right <= left)
        {
            SkippedRuns++;
            return;
        }

        int start = (int)left;
        int count = (int)(right - left);
        Span<byte> pixels = bytes.Slice(((y - window.Top) * target.StrideBytes) + ((start - window.Left) * Surface.BytesPerPixel), count * Surface.BytesPerPixel);
        if (source.Shader is { } shader)
        {
            CompositeShaded(pixels, start, y, coverage, shader);
        }
        else
        {
            CompositeSolid(pixels, coverage, in source);
        }
    }

    private void CompositeSolid(Span<byte> pixels, byte coverage, in SpanSource source)
    {
        byte red = source.Red;
        byte green = source.Green;
        byte blue = source.Blue;
        byte alpha = source.Alpha;
        if (coverage != 255)
        {
            red = Div255.Multiply(red, coverage);
            green = Div255.Multiply(green, coverage);
            blue = Div255.Multiply(blue, coverage);
            alpha = Div255.Multiply(alpha, coverage);
        }

        if (alpha == 0)
        {
            // d + div255(d × 255) = d: the run cannot change a pixel.
            SkippedRuns++;
            return;
        }

        if (alpha == 255)
        {
            FillRuns++;
            if (Simd.Kernels == SimdKernelSet.Vector128)
            {
                SpanKernels.FillVector128(pixels, SpanKernels.Pack(red, green, blue, alpha));
            }
            else
            {
                SpanKernels.FillScalar(pixels, red, green, blue, alpha);
            }

            return;
        }

        BlendRuns++;
        if (Simd.Kernels == SimdKernelSet.Vector128)
        {
            SpanKernels.SourceOverSolidVector128(pixels, red, green, blue, alpha);
        }
        else
        {
            SpanKernels.SourceOverSolidScalar(pixels, red, green, blue, alpha);
        }
    }

    private void CompositeShaded(Span<byte> pixels, int x, int y, byte coverage, ISpanShader shader)
    {
        bool direct = coverage == 255 && shader.IsOpaque;
        if (direct)
        {
            FillRuns++;
        }
        else
        {
            BlendRuns++;
        }

        int total = pixels.Length / Surface.BytesPerPixel;

        // Sized to the run, so that the many short runs of an edge zero no more stack than they use.
        Span<byte> segment = direct ? default : stackalloc byte[Math.Min(total, MaxShaderSegment) * Surface.BytesPerPixel];
        for (int done = 0; done < total; done += MaxShaderSegment)
        {
            int count = Math.Min(MaxShaderSegment, total - done);
            Span<byte> destination = pixels.Slice(done * Surface.BytesPerPixel, count * Surface.BytesPerPixel);
            if (direct)
            {
                shader.Shade(x + done, y, destination);
                continue;
            }

            Span<byte> shaded = segment[..(count * Surface.BytesPerPixel)];
            shader.Shade(x + done, y, shaded);
            if (Simd.Kernels == SimdKernelSet.Vector128)
            {
                SpanKernels.SourceOverRowVector128(destination, shaded, coverage);
            }
            else
            {
                SpanKernels.SourceOverRowScalar(destination, shaded, coverage);
            }
        }
    }
}
