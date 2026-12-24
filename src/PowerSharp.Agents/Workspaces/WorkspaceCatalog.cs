// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Agents;

/// <summary>The workspaces of a host.</summary>
internal sealed class WorkspaceCatalog : IWorkspaceCatalog, IAsyncDisposable
{
    private const string DefaultTitle = "Untitled";

    private readonly AgentHostOptions _options;
    private readonly BackgroundTasks _tasks = new();
    private readonly WorkspaceSaver _saver;
    private readonly WorkspaceLoader _loader;
    private readonly IdleUnloader _unloader;
    private readonly RetentionSweeper _sweeper;
    private readonly Dictionary<string, int> _beingMade = new(StringComparer.Ordinal);
    private readonly Lock _disposeLock = new();
    private Task? _disposal;

    internal WorkspaceCatalog(AgentHostOptions options)
    {
        _options = options;
        _saver = new WorkspaceSaver(options.WorkspaceStore, options.TimeProvider, options.Limits, _tasks);
        _loader = new WorkspaceLoader(options, _saver);
        Snapshots = new WorkspaceSnapshots(options, _saver);
        _unloader = new IdleUnloader(_loader, options.TimeProvider, options.Limits.IdleUnloadTime, _tasks);
        _sweeper = new RetentionSweeper(options, _loader, _tasks);
    }

    /// <summary>Gets the number of principals that have something in memory.</summary>
    internal int OwnerCount => _loader.OwnerCount;

    /// <summary>Gets the snapshots of the workspaces.</summary>
    internal WorkspaceSnapshots Snapshots { get; }

    /// <summary>Gets the runs that the host remembers.</summary>
    internal RunLedger RunLedger { get; } = new();

    public ValueTask<WorkspaceInfo> CreateAsync(Principal principal, string? title = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        return CreateAsync(principal, title is null ? DefaultTitle : HostText.RequireTitle(title), null, null, null, cancellationToken);
    }

    public async ValueTask<WorkspaceInfo> CreateFromTemplateAsync(
        Principal principal, string templateId, string? title = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(templateId);
        WorkspaceTemplate template = _options.Templates.FirstOrDefault(item => item.Id == templateId)
            ?? throw HostErrors.Rejected("There is no template with this ID.", "/templateId");
        title = title is null ? HostText.ToTitle(template.Name) ?? DefaultTitle : HostText.RequireTitle(title);

        // Whatever goes wrong with a template is for the operator, like a failure of a store: the client has no part in it.
        SpoolFile spool = await StoreCall.RunAsync(
            async () =>
            {
                Stream stream = await template.Open(cancellationToken).ConfigureAwait(false);
                await using (stream.ConfigureAwait(false))
                {
                    return await SpoolFile.CreateAsync(stream, _options.Limits.MaxDeckUploadBytes, cancellationToken).ConfigureAwait(false)
                        ?? throw HostErrors.Store("The template is too large.");
                }
            },
            cancellationToken).ConfigureAwait(false);
        await using (spool.ConfigureAwait(false))
        {
            return await CreateAsync(
                principal, title, spool, template.Name, cause => HostErrors.Store("The template cannot be loaded.", cause), cancellationToken).ConfigureAwait(false);
        }
    }

    public async ValueTask<WorkspaceInfo> CreateFromStreamAsync(
        Principal principal, Stream deck, string? title = null, string? fileName = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(deck);
        string? name = HostText.ToFileName(fileName);
        title = title is null ? HostText.ToTitle(Path.GetFileNameWithoutExtension(name)) ?? DefaultTitle : HostText.RequireTitle(title);
        SpoolFile spool = await SpoolFile.CreateAsync(deck, _options.Limits.MaxDeckUploadBytes, cancellationToken).ConfigureAwait(false)
            ?? throw HostErrors.UploadTooLarge("The deck is larger than the host allows.");
        await using (spool.ConfigureAwait(false))
        {
            return await CreateAsync(
                principal,
                title,
                spool,
                name,
                cause => HostErrors.UploadRejected("The file is not a deck that can be read.", cause),
                cancellationToken).ConfigureAwait(false);
        }
    }

    public async ValueTask<IReadOnlyList<WorkspaceInfo>> ListAsync(Principal principal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ThrowIfDisposed();
        IReadOnlyList<string> ids = await StoreCall.RunAsync(() => _options.WorkspaceStore.ListAsync(principal, cancellationToken), cancellationToken).ConfigureAwait(false);
        var infos = new List<WorkspaceInfo>();
        foreach (string id in ids)
        {
            if (EntityId.Is(id, EntityKind.Workspace) && await GetInfoAsync(principal, id, cancellationToken).ConfigureAwait(false) is { } info)
            {
                infos.Add(info);
            }
        }

        return [.. infos.OrderBy(info => info.CreatedAt).ThenBy(info => info.Id, StringComparer.Ordinal)];
    }

    public async ValueTask<WorkspaceInfo> GetAsync(Principal principal, string workspaceId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        ThrowIfDisposed();
        return EntityId.Is(workspaceId, EntityKind.Workspace)
            ? await GetInfoAsync(principal, workspaceId, cancellationToken).ConfigureAwait(false) ?? throw HostErrors.NotFound()
            : throw HostErrors.NotFound();
    }

    public async ValueTask<WorkspaceInfo> RenameAsync(Principal principal, string workspaceId, string title, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(title);
        using WorkspaceAccess access = await _loader.AcquireAsync(principal, workspaceId, exclusive: true, WorkspacePart.Record, cancellationToken).ConfigureAwait(false);
        WorkspaceRecord record = access.Record with { Title = HostText.RequireTitle(title), UpdatedAt = _options.TimeProvider.GetUtcNow() };
        if (!await StoreCall.RunAsync(() => _options.WorkspaceStore.UpdateAsync(principal, record, null, cancellationToken), cancellationToken).ConfigureAwait(false))
        {
            throw HostErrors.NotFound();
        }

        access.Workspace.Record = record;
        access.Workspace.PublishFacts();
        _loader.TellListChanged(principal);
        return await ToInfoAsync(access.Workspace, record, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask DeleteAsync(Principal principal, string workspaceId, CancellationToken cancellationToken = default)
    {
        using WorkspaceAccess access = await AcquireWithoutRunAsync(principal, workspaceId, cancellationToken).ConfigureAwait(false);
        if (!await ExistsAsync(principal, workspaceId, cancellationToken).ConfigureAwait(false))
        {
            throw HostErrors.NotFound();
        }

        // From here on it is not cancelled. The workspace itself goes last: when a store fails before, the person still sees it and can delete it again, and
        // nothing stays behind that nobody can reach any more.
        await StoreCall.RunAsync(() => _options.ArtifactStore.DeleteWorkspaceAsync(principal, workspaceId, CancellationToken.None), CancellationToken.None).ConfigureAwait(false);
        await StoreCall.RunAsync(() => _options.ThreadStore.DeleteWorkspaceAsync(principal, workspaceId, CancellationToken.None), CancellationToken.None).ConfigureAwait(false);
        _ = await StoreCall.RunAsync(() => _options.WorkspaceStore.DeleteAsync(principal, workspaceId, CancellationToken.None), CancellationToken.None).ConfigureAwait(false);
        await _loader.DropAsync(access.Workspace).ConfigureAwait(false);
        RunLedger.Drop(principal, workspaceId);
        _loader.TellListChanged(principal);
    }

    public async ValueTask SaveAsync(Principal principal, string workspaceId, CancellationToken cancellationToken = default)
    {
        using WorkspaceAccess access = await _loader.AcquireAsync(principal, workspaceId, exclusive: true, WorkspacePart.Record, cancellationToken).ConfigureAwait(false);
        await _saver.SaveAsync(access.Workspace, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Stream> DownloadAsync(Principal principal, string workspaceId, CancellationToken cancellationToken = default)
    {
        // The stored deck is the present one when nothing is unsaved, so the client reads from the store and holds no lock.
        using WorkspaceAccess access = await _loader.AcquireAsync(principal, workspaceId, exclusive: true, WorkspacePart.Lock, cancellationToken).ConfigureAwait(false);
        try
        {
            await _saver.SaveAsync(access.Workspace, cancellationToken).ConfigureAwait(false);
        }
        catch (AgentHostException) when (access.Workspace.Deck is not null)
        {
            // A person gets the deck out also when the store does not work.
            return await CopyAsync(access.Workspace, cancellationToken).ConfigureAwait(false);
        }

        return await StoreCall.RunAsync(() => _options.WorkspaceStore.OpenDeckAsync(principal, workspaceId, cancellationToken), cancellationToken).ConfigureAwait(false)
            ?? throw HostErrors.NotFound();
    }

    /// <summary>Waits for a workspace: with others that read it, or alone. What the call needs of it is loaded.</summary>
    internal ValueTask<WorkspaceAccess> AcquireAsync(
        Principal principal, string workspaceId, bool exclusive, CancellationToken cancellationToken, WorkspacePart part = WorkspacePart.Deck)
    {
        return _loader.AcquireAsync(principal, workspaceId, exclusive, part, cancellationToken);
    }

    /// <summary>Saves a workspace that the caller has alone, if it has unsaved changes.</summary>
    internal ValueTask SaveAsync(WorkspaceAccess access)
    {
        return _saver.SaveAsync(access.Workspace, CancellationToken.None);
    }

    /// <summary>Notes in the store which run is active in a workspace that the caller has alone.</summary>
    internal ValueTask SaveRunAsync(WorkspaceAccess access)
    {
        return _saver.SaveRunAsync(access.Workspace, CancellationToken.None);
    }

    /// <summary>Finds a run of a principal in the workspaces that are in memory.</summary>
    internal AgentRun? FindRun(Principal principal, string runId)
    {
        return _loader.FindRun(principal, runId);
    }

    /// <summary>Has an observer told of the changes of all workspaces.</summary>
    internal void Observe(IWorkspaceObserver observer)
    {
        _loader.Observe(observer);
    }

    /// <summary>Gets the facts of the deck of a workspace that is in memory, without waiting for it.</summary>
    internal OpenDeckInfo? FindOpenDeck(Principal principal, string workspaceId)
    {
        return _loader.FindOpenDeck(principal, workspaceId);
    }

    /// <summary>Waits for the saves and the unloading that timers have started.</summary>
    internal Task WhenIdleAsync()
    {
        return _tasks.WhenIdleAsync();
    }

    /// <summary>Saves every deck that has unsaved changes and closes all of them, after the calls that use them have ended.</summary>
    /// <exception cref="AgentHostException">A deck could not be saved; its changes are lost.</exception>
    public ValueTask DisposeAsync()
    {
        lock (_disposeLock)
        {
            return new ValueTask(_disposal ??= DisposeCoreAsync());
        }
    }

    private async Task DisposeCoreAsync()
    {
        _loader.Close();
        _unloader.Dispose();
        _sweeper.Dispose();
        await _tasks.CloseAsync().ConfigureAwait(false);
        var failures = new List<Exception>();
        foreach (Workspace workspace in _loader.GetAll())
        {
            using WorkspaceLock.Holder holder = await workspace.Lock.EnterAsync(exclusive: true, CancellationToken.None).ConfigureAwait(false);
            if (workspace.IsRetired)
            {
                continue;
            }

            try
            {
                await _saver.SaveAsync(workspace, CancellationToken.None).ConfigureAwait(false);
            }
            catch (AgentHostException exception)
            {
                failures.Add(exception);
            }

            await _loader.DropAsync(workspace).ConfigureAwait(false);
        }

        if (failures.Count > 0)
        {
            throw HostErrors.Store("A workspace could not be saved when the host ended.", new AggregateException(failures));
        }
    }

    // Cancels the run of a workspace that is about to be deleted, and waits for its end: the run saves the workspace, for which it needs the lock (FR-AGT-029).
    private async ValueTask<WorkspaceAccess> AcquireWithoutRunAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        while (true)
        {
            WorkspaceAccess access = await _loader.AcquireAsync(principal, workspaceId, exclusive: true, WorkspacePart.Lock, cancellationToken).ConfigureAwait(false);
            if (access.Workspace.Run is not { IsActive: true } run)
            {
                return access;
            }

            access.Dispose();
            await run.CancelAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Takes a place for a workspace that is made now. Those that others make at the same time count as well, so that together they cannot be too many.</summary>
    private async ValueTask<PlaceOfNew> ReservePlaceAsync(Principal principal, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        var place = new PlaceOfNew(_beingMade, principal);
        try
        {
            int most = _options.Limits.MaxWorkspacesPerPrincipal;
            if (most < int.MaxValue)
            {
                IReadOnlyList<string> present = await StoreCall.RunAsync(() => _options.WorkspaceStore.ListAsync(principal, cancellationToken), cancellationToken).ConfigureAwait(false);
                if ((long)present.Count + place.Count > most)
                {
                    throw HostErrors.TooLarge("There are as many workspaces as the host allows. Delete one first.", null);
                }
            }

            return place;
        }
        catch
        {
            place.Dispose();
            throw;
        }
    }

    private async ValueTask<WorkspaceInfo> CreateAsync(
        Principal principal, string title, SpoolFile? source, string? fileName, Func<Exception, AgentHostException>? unreadable, CancellationToken cancellationToken)
    {
        using PlaceOfNew place = await ReservePlaceAsync(principal, cancellationToken).ConfigureAwait(false);
        using WorkspaceAccess access = _loader.Add(principal, EntityId.New(_options.IdSource, EntityKind.Workspace));
        Workspace workspace = access.Workspace;
        bool isStored = false;
        bool isComplete = false;
        try
        {
            await _loader.OpenDeckAsync(workspace, session => OpenAsync(session, workspace.Handle, title, source, unreadable, cancellationToken), cancellationToken).ConfigureAwait(false);
            (long version, int slides, DocumentFormat? format, UploadCheck check) = await access.ReadAsync(
                deck => (deck.Version, deck.Slides.Count, deck.SourceFormat, UploadCheck.Of(deck)), cancellationToken).ConfigureAwait(false);
            DateTimeOffset now = _options.TimeProvider.GetUtcNow();
            var record = new WorkspaceRecord(workspace.Id, title, now, now, version, slides);
            SpoolFile? original = format == DocumentFormat.Pptx ? null : source;

            // A PPTX file is stored as it came, so that nothing of it is lost before the first change.
            await StoreCall.RunAsync(
                () => _options.WorkspaceStore.CreateAsync(
                    principal,
                    record,
                    (stream, token) => source is null || original is not null
                        ? workspace.Owner.Session.SaveAsync(workspace.Deck!.Handle, stream, DocumentFormat.Pptx, cancellationToken: token)
                        : source.CopyToAsync(stream, token),
                    cancellationToken),
                cancellationToken).ConfigureAwait(false);
            isStored = true;
            if (original is not null)
            {
                (string extension, string mediaType) = DeckFormats.Of(format);
                var upload = new StoredFile(
                    EntityId.New(_options.IdSource, EntityKind.Upload), StoredFileKind.Upload, fileName ?? title + extension, mediaType, now)
                {
                    Check = check,
                };
                _ = await StoreCall.RunAsync(
                    () => _options.ArtifactStore.CreateAsync(principal, workspace.Id, upload, original.CopyToAsync, cancellationToken), cancellationToken).ConfigureAwait(false);
            }

            workspace.Record = record;
            WorkspaceInfo info = await ToInfoAsync(workspace, record, cancellationToken).ConfigureAwait(false);
            isComplete = true;
            _loader.TellListChanged(principal);
            return info;
        }
        finally
        {
            if (!isComplete)
            {
                workspace.Record = null;
                await _loader.DropAsync(workspace).ConfigureAwait(false);
                if (isStored)
                {
                    await RemoveAsync(principal, workspace.Id).ConfigureAwait(false);
                }
            }
        }
    }

    private async ValueTask<DeckHandle> OpenAsync(
        PresentationSession session, DeckHandle handle, string title, SpoolFile? source, Func<Exception, AgentHostException>? unreadable, CancellationToken cancellationToken)
    {
        if (source is null)
        {
            return await session.CreateAsync(handle, title, OperationLogBinding.Enable(new CreateOptions { TimeProvider = _options.TimeProvider }), cancellationToken).ConfigureAwait(false);
        }

        try
        {
            return await session.OpenAsync(handle, source.Rewind(), title, OperationLogBinding.Enable(new LoadOptions { TimeProvider = _options.TimeProvider }), cancellationToken).ConfigureAwait(false);
        }
        catch (PowerSharpException exception)
        {
            throw unreadable!(exception);
        }
    }

    // Takes back a workspace whose creation did not get to its end. The failure that the caller hears of is the one that ended it.
    private async ValueTask RemoveAsync(Principal principal, string workspaceId)
    {
        try
        {
            await StoreCall.RunAsync(() => _options.ArtifactStore.DeleteWorkspaceAsync(principal, workspaceId, CancellationToken.None), CancellationToken.None).ConfigureAwait(false);
            _ = await StoreCall.RunAsync(() => _options.WorkspaceStore.DeleteAsync(principal, workspaceId, CancellationToken.None), CancellationToken.None).ConfigureAwait(false);
        }
        catch (AgentHostException)
        {
            // The person sees the workspace in the list and can delete it.
        }
    }

    private static async ValueTask<Stream> CopyAsync(Workspace workspace, CancellationToken cancellationToken)
    {
        ChunkedContent content = await StoreCall.RunAsync(
            () => ChunkedContent.CreateAsync(
                (stream, token) => workspace.Owner.Session.SaveAsync(workspace.Deck!.Handle, stream, DocumentFormat.Pptx, cancellationToken: token), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        return content.OpenRead();
    }

    // A record that cannot be read is no reason to keep a workspace: its owner can delete it.
    private async ValueTask<bool> ExistsAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> ids = await StoreCall.RunAsync(() => _options.WorkspaceStore.ListAsync(principal, cancellationToken), cancellationToken).ConfigureAwait(false);
        return ids.Contains(workspaceId, StringComparer.Ordinal);
    }

    private async ValueTask<WorkspaceInfo?> GetInfoAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        if (_loader.Find(principal, workspaceId) is { Record: { } present } workspace)
        {
            return await ToInfoAsync(workspace, present, cancellationToken).ConfigureAwait(false);
        }

        try
        {
            WorkspaceRecord? record = await StoreCall.RunAsync(
                () => _options.WorkspaceStore.GetAsync(principal, workspaceId, cancellationToken), cancellationToken).ConfigureAwait(false);
            return record is null ? null : new WorkspaceInfo(workspaceId, record.Title, record.CreatedAt, record.UpdatedAt, record.DeckVersion, SlideCount: record.SlideCount);
        }
        catch (AgentHostException exception)
        {
            return new WorkspaceInfo(workspaceId, string.Empty, default, default, 0, ErrorCode: exception.Code.ToString());
        }
    }

    // It does not wait for the lock of the workspace, so that a list does not wait for a long change.
    private static async ValueTask<WorkspaceInfo> ToInfoAsync(Workspace workspace, WorkspaceRecord record, CancellationToken cancellationToken)
    {
        string? error = workspace.FailedSaves > 0 || workspace.DeckFailure is not null ? AgentHostCodes.StoreFailure : null;
        var info = new WorkspaceInfo(workspace.Id, record.Title, record.CreatedAt, record.UpdatedAt, record.DeckVersion, ErrorCode: error, SlideCount: record.SlideCount);
        if (workspace.Deck is not { } deck)
        {
            return info;
        }

        try
        {
            (long version, int slides, bool canUndo, bool canRedo) = await workspace.Owner.Session.ReadAsync(
                deck.Handle, open => (open.Version, open.Slides.Count, open.History?.CanUndo ?? false, open.History?.CanRedo ?? false), cancellationToken).ConfigureAwait(false);
            return info with
            {
                DeckVersion = version,
                IsLoaded = true,
                HasUnsavedChanges = workspace.HasUnsavedChanges,
                CanUndo = canUndo,
                CanRedo = canRedo,
                SlideCount = slides,
            };
        }
        catch (Exception exception) when (exception is KeyNotFoundException or ObjectDisposedException)
        {
            // It left the memory in the meantime, and was saved before.
            return info;
        }
    }

    private void ThrowIfDisposed()
    {
        lock (_disposeLock)
        {
            ObjectDisposedException.ThrowIf(_disposal is not null, typeof(AgentHost));
        }
    }

    /// <summary>Counts a workspace while it is made.</summary>
    private sealed class PlaceOfNew : IDisposable
    {
        private readonly Dictionary<string, int> _counts;
        private readonly string _principal;

        internal PlaceOfNew(Dictionary<string, int> counts, Principal principal)
        {
            _counts = counts;
            _principal = principal.Id;
            lock (_counts)
            {
                Count = _counts.GetValueOrDefault(_principal) + 1;
                _counts[_principal] = Count;
            }
        }

        /// <summary>Gets how many were made at a time when this one began, with itself.</summary>
        internal int Count { get; }

        public void Dispose()
        {
            lock (_counts)
            {
                if (--_counts[_principal] == 0)
                {
                    _ = _counts.Remove(_principal);
                }
            }
        }
    }
}
