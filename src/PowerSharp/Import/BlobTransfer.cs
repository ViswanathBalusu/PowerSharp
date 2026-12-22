// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp;

/// <summary>
/// Copies blobs of one presentation into the store of another (spec 07 section 6.7 step 4, FR-DOM-283, T07.14.04). A blob is named by its content, so one that the target has is
/// neither read nor stored again.
/// </summary>
internal sealed class BlobTransfer
{
    private readonly BlobStore _source;
    private readonly BlobStore _target;
    private readonly HashSet<BlobId> _done = [];

    /// <summary>Initializes the importer.</summary>
    /// <param name="source">The store of the source.</param>
    /// <param name="target">The store of the target.</param>
    public BlobTransfer(BlobStore source, BlobStore target)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        _source = source;
        _target = target;
    }

    /// <summary>Gets the number of blobs that were copied.</summary>
    public int CopiedCount { get; private set; }

    /// <summary>Gets the number of different blobs that the target had.</summary>
    public int SharedCount { get; private set; }

    /// <summary>Makes sure that the target has a blob of the source.</summary>
    /// <param name="id">The blob, which has the same identity in both stores.</param>
    /// <returns><paramref name="id"/>.</returns>
    public BlobId Import(BlobId id)
    {
        if (!_done.Add(id))
        {
            return id;
        }

        if (_target.Contains(id))
        {
            SharedCount++;
            return id;
        }

        using Stream content = _source.Get(id).OpenRead();
        _ = _target.Add(content);
        CopiedCount++;
        return id;
    }
}
