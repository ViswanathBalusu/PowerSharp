// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>The files of the workspaces: the uploads of <see cref="UploadService"/> and the artifacts of <see cref="ExportService"/>.</summary>
internal sealed class ArtifactCatalog(AgentHostOptions options, WorkspaceCatalog workspaces, UploadService uploads, ExportService exports) : IArtifactCatalog
{
    public ValueTask<UploadRecord> UploadAsync(
        Principal principal, string workspaceId, Stream content, string? fileName = null, CancellationToken cancellationToken = default)
    {
        return uploads.UploadAsync(principal, workspaceId, content, fileName, cancellationToken);
    }

    public ValueTask<IReadOnlyList<UploadRecord>> ListUploadsAsync(Principal principal, string workspaceId, CancellationToken cancellationToken = default)
    {
        return uploads.ListUploadsAsync(principal, workspaceId, cancellationToken);
    }

    public ValueTask<Stream> OpenUploadAsync(Principal principal, string workspaceId, string uploadId, CancellationToken cancellationToken = default)
    {
        return uploads.OpenUploadAsync(principal, workspaceId, uploadId, cancellationToken);
    }

    public ValueTask DeleteUploadAsync(Principal principal, string workspaceId, string uploadId, CancellationToken cancellationToken = default)
    {
        return uploads.DeleteUploadAsync(principal, workspaceId, uploadId, cancellationToken);
    }

    public ValueTask<ArtifactExportResult> ExportAsync(Principal principal, string workspaceId, JsonElement request, CancellationToken cancellationToken = default)
    {
        return exports.ExportAsync(principal, workspaceId, request, cancellationToken);
    }

    public JsonElement DescribeExportFormats()
    {
        return ExportService.Exporter.DescribeFormats();
    }

    public async ValueTask<IReadOnlyList<ArtifactRecord>> ListArtifactsAsync(Principal principal, string workspaceId, CancellationToken cancellationToken = default)
    {
        using WorkspaceAccess access = await AcquireAsync(principal, workspaceId, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<StoredFile> files = await StoreCall.RunAsync(
            () => options.ArtifactStore.ListAsync(principal, workspaceId, StoredFileKind.Artifact, cancellationToken), cancellationToken).ConfigureAwait(false);
        return Array.AsReadOnly<ArtifactRecord>([.. Present(files, options).Select(ArtifactRecord.Of)]);
    }

    public async ValueTask<ArtifactRecord> GetArtifactAsync(Principal principal, string workspaceId, string artifactId, CancellationToken cancellationToken = default)
    {
        using WorkspaceAccess access = await AcquireAsync(principal, workspaceId, cancellationToken).ConfigureAwait(false);
        return ArtifactRecord.Of(await FindAsync(principal, workspaceId, artifactId, cancellationToken).ConfigureAwait(false));
    }

    public async ValueTask<Stream> OpenArtifactAsync(Principal principal, string workspaceId, string artifactId, CancellationToken cancellationToken = default)
    {
        using WorkspaceAccess access = await AcquireAsync(principal, workspaceId, cancellationToken).ConfigureAwait(false);
        _ = await FindAsync(principal, workspaceId, artifactId, cancellationToken).ConfigureAwait(false);
        return await StoreCall.RunAsync(() => options.ArtifactStore.OpenAsync(principal, workspaceId, artifactId, cancellationToken), cancellationToken).ConfigureAwait(false)
            ?? throw HostErrors.NotFound();
    }

    /// <summary>Gets the artifacts that are still kept, the oldest first.</summary>
    internal static IEnumerable<StoredFile> Present(IReadOnlyList<StoredFile> files, AgentHostOptions options)
    {
        DateTimeOffset expiry = ExportService.GetExpiry(options);
        return files.Where(file => file.CreatedAt >= expiry).OrderBy(static file => file.CreatedAt).ThenBy(static file => file.Id, StringComparer.Ordinal);
    }

    private ValueTask<WorkspaceAccess> AcquireAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        return workspaces.AcquireAsync(principal, workspaceId, exclusive: false, cancellationToken, WorkspacePart.Record);
    }

    private async ValueTask<StoredFile> FindAsync(Principal principal, string workspaceId, string artifactId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(artifactId);
        StoredFile? file = !EntityId.Is(artifactId, EntityKind.Artifact)
            ? null
            : await StoreCall.RunAsync(() => options.ArtifactStore.GetAsync(principal, workspaceId, artifactId, cancellationToken), cancellationToken).ConfigureAwait(false);
        return file is { Kind: StoredFileKind.Artifact } && file.CreatedAt >= ExportService.GetExpiry(options) ? file : throw HostErrors.NotFound();
    }
}
