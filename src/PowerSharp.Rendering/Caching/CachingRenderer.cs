// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Graphics;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Output.PostProcessing;
using PowerSharp.Rendering.Scene;
using PowerSharp.Text;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Caching;

/// <summary>Takes the pictures of the raster entry points from the store of <see cref="RenderOptions.Cache"/> (FR-ENH-340, FR-ENH-342).</summary>
internal static class CachingRenderer
{
    private const uint ImageMagic = 0x31495350;   // "PSI1"
    private const uint EncodedMagic = 0x31455350; // "PSE1"
    private const int MaxPaletteBytes = 1024;

    /// <summary>
    /// Gets whether the pixels can be cached. A materializer, budget, backend or diagnostics sink of the caller can change them or what the
    /// caller is told, and no key describes them.
    /// </summary>
    internal static bool Allows(RasterOptions raster)
    {
        return raster.BackendOptions is null or { ImageMaterializer: null, Budget: null, Diagnostics: null, PageSink: null }
            && (raster.BackendOptions is null || ReferenceEquals(raster.BackendOptions.Backends, RasterBackendOptions.Default.Backends));
    }

    /// <summary>Gets the options to build a page with when its picture is cached: links and structure draw nothing and have no content hash.</summary>
    internal static RenderOptions SceneOptions(RenderOptions options)
    {
        return options with { EmitLinks = false, Structure = StructureMode.None };
    }

    /// <summary>Gets the font provider that a session with these options uses, or <see langword="null"/> when each session makes its own.</summary>
    internal static IFontProvider? SharedFonts(Presentation presentation, RenderOptions options, IFontProvider? given)
    {
        return given ?? (options.Fonts == FontOptions.Default ? SessionFonts.OfLoad(presentation) : null);
    }

    /// <summary>Gets what the content of the page of a slide depends on in the options: the store and the parallelism draw nothing.</summary>
    internal static object ContentRequest(RenderOptions render)
    {
        return render with { Cache = null, Progress = null, MaxDegreeOfParallelism = null };
    }

    /// <summary>Renders a slide to an image, from the cache when it can.</summary>
    internal static RenderedImage RenderImage(
        Presentation presentation, Slide slide, PageRef page, RasterOptions raster, RenderOptions render, IFontProvider? fonts, CancellationToken ct)
    {
        IRenderCacheStore store = render.Cache!;
        if (RasterSimulation.RequiresGrayscaleScene(raster))
        {
            render = render with { ColorMode = OutputColorMode.Grayscale };
        }

        var clock = new ClockProbe(render.Time);
        using var dispatch = new RasterDispatch(presentation, raster, SceneOptions(render) with { Time = clock }, fonts);
        var memo = SlideSceneMemo.For(presentation);
        SlideMemoKey? memoKey = MemoKey(slide, ContentRequest(render), render, fonts);
        SlideStamp stamp = memo.StampOf(slide);
        RenderCacheKey? looked = null;
        if (memoKey is { } known && memo.TryGet(known, out ContentOfSlide? content))
        {
            looked = ImageKey(dispatch, content!.Hash, render);
            if (ReadImage(store, looked.Value, dispatch, ct) is { } remembered)
            {
                return remembered;
            }
        }

        ScenePage built = dispatch.Session.BuildPage(page, ct);
        if (TryHash(built.DisplayList) is not { } hash)
        {
            return dispatch.Render(built, ct);
        }

        if (memoKey is { } key && !clock.WasRead)
        {
            memo.Set(key, stamp, new ContentOfSlide(hash));
        }

        RenderCacheKey cacheKey = ImageKey(dispatch, hash, render);
        if (cacheKey != looked && ReadImage(store, cacheKey, dispatch, ct) is { } stored)
        {
            return stored;
        }

        RenderedImage image = dispatch.Render(built, ct);
        Write(store, cacheKey, Pack(cacheKey, image), ct);
        return image;
    }

    /// <summary>Gets the key of a memo entry, or <see langword="null"/> when the slide must be built every time.</summary>
    internal static SlideMemoKey? MemoKey(Slide slide, object request, RenderOptions render, IFontProvider? fonts)
    {
        return SlideSceneMemo.Allows(render) && SharedFonts(slide.HomePresentation, render, fonts) is { } provider
            ? new SlideMemoKey(slide, request, provider, provider.Version)
            : null;
    }

    /// <summary>Gets the content hash of a display list, or <see langword="null"/> when it has none.</summary>
    internal static UInt128? TryHash(DisplayList list)
    {
        try
        {
            return list.ContentHash;
        }
        catch (Exception exception) when (exception is NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Gets an encoded image of a size from the store.</summary>
    internal static ReadOnlyMemory<byte>? ReadEncoded(IRenderCacheStore store, RenderCacheKey key, int width, int height, CancellationToken ct)
    {
        if (Read(store, key, ct) is not { Length: > 28 } value)
        {
            return null;
        }

        using var reader = new BinaryReader(new MemoryStream(value.Span[..28].ToArray()));
        return reader.ReadUInt32() == EncodedMagic && ReadKey(reader) == key.Value && reader.ReadInt32() == width && reader.ReadInt32() == height
            ? value[28..]
            : null;
    }

    internal static void WriteEncoded(IRenderCacheStore store, RenderCacheKey key, int width, int height, ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        using var stream = new MemoryStream(data.Length + 28);
        using var writer = new BinaryWriter(stream);
        writer.Write(EncodedMagic);
        RenderCacheKey.Write(writer, key.Value);
        writer.Write(width);
        writer.Write(height);
        writer.Write(data.Span);
        Write(store, key, stream.GetBuffer().AsMemory(0, (int)stream.Length), ct);
    }

    private static RenderCacheKey ImageKey(RasterDispatch dispatch, UInt128 hash, RenderOptions render)
    {
        return RenderCacheKey.ForImage(hash, dispatch.Raster, dispatch.BackendOptions.Limits, dispatch.EngineKind, render.ApplyImageOrientation);
    }

    // The pixels, not an image file: any format can then be saved from the picture, with the bytes of a fresh one.
    private static ReadOnlyMemory<byte> Pack(RenderCacheKey key, RenderedImage image)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            RasterImage pixels = image.Pixels;
            writer.Write(ImageMagic);
            RenderCacheKey.Write(writer, key.Value);
            writer.Write(pixels.Width);
            writer.Write(pixels.Height);
            writer.Write((int)pixels.PixelFormat);
            writer.Write((int)image.Format);
            writer.Write(image.BlackWhite is { } conversion ? (int)conversion : -1);
            writer.Write((int)image.Backend);
            writer.Write(image.Dpi);
            writer.Write(pixels.DpiX);
            writer.Write(pixels.DpiY);
            writer.Write(image.Palette.Length);
            writer.Write(image.Palette.Span);
            writer.Flush();
            using var deflate = new DeflateStream(stream, CompressionLevel.Fastest, leaveOpen: true);
            for (int y = 0; y < pixels.Height; y++)
            {
                deflate.Write(pixels.GetRowSpan(y));
            }
        }

        return stream.GetBuffer().AsMemory(0, (int)stream.Length);
    }

    // A value of a store is input like any other: it is checked before anything is allocated, and a damaged one is a miss.
    private static RenderedImage? ReadImage(IRenderCacheStore store, RenderCacheKey key, RasterDispatch dispatch, CancellationToken ct)
    {
        if (Read(store, key, ct) is not { } value)
        {
            return null;
        }

        RasterImage? pixels = null;
        try
        {
            using var stream = new MemoryStream(value.ToArray(), writable: false);
            using var reader = new BinaryReader(stream);
            if (reader.ReadUInt32() != ImageMagic || ReadKey(reader) != key.Value)
            {
                return null;
            }

            int width = reader.ReadInt32();
            int height = reader.ReadInt32();
            var layout = (PowerSharp.Imaging.PixelFormat)reader.ReadInt32();
            var format = (RasterPixelFormat)reader.ReadInt32();
            int conversion = reader.ReadInt32();
            var backend = (RasterBackendKind)reader.ReadInt32();
            float dpi = reader.ReadSingle();
            double dpiX = reader.ReadDouble();
            double dpiY = reader.ReadDouble();
            int paletteLength = reader.ReadInt32();
            RasterLimits limits = dispatch.BackendOptions.Limits;
            if (width <= 0 || height <= 0 || width > limits.MaxRenderDimension || height > limits.MaxRenderDimension
                || (long)width * height > limits.MaxRenderPixels || paletteLength is < 0 or > MaxPaletteBytes
                || !Enum.IsDefined(layout) || !Enum.IsDefined(format) || !Enum.IsDefined(backend))
            {
                return null;
            }

            byte[] palette = reader.ReadBytes(paletteLength);
            pixels = RasterImage.Create(width, height, layout, dpiX, dpiY, budget: null);
            using (var deflate = new DeflateStream(stream, CompressionMode.Decompress, leaveOpen: true))
            {
                for (int y = 0; y < height; y++)
                {
                    deflate.ReadExactly(pixels.GetRowSpan(y));
                }

                if (deflate.ReadByte() >= 0)
                {
                    pixels.Dispose();
                    return null;
                }
            }

            var converted = new ConvertedPixels(pixels, palette, conversion < 0 ? null : (BlackWhiteConversion)conversion);
            return new RenderedImage(
                converted, format, dpi, dispatch.Raster, dispatch.Session.PresentationVersion, backend, dispatch.BackendOptions.Diagnostics);
        }
        catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException or ArgumentException)
        {
            pixels?.Dispose();
            return null;
        }
    }

    internal static UInt128 ReadKey(BinaryReader reader)
    {
        return System.Buffers.Binary.BinaryPrimitives.ReadUInt128LittleEndian(reader.ReadBytes(16));
    }

    internal static ReadOnlyMemory<byte>? Read(IRenderCacheStore store, RenderCacheKey key, CancellationToken ct)
    {
        ValueTask<ReadOnlyMemory<byte>?> task = store.GetAsync(key, ct);
        return task.IsCompletedSuccessfully ? task.Result : task.AsTask().GetAwaiter().GetResult();
    }

    internal static void Write(IRenderCacheStore store, RenderCacheKey key, ReadOnlyMemory<byte> value, CancellationToken ct)
    {
        ValueTask task = store.SetAsync(key, value, ct);
        if (!task.IsCompletedSuccessfully)
        {
            task.AsTask().GetAwaiter().GetResult();
        }
    }
}

/// <summary>The content hash of the page of an unchanged slide.</summary>
internal sealed record ContentOfSlide(UInt128 Hash);

/// <summary>A clock that tells whether a page asked it for the time: such a page changes without a change of the presentation.</summary>
internal sealed class ClockProbe(TimeProvider inner) : TimeProvider
{
    private int _read;

    internal bool WasRead => Volatile.Read(ref _read) != 0;

    public override TimeZoneInfo LocalTimeZone
    {
        get
        {
            Volatile.Write(ref _read, 1);
            return inner.LocalTimeZone;
        }
    }

    public override DateTimeOffset GetUtcNow()
    {
        Volatile.Write(ref _read, 1);
        return inner.GetUtcNow();
    }
}
