// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Graphics.Testing;

/// <summary>
/// A conformance scene that has been read (T03.12.01, TR-DLS-002): its manifest entry, its display list, and the bytes of the images that
/// the scene file refers to by name. <see cref="ConformanceScenes.Load(string)"/> creates it.
/// </summary>
public sealed class ConformanceScene
{
    internal ConformanceScene(ConformanceSceneInfo info, DisplayList list, IReadOnlyDictionary<BlobId, ReadOnlyMemory<byte>> assets)
    {
        Info = info;
        List = list;
        Assets = assets;
    }

    /// <summary>Gets the manifest entry of the scene.</summary>
    public ConformanceSceneInfo Info { get; }

    /// <summary>Gets the display list that the scene file describes.</summary>
    public DisplayList List { get; }

    /// <summary>
    /// Gets the bytes of the images that the scene file names with <c>@name</c>, by their <see cref="BlobId"/>, which is the digest that
    /// the display list holds. A test that renders the scene gives these bytes to its image materializer.
    /// </summary>
    public IReadOnlyDictionary<BlobId, ReadOnlyMemory<byte>> Assets { get; }

    /// <inheritdoc />
    public override string ToString()
    {
        return Info.Name;
    }
}
