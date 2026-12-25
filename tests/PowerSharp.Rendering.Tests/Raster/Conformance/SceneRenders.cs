// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.Intrinsics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Rendering.Tests.Raster.Conformance;

/// <summary>
/// The conformance scenes and the typical slide, drawn by backends that the determinism and equivalence tests set up (T25.13.03, T25.14.08). The settings are those of
/// <c>tools/RegenerateRasterGoldens</c>, so that a surface can also be compared with its committed hash.
/// </summary>
internal sealed class SceneRenders : IDisposable
{
    /// <summary>The name of the typical slide of T03.11.01, which is not in the library and has no committed hash.</summary>
    internal const string TypicalSlide = "typical-slide";

    private readonly BlobStore _blobs = new();
    private readonly Dictionary<string, DisplayList> _pages = new(StringComparer.Ordinal);
    private readonly int? _width;
    private readonly TypicalPictures _pictures;
    private readonly RequiredImages _images;

    /// <summary>Loads scenes.</summary>
    /// <param name="names">The names of the scenes; <see cref="TypicalSlide"/> is one of them.</param>
    /// <param name="width">The forced SIMD width of every backend, also of the one that draws vector images, or <see langword="null"/> for that of the processor.</param>
    internal SceneRenders(IEnumerable<string> names, int? width = null)
    {
        foreach (string name in names)
        {
            if (name == TypicalSlide)
            {
                _pages.Add(name, TypicalSlideScene.Build());
                continue;
            }

            ConformanceScene scene = ConformanceScenes.Load(name);
            foreach (ReadOnlyMemory<byte> asset in scene.Assets.Values)
            {
                _ = _blobs.Add(asset.Span);
            }

            _pages.Add(name, scene.List);
        }

        _width = width;
        var vectors = new ManagedRasterBackend(new RasterBackendOptions { ForcedSimdWidth = width });
        var decoder = new ImageMaterializer(new ImageMaterializerOptions { Blobs = _blobs, Rasterizer = vectors, PlaceholderForUndecodable = false });
        _pictures = new TypicalPictures(decoder);
        _images = new RequiredImages(_pictures);
    }

    /// <summary>Gets the committed hashes of the surfaces of the library, by resolution and name.</summary>
    internal static IReadOnlyDictionary<string, string> CommittedHashes { get; } = ReadHashes();

    /// <summary>Gets the pages by name.</summary>
    internal IReadOnlyDictionary<string, DisplayList> Pages => _pages;

    /// <summary>Tells why the processor cannot show anything about a width of its own, or gives <see langword="null"/> when it has the width.</summary>
    internal static string? WhyUnsupported(int width)
    {
        bool isAccelerated = width switch
        {
            0 => true,
            128 => Vector128.IsHardwareAccelerated,
            256 => Vector256.IsHardwareAccelerated,
            _ => Vector512.IsHardwareAccelerated,
        };
        return isAccelerated ? null : string.Create(CultureInfo.InvariantCulture, $"the processor, or the settings of the runtime, have no vectors of {width} bits");
    }

    /// <summary>Creates a backend.</summary>
    /// <param name="hasCaches">Whether it keeps glyph masks and stroke outlines.</param>
    internal ManagedRasterBackend CreateBackend(bool hasCaches = true)
    {
        var options = new RasterBackendOptions { ImageMaterializer = _images, ForcedSimdWidth = _width };
        return new ManagedRasterBackend(hasCaches ? options : options with { GlyphCacheBytes = 0, StrokeOutlineCacheBytes = 0 });
    }

    /// <summary>Draws a page on its background, where every pixel is opaque, so that the picture has the bytes of the premultiplied surface.</summary>
    internal RenderedImage Draw(ManagedRasterBackend backend, string name, int dpi)
    {
        return Draw(backend, name, _pages[name], dpi);
    }

    /// <summary>Draws a page that was made from a scene.</summary>
    internal RenderedImage Draw(ManagedRasterBackend backend, string name, DisplayList page, int dpi)
    {
        RenderedImage image = backend.Render(page, new RasterOptions { Dpi = dpi, Background = RasterBackground.Page, PixelFormat = RasterPixelFormat.Rgba32, Format = RasterFormat.Png });
        _images.ThrowIfAnyFailed(name);
        return image;
    }

    /// <summary>
    /// Makes a page that draws a scene, covers it with white and draws it again, or, for the comparison, only the last two. The gradient tables and stroke outlines belong to
    /// a page, so the second time they are there already.
    /// </summary>
    internal static DisplayList OnWhite(DisplayList scene, bool drawFirst)
    {
        var builder = new DisplayListBuilder(scene.PageSize);
        SubListId list = builder.ImportSubList(scene);
        if (drawFirst)
        {
            builder.DrawList(list);
        }

        // Past the edges, so that no pixel is covered in part.
        float right = scene.PageSize.Width + 10;
        float bottom = scene.PageSize.Height + 10;
        PathId everything = builder.AddPath(new PathBuilder().MoveTo(new Vector2(-10, -10)).LineTo(new Vector2(right, -10)).LineTo(new Vector2(right, bottom)).LineTo(new Vector2(-10, bottom)).Close().ToPath());
        builder.FillPath(everything, builder.AddPaint(new SolidPaint(new ColorF(1f, 1f, 1f, 1f))));
        builder.DrawList(list);
        return builder.Build();
    }

    /// <summary>Compares two pictures.</summary>
    /// <returns><see langword="null"/> when they are the same, otherwise the first pixel that differs and the kernels of both.</returns>
    internal static string? Difference(RenderedImage expected, ManagedRasterBackend expectedBy, RenderedImage actual, ManagedRasterBackend actualBy)
    {
        var difference = ImageDiff.Compare(expected.Pixels, actual.Pixels);
        return difference.IsEqual ? null : $"{difference}, {expectedBy.Simd.Describe()} against {actualBy.Simd.Describe()} kernels";
    }

    /// <summary>Hashes the pixels as the tool that writes the goldens does.</summary>
    internal static string Hash(RenderedImage image)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int y = 0; y < image.Height; y++)
        {
            hash.AppendData(image.Pixels.GetRowSpan(y));
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _pictures.Dispose();
        _blobs.Dispose();
    }

    private static Dictionary<string, string> ReadHashes()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(System.IO.Path.Combine(ConformanceScenes.SceneDirectory, "golden", "hashes.json")));
        return document.RootElement.GetProperty("surfaces").EnumerateObject().ToDictionary(static surface => surface.Name, static surface => surface.Value.GetString()!, StringComparer.Ordinal);
    }

    /// <summary>The pictures of the typical slide are names without content; they become a pattern with an alpha channel. Everything else is decoded.</summary>
    private sealed class TypicalPictures(IImageMaterializer inner) : IImageMaterializer, IDisposable
    {
        private static readonly BlobId[] s_pictures = [BlobId.Compute("typical slide picture 1"u8), BlobId.Compute("typical slide picture 2"u8)];

        // The memory of the pictures is not what these tests look at.
        private readonly ResourceBudget _budget = new(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);

        public void Dispose()
        {
            _budget.Dispose();
        }

        public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
        {
            int picture = Array.FindIndex(s_pictures, id => image.Source.Equals(id));
            if (picture < 0)
            {
                return inner.Materialize(image, targetPixelSize, cancellationToken);
            }

            const int Width = 61;
            const int Height = 47;
            RentedBuffer<byte> buffer = _budget.Buffers.Rent<byte>(Width * Height * 4);
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    int alpha = 255 - ((x + (y * picture)) % 200);
                    Span<byte> pixel = buffer.Span.Slice(((y * Width) + x) * 4, 4);
                    pixel[0] = (byte)(x * 4 * alpha / 255);
                    pixel[1] = (byte)(y * 5 * alpha / 255);
                    pixel[2] = (byte)(((x ^ y) & 63) * 4 * alpha / 255);
                    pixel[3] = (byte)alpha;
                }
            }

            return new MaterializedImage(buffer, new Size2I(Width, Height), Width * 4);
        }
    }
}
