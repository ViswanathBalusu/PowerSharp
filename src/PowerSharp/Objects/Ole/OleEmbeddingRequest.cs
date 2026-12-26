// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Objects;

/// <summary>What to embed in an OLE object.</summary>
/// <param name="Data">The bytes of the file.</param>
/// <param name="FileName">Its name; a path before it is dropped.</param>
/// <param name="ProgId">The programmatic identifier of an OOXML document, or <see langword="null"/> for the one of its type. Other files are <c>Package</c> objects.</param>
/// <param name="ContentType">The content type, or <see langword="null"/> to go by the extension.</param>
public sealed record OleEmbeddingRequest(ReadOnlyMemory<byte> Data, string FileName, string? ProgId = null, string? ContentType = null);

/// <summary>What happens to the preview when the data of an OLE object is replaced.</summary>
/// <remarks>Maps to <c>p:oleObj/p:pic</c> (ECMA-376 Part 1, PresentationML).</remarks>
public enum OlePreviewPolicy
{
    /// <summary>The preview stays and is marked as stale.</summary>
    /// <remarks>Maps to <c>p:oleObj/p:pic</c> (ECMA-376 Part 1, PresentationML).</remarks>
    Keep = 0,

    /// <summary>The preview is replaced by an icon.</summary>
    /// <remarks>Maps to <c>p:oleObj/p:pic</c> (ECMA-376 Part 1, PresentationML).</remarks>
    Replace = 1,
}

/// <summary>Makes the data and the icons of new OLE objects.</summary>
internal static class OleEmbeddingFactory
{
    /// <summary>Makes the part of a request: an OOXML document as it is, every other file as a <c>Package</c> compound file.</summary>
    /// <param name="presentation">The presentation whose store gets the bytes.</param>
    /// <param name="request">The request.</param>
    /// <returns>The data, with its programmatic identifier and its name.</returns>
    internal static OleEmbeddedData Create(Presentation presentation, OleEmbeddingRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrEmpty(request.FileName, nameof(request));
        string name = NativeDataExtractor.Sanitize(request.FileName);
        if (OoxmlEmbedding.Detect(request.Data.Span, name, request.ContentType) is { } type)
        {
            using var content = new MemoryStream(request.Data.ToArray(), writable: false);
            return new OleEmbeddedData(presentation.Blobs.Add(content), OleDataKind.OoxmlPackage)
            {
                ContentType = type.ContentType,
                Extension = type.Extension,
                ProgId = request.ProgId ?? type.ProgId,
                ObjectName = name,
                Home = presentation,
            };
        }

        if (request.ProgId is not (null or PackageObjectWriter.PackageProgId))
        {
            throw new ArgumentException("A file that is no OOXML document is embedded as a Package object, so its programmatic identifier is Package.", nameof(request));
        }

        using var package = new MemoryStream(PackageObjectWriter.Write(name, request.Data.Span), writable: false);
        return new OleEmbeddedData(presentation.Blobs.Add(package), OleDataKind.CompoundFile) { ProgId = PackageObjectWriter.PackageProgId, ObjectName = name, Home = presentation };
    }

    /// <summary>Draws the icon of an object with the registered renderer, or else a plain page.</summary>
    /// <param name="presentation">The presentation that gets the image.</param>
    /// <param name="label">The label.</param>
    /// <param name="progId">The programmatic identifier.</param>
    /// <param name="size">The size of the frame.</param>
    /// <returns>The picture.</returns>
    internal static PictureFill Icon(Presentation presentation, string label, string? progId, Size2D size)
    {
        ReadOnlyMemory<byte> icon = presentation.OleIconRenderer?.RenderIcon(new OleIconRequest(label, progId, size)) ?? default;
        return new PictureFill(new Blip(presentation.Images.Add(icon.IsEmpty ? DefaultIcon() : icon).Reference), null, new StretchMode(null));
    }

    // A 48 by 64 page with a folded corner as a gray-scale PNG (W3C PNG specification).
    private static byte[] DefaultIcon()
    {
        const int Width = 48;
        const int Height = 64;
        const int Fold = 14;
        byte[] rows = new byte[(Width + 1) * Height];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int corner = x - (Width - Fold) - y;
                bool isEdge = x is 0 or Width - 1 || y is 0 or Height - 1 || corner == 0 || (y == Fold && x >= Width - Fold) || (x == Width - Fold && y <= Fold);
                rows[(y * (Width + 1)) + 1 + x] = corner > 0 || isEdge ? (byte)(isEdge ? 0x60 : 0xFF) : (byte)0xEE;
            }
        }

        return EncodeGrayPng(Width, Height, rows);
    }

    /// <summary>Writes a gray-scale PNG of 8 bits (W3C PNG specification).</summary>
    /// <param name="width">The width, at most 255.</param>
    /// <param name="height">The height, at most 255.</param>
    /// <param name="rows">The rows, each a filter byte of 0 followed by the pixels.</param>
    /// <returns>The file.</returns>
    internal static byte[] EncodeGrayPng(int width, int height, byte[] rows)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.NoCompression, leaveOpen: true))
        {
            zlib.Write(rows);
        }

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(png, "IHDR", [0, 0, 0, (byte)width, 0, 0, 0, (byte)height, 8, 0, 0, 0, 0]);
        Chunk(png, "IDAT", compressed.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(MemoryStream png, string type, ReadOnlySpan<byte> data)
    {
        byte[] chunk = new byte[data.Length + 12];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length);
        Encoding.ASCII.GetBytes(type, chunk.AsSpan(4));
        data.CopyTo(chunk.AsSpan(8));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + data.Length), System.IO.Hashing.Crc32.HashToUInt32(chunk.AsSpan(4, data.Length + 4)));
        png.Write(chunk);
    }
}
