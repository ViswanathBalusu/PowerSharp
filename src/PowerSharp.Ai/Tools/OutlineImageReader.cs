// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Ai;

/// <summary>Reads the images that an outline names, only through the resolver of the caller and within limits (spec 39 rule SAF5, FR-AIS-204). Without a resolver there are none.</summary>
/// <param name="resolver">The resolver, or <see langword="null"/>.</param>
/// <param name="limits">The limits.</param>
/// <param name="cancellationToken">Cancels the reading.</param>
internal sealed class OutlineImageReader(IResourceResolver? resolver, ResourceLimits limits, CancellationToken cancellationToken) : IDisposable
{
    private readonly BlobStore _blobs = new();
    private readonly ResourceCache _cache = new();

    public void Dispose()
    {
        _cache.Dispose();
        _blobs.Dispose();
    }

    /// <summary>Reads an image.</summary>
    /// <param name="source">What the outline names, such as a URL.</param>
    /// <returns>Its bytes, or <see langword="null"/> when the resolver has none.</returns>
    internal ReadOnlyMemory<byte>? Read(string source)
    {
        if (resolver is null)
        {
            return null;
        }

        using var scope = new OperationScope(limits, DiagnosticsOptions.Default.CreateReporter(), cancellation: cancellationToken);
        var service = new ResourceResolutionService(new ResourceResolutionOptions { Resolver = resolver }, scope, _blobs, _cache);
        ResourceOutcome outcome;
        try
        {
            // The builder is synchronous, as the operations are.
            outcome = service.ResolveAsync(new ResourceReference(ResourceKind.Image, ResourcePurpose.Embed, source), cancellationToken).AsTask().GetAwaiter().GetResult();
        }
        catch (ArgumentException)
        {
            return null;
        }

        if (!outcome.IsResolved)
        {
            return null;
        }

        using Stream content = _blobs.Get(outcome.Blob!.Value).OpenRead();
        byte[] bytes = new byte[content.Length];
        content.ReadExactly(bytes);
        return bytes;
    }
}
