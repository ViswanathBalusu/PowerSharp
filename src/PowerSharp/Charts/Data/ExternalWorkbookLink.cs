// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Charts;

/// <summary>
/// The only way to a linked workbook: the resource resolver that the caller of the load gave (FR-CHM-344, FR-CHM-902). Nothing here opens a file or an address; without a
/// resolver the request is denied.
/// </summary>
internal static class ExternalWorkbookLink
{
    private static readonly string[] s_accepted = ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "application/vnd.ms-excel.sheet.macroEnabled.12", "application/octet-stream"];

    /// <summary>Asks the resolver for the bytes of a linked workbook.</summary>
    /// <param name="presentation">The presentation of the chart, or <see langword="null"/>.</param>
    /// <param name="target">The link as it is written.</param>
    /// <param name="partName">The name of the chart part, or <see langword="null"/> for a chart that was not read.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The bytes, or <see langword="null"/> when the request was denied or failed.</returns>
    public static byte[]? Resolve(Presentation? presentation, string target, string? partName, OperationScope scope)
    {
        if (presentation?.ChartResources is not { } resolver)
        {
            return null;
        }

        using var cache = new ResourceCache();
        var service = new ResourceResolutionService(new ResourceResolutionOptions { Resolver = resolver }, scope, presentation.Blobs, cache);
        var reference = new ResourceReference(ResourceKind.Workbook, ResourcePurpose.Operation, target) { SourcePartName = partName, AcceptedMediaTypes = s_accepted };
        ResourceOutcome outcome = service.ResolveAsync(reference, scope.Cancellation).AsTask().GetAwaiter().GetResult();
        if (!outcome.IsResolved || outcome.Blob is not { } blob)
        {
            return null;
        }

        using Stream content = presentation.Blobs.Get(blob).OpenRead();
        using var bytes = new MemoryStream();
        content.CopyTo(bytes);
        return bytes.ToArray();
    }
}
