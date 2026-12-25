// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Rendering.Caching;

/// <summary>
/// The 128-bit key of a rendered picture (FR-ENH-340, FR-ENH-409): a hash of what the page draws (the content hash of its display list, which
/// names the font faces and images by their content), of the options of the pixels and of the version of PowerSharp. It is the same in every
/// process that runs the same build, so a distributed store can be shared.
/// </summary>
/// <param name="Value">The hash.</param>
public readonly record struct RenderCacheKey(UInt128 Value)
{
    /// <summary>Gets the key as 32 lowercase hexadecimal digits, for use as the name of an entry in a store.</summary>
    /// <returns>The digits.</returns>
    public override string ToString()
    {
        return Value.ToString("x32", CultureInfo.InvariantCulture);
    }

    internal static string LibraryVersion { get; } =
        typeof(RenderCacheKey).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty;

    /// <summary>The key of the picture of one page.</summary>
    /// <param name="contentHash">The content hash of the display list.</param>
    /// <param name="raster">The options of the pixels.</param>
    /// <param name="limits">The limits of the backend, which can make the picture smaller.</param>
    /// <param name="backend">The backend that draws.</param>
    /// <param name="applyImageOrientation"><see cref="RenderOptions.ApplyImageOrientation"/>, which changes how pictures are decoded.</param>
    /// <param name="version">The version of PowerSharp.</param>
    internal static RenderCacheKey ForImage(
        UInt128 contentHash, RasterOptions raster, RasterLimits limits, RasterBackendKind backend, bool applyImageOrientation, string? version = null)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        WriteCommon(writer, "image", version);
        Write(writer, contentHash);
        Write(writer, raster);
        Write(writer, limits);
        writer.Write((int)backend);
        writer.Write(applyImageOrientation);
        return Finish(stream);
    }

    internal static void WriteCommon(BinaryWriter writer, string kind, string? version = null)
    {
        writer.Write(kind);
        writer.Write(version ?? LibraryVersion);
    }

    internal static void Write(BinaryWriter writer, UInt128 value)
    {
        Span<byte> bytes = stackalloc byte[16];
        BinaryPrimitives.WriteUInt128LittleEndian(bytes, value);
        writer.Write(bytes);
    }

    // Every property of RasterOptions is here but BackendOptions, whose parts that change pixels are written apart or bar the cache.
    internal static void Write(BinaryWriter writer, RasterOptions raster)
    {
        writer.Write(raster.Width ?? -1);
        writer.Write(raster.Height ?? -1);
        writer.Write(raster.Scale ?? -1f);
        writer.Write(raster.Dpi);
        writer.Write(raster.MaxLongEdge ?? -1);
        writer.Write(raster.PreserveAspectRatio);
        writer.Write((int)raster.Format);
        writer.Write(raster.IsFormatSet);
        writer.Write((int)raster.PixelFormat);
        writer.Write((int)raster.Background);
        writer.Write(raster.BackgroundColor is not null);
        if (raster.BackgroundColor is { } color)
        {
            writer.Write(color.R);
            writer.Write(color.G);
            writer.Write(color.B);
            writer.Write(color.A);
        }

        writer.Write(raster.Antialias);
        writer.Write(raster.InterpolationOverride is { } interpolation ? (int)interpolation : -1);
        writer.Write((int)raster.BlackWhite);
        writer.Write((int)raster.IndexedDither);
        writer.Write((int)raster.Simulation);
        writer.Write(raster.JpegQuality);
        writer.Write(raster.IsJpegQualitySet);
        writer.Write((int)raster.PngCompression);
        writer.Write((int)raster.TiffCompression);
        writer.Write((int)raster.Backend);
        writer.Write(raster.Region is not null);
        if (raster.Region is { } region)
        {
            writer.Write(region.X);
            writer.Write(region.Y);
            writer.Write(region.Width);
            writer.Write(region.Height);
        }
    }

    internal static RenderCacheKey Finish(MemoryStream stream)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(stream.GetBuffer().AsSpan(0, (int)stream.Length), hash);
        return new RenderCacheKey(BinaryPrimitives.ReadUInt128LittleEndian(hash));
    }

    internal static void Write(BinaryWriter writer, RasterLimits limits)
    {
        writer.Write(limits.MaxRenderPixels);
        writer.Write(limits.MaxRenderDimension);
        writer.Write(limits.MaxRasterIslandPixels);
        writer.Write(limits.MaxRasterLayerDepth);
        writer.Write(limits.MaxRasterLayerPixels);
        writer.Write(limits.MaxEffectRadiusPoints);
    }
}
