// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Tests.Codecs;

/// <summary>
/// A decoder for the format <see cref="ImageFormat.Png"/> that reads two big-endian 32-bit numbers at offset 8 as the width and
/// height, as a real decoder reads them from its header, and then goes through the checks and the allocation of a
/// <see cref="DecodeRequest"/>. It records what it was asked.
/// </summary>
internal sealed class HeaderDecoder : IImageDecoder
{
    private static readonly byte[] s_signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public ImageFormat Format => ImageFormat.Png;

    public PixelFormat Output { get; init; } = PixelFormat.Rgba32;

    public int SpanCalls { get; private set; }

    public int StreamCalls { get; private set; }

    public int Checked { get; private set; }

    public int Created { get; private set; }

    public byte[]? StreamBytes { get; private set; }

    public DecodeSize? Size { get; private set; }

    public DecodeRequest? Request { get; private set; }

    /// <summary>Builds the bytes of an image: the PNG signature, the two numbers, and <paramref name="extra"/> further bytes with a running count.</summary>
    public static byte[] Bytes(long width, long height, int extra = 0)
    {
        byte[] bytes = new byte[16 + extra];
        s_signature.CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8), (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(12), (uint)height);
        for (int index = 16; index < bytes.Length; index++)
        {
            bytes[index] = (byte)index;
        }

        return bytes;
    }

    public RasterImage Decode(ReadOnlySpan<byte> data, DecodeRequest request)
    {
        SpanCalls++;
        return Build(data, request);
    }

    public RasterImage Decode(Stream data, DecodeRequest request)
    {
        StreamCalls++;
        using var copy = new MemoryStream();
        data.CopyTo(copy);
        StreamBytes = copy.ToArray();
        return Build(StreamBytes, request);
    }

    private RasterImage Build(ReadOnlySpan<byte> data, DecodeRequest request)
    {
        Request = request;
        if (data.Length < 16)
        {
            request.Fail(ImageFormat.Png, "The header is cut off.", data.Length);
        }

        long width = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(8));
        long height = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(12));
        DecodeSize size = request.CheckSize(ImageFormat.Png, width, height, Output);
        Checked++;
        Size = size;
        RasterImage image = request.CreateImage(size, Output);
        Created++;
        return image;
    }
}

/// <summary>An encoder that records its call and writes a marker byte.</summary>
internal sealed class MarkerEncoder : IImageEncoder
{
    public ImageFormat Format => ImageFormat.Png;

    public int Calls { get; private set; }

    public void Encode(RasterImage image, Stream output, EncoderOptions options, CancellationToken cancellationToken)
    {
        Calls++;
        output.WriteByte(0x42);
    }
}

/// <summary>Options that name a format, for the encoder dispatch.</summary>
internal sealed record MarkerOptions(ImageFormat Target) : EncoderOptions
{
    internal override ImageFormat Format => Target;
}

/// <summary>A stream over bytes that cannot seek and returns at most <see cref="Chunk"/> bytes per read.</summary>
internal sealed class ForwardOnlyStream : Stream
{
    private readonly MemoryStream _inner;

    public ForwardOnlyStream(byte[] bytes, int chunk)
    {
        _inner = new MemoryStream(bytes);
        Chunk = chunk;
    }

    public int Chunk { get; }

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        return _inner.Read(buffer, offset, Math.Min(count, Chunk));
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }
}
