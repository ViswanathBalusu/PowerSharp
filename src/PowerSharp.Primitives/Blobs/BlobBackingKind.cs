// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Blobs;

/// <summary>Where a <see cref="BlobStore"/> keeps the bytes of one blob (spec 01 section 6.5).</summary>
public enum BlobBackingKind
{
    /// <summary>
    /// A range of the source package, read on demand from a stream that a factory opens. The blob takes no memory and no disk space
    /// of its own.
    /// </summary>
    PackageRange = 0,

    /// <summary>A byte array in memory; counted against <see cref="BlobStoreOptions.MaxInMemoryBytes"/>.</summary>
    Memory = 1,

    /// <summary>A temporary file that the store deletes when it is disposed; the blob did not fit in memory.</summary>
    TemporaryFile = 2,
}
