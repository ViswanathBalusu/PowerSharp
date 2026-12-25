// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Testing.Parity;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Raster.Parity;

/// <summary>
/// A raster engine as a backend of the parity harness: the managed one, or the one of a factory. PowerSharp.Rendering.Native.Tests compiles this file too, for the comparison with
/// the native core (T36.07.01).
/// </summary>
internal sealed class RasterParityBackend : IParityBackend, IDisposable
{
    private readonly BlobStore _blobs = new();
    private readonly RequiredImages _images;
    private readonly RasterBackendOptions _options;
    private readonly IRasterBackendFactory? _factory;

    public RasterParityBackend(string name, ConformanceScene? scene = null, IRasterBackendFactory? factory = null)
    {
        Name = name;
        _factory = factory;
        foreach (ReadOnlyMemory<byte> asset in scene?.Assets.Values ?? [])
        {
            _ = _blobs.Add(asset.Span);
        }

        _images = new RequiredImages(new ImageMaterializer(new ImageMaterializerOptions { Blobs = _blobs, Rasterizer = new ManagedRasterBackend(), PlaceholderForUndecodable = false }));
        _options = new RasterBackendOptions { ImageMaterializer = _images };
    }

    public string Name { get; }

    public RgbaImage Render(DisplayList page, float dpi)
    {
        using RasterParityResult result = RenderPage(page, dpi);
        return ToImage(_factory is null ? result.ManagedSurface : NativeSurface(result));
    }

    /// <summary>Renders a page with the managed engine and that of the factory, each once; <see cref="Render(DisplayList, float)"/> of two backends draws the managed picture twice.</summary>
    public (RgbaImage Managed, RgbaImage Native) RenderBoth(DisplayList page, float dpi)
    {
        using RasterParityResult result = RenderPage(page, dpi);
        return (ToImage(result.ManagedSurface), ToImage(NativeSurface(result)));
    }

    /// <summary>Renders a raster island (FR-TST-263).</summary>
    public RgbaImage Render(IslandRequest request)
    {
        using IRasterEngine? engine = _factory?.CreateEngine(_options);
        IRasterIslandRenderer renderer = engine is null ? new ManagedRasterBackend(_options) : engine;
        using RasterIsland island = renderer.Render(request, default);
        _images.ThrowIfAnyFailed(Name);
        RgbaImage image = new(island.PixelSize.Width, island.PixelSize.Height);
        for (int y = 0; y < image.Height; y++)
        {
            island.Image.Pixels.Slice(y * island.Image.Stride, image.Width * 4).CopyTo(image.Pixels.AsSpan(y * image.Width * 4));
        }

        return image;
    }

    public void Dispose()
    {
        _blobs.Dispose();
    }

    private static RgbaImage ToImage(RasterImage surface)
    {
        RgbaImage image = new(surface.Width, surface.Height);
        for (int y = 0; y < surface.Height; y++)
        {
            surface.GetRowSpan(y)[..(surface.Width * 4)].CopyTo(image.Pixels.AsSpan(y * surface.Width * 4));
        }

        return image;
    }

    private RasterImage NativeSurface(RasterParityResult result)
    {
        return result.NativeSurface ?? throw new InvalidOperationException($"{Name}: {result.FallbackReason}");
    }

    private RasterParityResult RenderPage(DisplayList page, float dpi)
    {
        RasterParityOptions options = new()
        {
            Raster = new RasterOptions { Dpi = dpi, Background = RasterBackground.Page, PixelFormat = RasterPixelFormat.Rgba32, BackendOptions = _options },
        };
        RasterParityResult result = RasterParityRenderer.RenderBoth(page, options, _factory);
        try
        {
            _images.ThrowIfAnyFailed(Name);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }
}
