// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai.Export;
using PowerSharp.Conversion;

namespace PowerSharp.Agents;

/// <summary>
/// Exports the decks of workspaces, for persons and for runs, and keeps the files (FR-AGT-166, FR-AGT-168). Passwords come only from the resolver of the application; a request
/// that has one in it is refused.
/// </summary>
internal sealed class ExportService(AgentHostOptions options, WorkspaceCatalog workspaces)
{
    /// <summary>Gets what makes the files.</summary>
    internal static IPresentationExporter Exporter => ExportOperations.Default;

    /// <summary>Gets the time before which an artifact was made that is not kept any more.</summary>
    internal static DateTimeOffset GetExpiry(AgentHostOptions options)
    {
        TimeSpan retention = options.Limits.ArtifactRetention;
        DateTimeOffset now = options.TimeProvider.GetUtcNow();
        return retention == Timeout.InfiniteTimeSpan || retention > now - DateTimeOffset.MinValue ? DateTimeOffset.MinValue : now - retention;
    }

    /// <summary>Exports a deck for a person.</summary>
    internal async ValueTask<ArtifactExportResult> ExportAsync(Principal principal, string workspaceId, JsonElement request, CancellationToken cancellationToken)
    {
        // Others can read the deck in the meantime, and nobody can change or delete it.
        using WorkspaceAccess access = await workspaces.AcquireAsync(principal, workspaceId, exclusive: false, cancellationToken, WorkspacePart.State).ConfigureAwait(false);
        var outputs = new WorkspaceExportOutputResolver(this, access.Workspace, onCreated: null);
        JsonElement result = await access.ReadWhileAsync(
            deck =>
            {
                outputs.DeckVersion = deck.Version;
                return Exporter.ExecuteAsync(deck, request, CreateServices(principal, outputs), cancellationToken);
            },
            cancellationToken).ConfigureAwait(false);
        if (outputs.Failure is { } failure)
        {
            throw failure;
        }

        string? code = result.TryGetProperty("error"u8, out JsonElement error) ? error.GetProperty("code"u8).GetString() : null;
        return new ArtifactExportResult(result, code is null && outputs.Created is { } file ? ArtifactRecord.Of(file) : null, code);
    }

    /// <summary>Makes what an exporter gets of the host.</summary>
    internal ExportHostServices CreateServices(Principal principal, IExportOutputResolver outputs)
    {
        IExportSecretResolver secrets = options.ExportSecrets(principal) ?? throw new InvalidOperationException("AgentHostOptions.ExportSecrets returned nothing.");
        return new ExportHostServices(outputs, secrets)
        {
            AllowInlineSecrets = false,
            MaxOutputBytes = Math.Min(ExportHostServices.DefaultMaxOutputBytes, options.Limits.MaxArtifactBytesPerWorkspace),
            MaxDuration = options.Limits.MaxExportTime == Timeout.InfiniteTimeSpan ? null : options.Limits.MaxExportTime,
        };
    }

    /// <summary>Makes sure that the workspace can take more bytes of artifacts (FR-AGT-505). What is not kept any more makes room first.</summary>
    internal async ValueTask RequireRoomAsync(Workspace workspace, long bytes, CancellationToken cancellationToken)
    {
        Principal principal = workspace.Owner.Principal;
        DateTimeOffset expiry = GetExpiry(options);
        long present = 0;
        foreach (StoredFile file in await ListAsync(principal, workspace.Id, cancellationToken).ConfigureAwait(false))
        {
            if (file.CreatedAt < expiry)
            {
                _ = await StoreCall.RunAsync(() => options.ArtifactStore.DeleteAsync(principal, workspace.Id, file.Id, cancellationToken), cancellationToken).ConfigureAwait(false);
            }
            else
            {
                present += file.Size;
            }
        }

        if (bytes > options.Limits.MaxArtifactBytesPerWorkspace - present)
        {
            throw HostErrors.TooLarge("The exported files of the workspace would take more room than the host allows. Export fewer slides, or wait until older files are removed.");
        }
    }

    /// <summary>Keeps a complete file and brings it into the shared state.</summary>
    internal async ValueTask<StoredFile> StoreAsync(
        Workspace workspace, string name, string mediaType, long? deckVersion, SpoolFile content, CancellationToken cancellationToken)
    {
        await workspace.ArtifactGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await RequireRoomAsync(workspace, content.Length, cancellationToken).ConfigureAwait(false);
            var file = new StoredFile(
                EntityId.New(options.IdSource, EntityKind.Artifact), StoredFileKind.Artifact, name, mediaType, options.TimeProvider.GetUtcNow(), DeckVersion: deckVersion);
            StoredFile stored = await StoreCall.RunAsync(
                () => options.ArtifactStore.CreateAsync(workspace.Owner.Principal, workspace.Id, file, content.CopyToAsync, cancellationToken), cancellationToken).ConfigureAwait(false);

            // When there is no state now, the next one is made from the store.
            workspace.State?.Update(state => state with { Artifacts = Array.AsReadOnly<ArtifactSummary>([.. state.Artifacts, ArtifactRecord.Summarize(stored)]) });
            return stored;
        }
        finally
        {
            _ = workspace.ArtifactGate.Release();
        }
    }

    private ValueTask<IReadOnlyList<StoredFile>> ListAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        return StoreCall.RunAsync(() => options.ArtifactStore.ListAsync(principal, workspaceId, StoredFileKind.Artifact, cancellationToken), cancellationToken);
    }
}

/// <summary>
/// The exporter of a run: it knows which deck a call exports, so that a file says of which version of the deck of the workspace it was made, and of none when it was made from a
/// deck that a person attached.
/// </summary>
internal sealed class RunExporter(ExportService service, Workspace workspace, AgentRun run, RunDecks decks) : IPresentationExporter
{
    private WorkspaceExportOutputResolver? _outputs;

    /// <summary>Gets what the export tool gets of the host.</summary>
    internal ExportHostServices CreateServices()
    {
        _outputs = new WorkspaceExportOutputResolver(service, workspace, file => run.Events.Add(new ArtifactCreated(ArtifactRecord.Summarize(file))));
        return service.CreateServices(run.Context.Principal, _outputs);
    }

    public ValueTask<JsonElement> ExecuteAsync(Presentation presentation, JsonElement request, ExportHostServices host, CancellationToken ct = default)
    {
        // A run makes one export after another, and the tool has entered the deck right before this call.
        _outputs!.DeckVersion = decks.IsAtWorkspace ? presentation.Version : null;
        return ExportService.Exporter.ExecuteAsync(presentation, request, host, ct);
    }

    public JsonElement DescribeFormats()
    {
        return ExportService.Exporter.DescribeFormats();
    }
}
