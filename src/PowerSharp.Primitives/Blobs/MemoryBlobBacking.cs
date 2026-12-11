// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Primitives.Blobs;

/// <summary>A blob that the store holds as an array in memory.</summary>
internal sealed class MemoryBlobBacking : BlobBacking
{
    private byte[]? _data;

    public MemoryBlobBacking(byte[] data)
    {
        _data = data;
        Length = data.Length;
    }

    public override BlobBackingKind Kind => BlobBackingKind.Memory;

    public override long Length { get; }

    public override bool TryGetMemory(out ReadOnlyMemory<byte> memory)
    {
        byte[]? data = _data;
        if (data is null)
        {
            memory = default;
            return false;
        }

        memory = data;
        Metrics?.RecordRead(Kind, data.Length);
        return true;
    }

    protected override Stream OpenReadCore()
    {
        byte[] data = _data ?? throw new ObjectDisposedException(nameof(MemoryBlobBacking));
        return new MemoryStream(data, 0, data.Length, writable: false);
    }

    protected override void Release()
    {
        _data = null;
    }
}
