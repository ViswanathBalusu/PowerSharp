// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>
/// Takes files from people into workspaces (FR-AGT-164). A file goes to a temporary file first, within its limit of size, is looked at there, and is in the store only when the
/// host takes it. No name of a client is ever part of a path.
/// </summary>
internal sealed class UploadService(AgentHostOptions options, WorkspaceCatalog workspaces) : IArtifactCatalog
{
    private readonly ContentTypeSniffer _sniffer = new(options.Session.Limits);
    private readonly Lock _lock = new();
    private readonly Dictionary<string, int> _running = new(StringComparer.Ordinal);

    public async ValueTask<UploadRecord> UploadAsync(
        Principal principal, string workspaceId, Stream content, string? fileName = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        // Asked before anything is read, and again when the file is stored.
        using (WorkspaceAccess access = await AcquireAsync(principal, workspaceId, exclusive: false, cancellationToken).ConfigureAwait(false))
        {
            RequireRoom(await ListAsync(access, cancellationToken).ConfigureAwait(false));
        }

        Enter(principal);
        try
        {
            long limit = options.Limits.MaxDeckUploadBytes;
            SpoolFile spool = await SpoolFile.CreateAsync(content, LimitFor, ContentTypeSniffer.HeadBytes, cancellationToken).ConfigureAwait(false) ?? throw TooLarge();
            await using (spool.ConfigureAwait(false))
            {
                ContentType type = await _sniffer.FindAsync(spool.Rewind(), cancellationToken).ConfigureAwait(false)
                    ?? throw HostErrors.UploadRejected("The host takes decks that it can open, pictures, plain text, Markdown and CSV in UTF-8.");
                if (type.Type != UploadType.Deck && spool.Length > options.Limits.MaxFileUploadBytes)
                {
                    throw TooLarge();
                }

                using WorkspaceAccess access = await AcquireAsync(principal, workspaceId, exclusive: true, cancellationToken).ConfigureAwait(false);
                RequireRoom(await ListAsync(access, cancellationToken).ConfigureAwait(false));
                var file = new StoredFile(
                    EntityId.New(options.IdSource, EntityKind.Upload), StoredFileKind.Upload, type.NameFor(fileName), type.MediaType, options.TimeProvider.GetUtcNow())
                {
                    Check = type.Check,
                };
                return UploadRecord.Of(await StoreCall.RunAsync(
                    () => options.ArtifactStore.CreateAsync(principal, workspaceId, file, spool.CopyToAsync, cancellationToken), cancellationToken).ConfigureAwait(false));
            }

            long LimitFor(ReadOnlySpan<byte> head)
            {
                return ContentTypeSniffer.CanBeDeck(head) ? limit : options.Limits.MaxFileUploadBytes;
            }
        }
        finally
        {
            Leave(principal);
        }
    }

    public async ValueTask<IReadOnlyList<UploadRecord>> ListUploadsAsync(Principal principal, string workspaceId, CancellationToken cancellationToken = default)
    {
        using WorkspaceAccess access = await AcquireAsync(principal, workspaceId, exclusive: false, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<StoredFile> files = await ListAsync(access, cancellationToken).ConfigureAwait(false);
        return Array.AsReadOnly<UploadRecord>([.. files.OrderBy(static file => file.CreatedAt).ThenBy(static file => file.Id, StringComparer.Ordinal).Select(UploadRecord.Of)]);
    }

    public async ValueTask<Stream> OpenUploadAsync(Principal principal, string workspaceId, string uploadId, CancellationToken cancellationToken = default)
    {
        using WorkspaceAccess access = await AcquireAsync(principal, workspaceId, exclusive: false, cancellationToken).ConfigureAwait(false);
        await RequireAsync(access, uploadId, cancellationToken).ConfigureAwait(false);
        return await StoreCall.RunAsync(() => options.ArtifactStore.OpenAsync(principal, workspaceId, uploadId, cancellationToken), cancellationToken).ConfigureAwait(false)
            ?? throw HostErrors.NotFound();
    }

    public async ValueTask DeleteUploadAsync(Principal principal, string workspaceId, string uploadId, CancellationToken cancellationToken = default)
    {
        using WorkspaceAccess access = await AcquireAsync(principal, workspaceId, exclusive: true, cancellationToken).ConfigureAwait(false);
        await RequireAsync(access, uploadId, cancellationToken).ConfigureAwait(false);
        _ = await StoreCall.RunAsync(() => options.ArtifactStore.DeleteAsync(principal, workspaceId, uploadId, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    private static AgentHostException TooLarge()
    {
        return HostErrors.UploadRejected("The file is larger than the host allows.");
    }

    private ValueTask<WorkspaceAccess> AcquireAsync(Principal principal, string workspaceId, bool exclusive, CancellationToken cancellationToken)
    {
        return workspaces.AcquireAsync(principal, workspaceId, exclusive, cancellationToken, WorkspacePart.Record);
    }

    private ValueTask<IReadOnlyList<StoredFile>> ListAsync(WorkspaceAccess access, CancellationToken cancellationToken)
    {
        return StoreCall.RunAsync(
            () => options.ArtifactStore.ListAsync(access.Workspace.Owner.Principal, access.Workspace.Id, StoredFileKind.Upload, cancellationToken), cancellationToken);
    }

    private async ValueTask RequireAsync(WorkspaceAccess access, string uploadId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(uploadId);
        StoredFile? file = !EntityId.Is(uploadId, EntityKind.Upload)
            ? null
            : await StoreCall.RunAsync(
                () => options.ArtifactStore.GetAsync(access.Workspace.Owner.Principal, access.Workspace.Id, uploadId, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (file is not { Kind: StoredFileKind.Upload })
        {
            throw HostErrors.NotFound();
        }
    }

    private void RequireRoom(IReadOnlyList<StoredFile> files)
    {
        if (files.Count >= options.Limits.MaxUploadsPerWorkspace)
        {
            throw HostErrors.UploadRejected("The workspace has as many files as the host allows. Delete one first.");
        }
    }

    // Each upload can fill a temporary file up to the largest size, so one person has only a few at a time.
    private void Enter(Principal principal)
    {
        lock (_lock)
        {
            int running = _running.GetValueOrDefault(principal.Id);
            if (running >= options.Limits.MaxConcurrentUploads)
            {
                throw HostErrors.Rejected("Too many files are being uploaded at the same time. Wait for one of them.");
            }

            _running[principal.Id] = running + 1;
        }
    }

    private void Leave(Principal principal)
    {
        lock (_lock)
        {
            if (--_running[principal.Id] == 0)
            {
                _ = _running.Remove(principal.Id);
            }
        }
    }
}
