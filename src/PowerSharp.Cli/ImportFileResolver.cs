// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Cli;

/// <summary>
/// Reads the files that the import operations of a batch name with <c>path</c> (FR-AIS-104): those in the folder of the batch and below it, because the user named the batch and not what
/// it says. Other operations get no file.
/// </summary>
internal sealed class ImportFileResolver : IResourceResolver
{
    private readonly IResourceResolver _files;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="folder">The folder of the batch.</param>
    public ImportFileResolver(string folder)
    {
        _files = ResourceResolvers.FileSystem(new FileSystemResolverOptions([Path.GetFullPath(folder)]));
    }

    /// <inheritdoc/>
    public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
    {
        return request is { Kind: ResourceKind.Document or ResourceKind.Workbook, Purpose: ResourcePurpose.Embed }
            ? _files.ResolveAsync(request, cancellationToken)
            : ValueTask.FromResult<ResourceResolution>(new ResourceResolution.Denied("Only the import operations read files."));
    }
}
