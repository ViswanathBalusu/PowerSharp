// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.AgentInterface.Operations.Themes;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// The presentations among the uploads of the workspace, for one run (FR-AGT-165): the model reads them with the reading tools and names them as the source of an operation, under
/// a handle that is made from the ID of the upload. They are opened when they are first used, from the store of the workspace only, and nothing can change them.
/// </summary>
internal sealed class AttachedDecks : IDisposable
{
    private readonly Dictionary<DeckHandle, StoredFile> _files = [];
    private readonly List<DeckHandle> _open = [];
    private readonly SemaphoreSlim _lock = new(1);
    private readonly AgentHostOptions _options;
    private readonly RunContext _run;
    private readonly PresentationSession _session;

    internal AttachedDecks(AgentHostOptions options, RunContext run, IEnumerable<StoredFile> uploads)
    {
        _options = options;
        _run = run;
        _session = new PresentationSession(options.Session);
        foreach (StoredFile file in uploads.Where(file => UploadRecord.TypeOf(file.MediaType) == UploadType.Deck))
        {
            _files[HandleOf(file)] = file;
        }
    }

    /// <summary>Makes the handle of an upload that is a presentation.</summary>
    internal static DeckHandle HandleOf(StoredFile file)
    {
        // An ID is a prefix and 32 digits, and so is a handle.
        return DeckHandle.TryParse("deck-" + file.Id[(file.Id.IndexOf('_', StringComparison.Ordinal) + 1)..], out DeckHandle handle)
            ? handle
            : throw new ArgumentException("The value is not the ID of an upload.", nameof(file));
    }

    internal bool Contains(DeckHandle deck)
    {
        return _files.ContainsKey(deck);
    }

    /// <summary>Gives the session in which an attached deck is open, to read it.</summary>
    /// <exception cref="DeckNotOpenException">There is no such file, or not any more.</exception>
    internal async ValueTask<PresentationSession> OpenAsync(DeckHandle deck, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await OpenCoreAsync(deck, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _lock.Release();
        }

        return _session;
    }

    /// <summary>Opens the attached decks that a batch names as sources.</summary>
    /// <returns>The decks by the handles that the batch gives them. One that is not here is missing, and the engine rejects the batch that needs it.</returns>
    internal async ValueTask<IReadOnlyDictionary<string, Presentation>> OpenSourcesAsync(IReadOnlyList<DeckOperation> operations, CancellationToken cancellationToken)
    {
        var sources = new Dictionary<string, Presentation>(StringComparer.Ordinal);
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // No more than can be open at the same time: opening one closes the one that was not used for the longest time.
            IEnumerable<string> names = operations.Select(NameOf).OfType<string>().Distinct(StringComparer.Ordinal).Take(_options.Session.MaxOpenDecks);
            foreach (string name in names.ToArray())
            {
                if (DeckHandle.TryParse(name, out DeckHandle deck) && Contains(deck))
                {
                    await OpenCoreAsync(deck, cancellationToken).ConfigureAwait(false);
                    sources.Add(name, await _session.ReadAsync(deck, static presentation => presentation, cancellationToken).ConfigureAwait(false));
                }
            }
        }
        catch (DeckNotOpenException)
        {
            // Deleted in the meantime.
        }
        finally
        {
            _ = _lock.Release();
        }

        return sources;
    }

    public void Dispose()
    {
        _session.Dispose();
        _lock.Dispose();
    }

    /// <summary>Gets the handle of the deck that an operation takes something from, or <see langword="null"/>.</summary>
    internal static string? NameOf(DeckOperation operation)
    {
        return operation switch
        {
            ImportSlidesOperation import => import.Source.Handle,
            ApplyThemeOperation theme => theme.Theme.Deck,
            ApplyDesignOperation design => design.Template.Deck,
            _ => null,
        };
    }

    private async ValueTask OpenCoreAsync(DeckHandle deck, CancellationToken cancellationToken)
    {
        if (_open.Remove(deck))
        {
            _open.Add(deck);
            return;
        }

        if (!_files.TryGetValue(deck, out StoredFile? file))
        {
            throw new DeckNotOpenException(deck);
        }

        Stream content = await StoreCall.RunAsync(
            () => _options.ArtifactStore.OpenAsync(_run.Principal, _run.WorkspaceId, file.Id, cancellationToken), cancellationToken).ConfigureAwait(false)
            ?? throw new DeckNotOpenException(deck);
        await using (content.ConfigureAwait(false))
        {
            if (_open.Count >= _options.Session.MaxOpenDecks)
            {
                _ = await _session.CloseAsync(_open[0], cancellationToken: cancellationToken).ConfigureAwait(false);
                _open.RemoveAt(0);
            }

            _ = await _session.OpenAsync(deck, content, file.Name, cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        _open.Add(deck);
    }
}
