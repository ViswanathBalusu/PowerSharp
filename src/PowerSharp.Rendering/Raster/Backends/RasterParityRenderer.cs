// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Raster.Output.PostProcessing;

namespace PowerSharp.Rendering.Raster.Backends;

/// <summary>What <see cref="RasterParityRenderer.RenderBoth"/> renders with.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record RasterParityOptions
{
    /// <summary>Gets the options of the output, which both engines use. <see cref="RasterOptions.Backend"/> is not used. The default is a PNG at 96 dots per inch.</summary>
    public RasterOptions Raster { get; init; } = new();

    /// <summary>Gets a value indicating whether every engine renders the page twice and the two surfaces and the two files must be equal byte for byte. The default is <see langword="false"/>.</summary>
    public bool VerifyRepeatable { get; init; }
}

/// <summary>One page as the managed engine and a native engine render it. Dispose it to release the pixels.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class RasterParityResult : IDisposable
{
    internal RasterParityResult(RasterImage managedSurface, RenderedImage managed, RasterImage? nativeSurface, RenderedImage? native, string? fallbackReason)
    {
        ManagedSurface = managedSurface;
        Managed = managed;
        NativeSurface = nativeSurface;
        Native = native;
        FallbackReason = fallbackReason;
    }

    /// <summary>Gets the premultiplied surface that the managed engine drew, before post-processing.</summary>
    public RasterImage ManagedSurface { get; }

    /// <summary>Gets the post-processed image of the managed engine.</summary>
    public RenderedImage Managed { get; }

    /// <summary>Gets the premultiplied surface of the native engine, or <see langword="null"/> when it is not available.</summary>
    public RasterImage? NativeSurface { get; }

    /// <summary>Gets the post-processed image of the native engine, or <see langword="null"/> when it is not available.</summary>
    public RenderedImage? Native { get; }

    /// <summary>Gets why there is no native result, or <see langword="null"/> when there is one.</summary>
    public string? FallbackReason { get; }

    /// <summary>Releases the pixels.</summary>
    public void Dispose()
    {
        ManagedSurface.Dispose();
        Managed.Dispose();
        NativeSurface?.Dispose();
        Native?.Dispose();
    }
}

/// <summary>
/// Renders one display list with the managed engine and with a native one, for the parity harness (FR-RAS-354, RR-RAS-013, T25.12.04).
/// </summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public static class RasterParityRenderer
{
    /// <summary>Renders a page with both engines.</summary>
    /// <param name="page">The page.</param>
    /// <param name="options">The options of the output and whether repeatability is checked.</param>
    /// <param name="nativeFactory">The factory of the native engine, or <see langword="null"/> when there is none.</param>
    /// <param name="ct">A token that cancels the rendering.</param>
    /// <returns>The surfaces and images; the caller disposes the result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Repeatability is checked and an engine gave different bytes for the same page.</exception>
    public static RasterParityResult RenderBoth(DisplayList page, RasterParityOptions options, IRasterBackendFactory? nativeFactory, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(options);
        RasterOptions raster = options.Raster;
        RasterBackendOptions backend = raster.BackendOptions ?? RasterBackendOptions.Default;
        backend.Validate();

        (RasterImage Surface, RenderedImage Image) managed = Render(page, raster, new ManagedRasterEngine(backend), backend, options.VerifyRepeatable, ct);
        if (nativeFactory is not { IsAvailable: true })
        {
            string reason = nativeFactory is null ? "no native factory supplied" : nativeFactory.UnavailableReason ?? "no reason given";
            return new RasterParityResult(managed.Surface, managed.Image, null, null, MessageText.Sanitize(reason));
        }

        try
        {
            (RasterImage Surface, RenderedImage Image) native = Render(page, raster, nativeFactory.CreateEngine(backend), backend, options.VerifyRepeatable, ct);
            return new RasterParityResult(managed.Surface, managed.Image, native.Surface, native.Image, null);
        }
        catch
        {
            managed.Surface.Dispose();
            managed.Image.Dispose();
            throw;
        }
    }

    // Takes over the engine and disposes it.
    private static (RasterImage Surface, RenderedImage Image) Render(DisplayList page, RasterOptions options, IRasterEngine engine, RasterBackendOptions backend, bool verify, CancellationToken ct)
    {
        using (engine)
        {
            (RasterImage Surface, RenderedImage Image) first = RenderOnce(page, options, engine, backend, ct);
            if (!verify)
            {
                return first;
            }

            bool same = false;
            try
            {
                (RasterImage surface, RenderedImage image) = RenderOnce(page, options, engine, backend, ct);
                using (surface)
                using (image)
                {
                    same = SamePixels(first.Surface, surface) && first.Image.Encode().Span.SequenceEqual(image.Encode().Span);
                }
            }
            finally
            {
                if (!same)
                {
                    first.Surface.Dispose();
                    first.Image.Dispose();
                }
            }

            return same
                ? first
                : throw new InvalidOperationException($"The {RasterBackendTelemetry.Token(engine.Kind)} engine gave different bytes for two renders of the same page.");
        }
    }

    private static (RasterImage Surface, RenderedImage Image) RenderOnce(DisplayList page, RasterOptions options, IRasterEngine engine, RasterBackendOptions backend, CancellationToken ct)
    {
        RasterImage? copy = null;
        RenderedImage image = RasterPipeline.Render(
            page,
            options,
            engine,
            backend,
            0,
            ct,
            surface => copy = PixelFormatConverter.Convert(surface, PixelFormat.Rgba32Premultiplied, opaque: false, 72, 72, backend.Budget, ct));
        return (copy!, image);
    }

    private static bool SamePixels(RasterImage left, RasterImage right)
    {
        if (left.Width != right.Width || left.Height != right.Height)
        {
            return false;
        }

        for (int y = 0; y < left.Height; y++)
        {
            if (!left.GetRowSpan(y).SequenceEqual(right.GetRowSpan(y)))
            {
                return false;
            }
        }

        return true;
    }
}
