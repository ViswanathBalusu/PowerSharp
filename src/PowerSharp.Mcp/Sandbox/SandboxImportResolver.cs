// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Mcp.Sandbox;

/// <summary>
/// Reads the files that the import operations and <c>describe_import_source</c> name with <c>path</c> (spec 31 section 12.3), and only those: a path goes through the
/// <see cref="PathSandbox"/> of the principal as that of <c>open_presentation</c> does. Pictures, media, linked files and everything else that a deck or an outline names are refused.
/// </summary>
internal sealed class SandboxImportResolver(SandboxProvider sandboxes, string principal) : IResourceResolver
{
    public async ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Kind is not (ResourceKind.Document or ResourceKind.Workbook) || request.Purpose != ResourcePurpose.Embed)
        {
            return new ResourceResolution.Denied("Only the import operations read files.");
        }

        try
        {
            // The file is opened here and handed over, so nothing can change between the check and the reading.
            FileStream file = await sandboxes.For(principal).OpenInputAsync(request.Target, cancellationToken).ConfigureAwait(false);
            if (file.Length > request.MaxBytes)
            {
                await file.DisposeAsync().ConfigureAwait(false);
                return new ResourceResolution.Denied("The file is too large.");
            }

            return new ResourceResolution.Provided(new ResourceContent(_ => ValueTask.FromResult<Stream>(file), file.Length, null));
        }
        catch (ToolFailureException failure)
        {
            return failure.Error.Code == PathSandbox.NotFound
                ? new ResourceResolution.NotFound("There is no such file.")
                : new ResourceResolution.Denied("The path is outside the allowed directories.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The message of the exception has the full path.
            return new ResourceResolution.NotFound("The file cannot be read.");
        }
    }
}
