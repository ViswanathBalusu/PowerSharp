// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Primitives.Blobs;

/// <summary>A blob that is a byte range of the source package and is read on demand through a factory that opens the package.</summary>
internal sealed class PackageRangeBlobBacking : BlobBacking
{
    private readonly Func<Stream> _openSource;
    private readonly long _offset;

    public PackageRangeBlobBacking(Func<Stream> openSource, long offset, long length)
    {
        _openSource = openSource;
        _offset = offset;
        Length = length;
    }

    public override BlobBackingKind Kind => BlobBackingKind.PackageRange;

    public override long Length { get; }

    protected override Stream OpenReadCore()
    {
        return RangeReadStream.Open(_openSource, _offset, Length);
    }

    protected override void Release()
    {
    }
}
