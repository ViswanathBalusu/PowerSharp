// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats;

/// <summary>The state of an <see cref="ImportTransaction"/>.</summary>
public enum ImportTransactionState
{
    /// <summary>The import is running: every change it makes to the presentation is recorded.</summary>
    Open,

    /// <summary>The import succeeded and its changes stay.</summary>
    Committed,

    /// <summary>The import was rolled back: the presentation holds the content it held before the import began.</summary>
    RolledBack,

    /// <summary>Undoing a change failed, or the enclosing transaction ended under the import; the presentation may hold part of the import.</summary>
    Faulted,
}

/// <summary>
/// The atomic scope of an import into an existing presentation (spec 31 FR-IMP-501, FR-IMP-002, TR-IMP-017): while it is open, every
/// slide, shape, part and blob reference that the importer creates through the model is recorded by the operations-engine transaction
/// (<c>DeckTransaction</c>, spec 38 section 6.2); an exception that escapes the import rolls all of it back, and a success commits once.
/// </summary>
/// <remarks>
/// <para>
/// The type is a thin wrapper and keeps no journal of its own. Without another transaction open on the presentation it opens one, and
/// <see cref="Commit"/> publishes the change set once, to the committed handlers of the presentation (history, change feeds). When an
/// operations-engine transaction is already open, as when an import operation runs inside an <c>Apply</c> batch, the import joins it
/// with a savepoint: <see cref="Rollback"/> rolls back to the savepoint only, and <see cref="Commit"/> releases it, so that the batch
/// publishes its changes once, when it commits (<see cref="IsNested"/>).
/// </para>
/// <para>
/// <b>Blobs.</b> The blob store holds immutable, content-addressed data and has no removal, so a blob that a failed import added stays in
/// the store, unreferenced; the rollback restores the references that the model held, which is what keeps a saved target unchanged,
/// because a writer writes what the model refers to. <see cref="AddedBlobs"/> lists the blobs that the import added, in digest order, for
/// a caller that wants to report them. A blob that the store held before the import began, such as the content of an
/// <see cref="ImportSource"/> made first, is not listed, also when the import adds the same content again (one copy is kept).
/// </para>
/// <para>
/// <b>Irreversible changes.</b> A mutation that the transaction cannot describe is recorded as irreversible (spec 38 section 6.2); the
/// presentation-level properties that are not journaled are the example. The import is not refused up front, because only the importer
/// causes such a change and the importer is allowed to use the typed model API only (FR-IMP-002), which journals. A rollback undoes every
/// change that it can and leaves the irreversible ones; <see cref="IrreversibleChangeCount"/> reports how many, so that the caller knows
/// the rollback was not exact. <see cref="Run{TResult}"/> still lets the exception of the import escape, unchanged, with the count in its
/// <see cref="Exception.Data"/> under <see cref="IrreversibleChangesDataKey"/>; a commit with irreversible changes is allowed.
/// </para>
/// <para>
/// A rollback also restores the ID allocators, so that importing again gives the same IDs, unless an irreversible change stays (the IDs of
/// the failed import are then never reused). Like every mutation, an import scope is single-threaded (spec 01 section 8). Disposing an open
/// scope rolls it back.
/// </para>
/// </remarks>
public sealed class ImportTransaction : IDisposable
{
    /// <summary>The key under which <see cref="Run{TResult}"/> stores the number of irreversible changes in <see cref="Exception.Data"/> of the exception that it lets escape, when a rollback was not exact.</summary>
    public const string IrreversibleChangesDataKey = "PowerSharp.Import.IrreversibleChanges";

    private readonly DeckTransaction? _own;
    private readonly DeckTransaction? _outer;
    private readonly Savepoint? _savepoint;
    private readonly BlobId[] _blobsBefore;
    private IReadOnlyList<BlobId>? _added;
    private int _irreversibleAtEnd;

    private ImportTransaction(Presentation presentation, DeckTransaction? own, DeckTransaction? outer, Savepoint? savepoint, BlobId[] blobsBefore)
    {
        Presentation = presentation;
        _own = own;
        _outer = outer;
        _savepoint = savepoint;
        _blobsBefore = blobsBefore;
        VersionBefore = own?.VersionBefore ?? presentation.Version;
    }

    /// <summary>Gets the presentation that the import changes.</summary>
    public Presentation Presentation { get; }

    /// <summary>Gets the state of the scope.</summary>
    public ImportTransactionState State { get; private set; }

    /// <summary>Gets a value indicating whether the import is running and its changes are recorded.</summary>
    public bool IsOpen => State == ImportTransactionState.Open;

    /// <summary>Gets a value indicating whether the import joined a transaction that was open already, so that the transaction publishes the changes when it commits.</summary>
    public bool IsNested => _outer is not null;

    /// <summary>Gets the version of the presentation when the import began.</summary>
    public long VersionBefore { get; }

    /// <summary>
    /// Gets the number of changes of the import that cannot be undone: the live count while the scope is open, and the count that the
    /// rollback met once it has ended. Zero means that a rollback is exact.
    /// </summary>
    public int IrreversibleChangeCount => IsOpen ? CountIrreversible() : _irreversibleAtEnd;

    /// <summary>
    /// Gets the blobs that the import added to the blob store of the presentation, in digest order. After a rollback they are not
    /// referenced by the model any more and stay in the store, as the remarks say.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The scope is open and the presentation was disposed.</exception>
    public IReadOnlyList<BlobId> AddedBlobs => _added ?? ComputeAdded();

    /// <summary>Begins an import scope on <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation that is imported into.</param>
    /// <returns>The open scope. Commit it, roll it back, or dispose it to roll it back.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    public static ImportTransaction Begin(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ObjectDisposedException.ThrowIf(presentation.IsDisposed, presentation);
        BlobId[] before = presentation.Blobs.GetIds().ToArray();
        var open = DeckTransaction.GetOpen(presentation);
        if (open is null)
        {
            return new ImportTransaction(presentation, DeckTransaction.Begin(presentation), null, null, before);
        }

        return new ImportTransaction(presentation, null, open, open.CreateSavepoint("import"), before);
    }

    /// <summary>
    /// Runs <paramref name="import"/> in an import scope: it commits when the import returns and rolls back when it throws, then lets the
    /// exception escape unchanged (an <see cref="OperationCanceledException"/> included).
    /// </summary>
    /// <typeparam name="TResult">The type of the result of the import.</typeparam>
    /// <param name="presentation">The presentation that is imported into.</param>
    /// <param name="import">The import. It may commit or roll back the scope itself; then <see cref="Run{TResult}"/> does not.</param>
    /// <returns>The result of <paramref name="import"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="import"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="AggregateException">The import threw and undoing its changes failed too; it holds both exceptions, the import's first.</exception>
    public static TResult Run<TResult>(Presentation presentation, Func<ImportTransaction, TResult> import)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(import);
        using ImportTransaction transaction = Begin(presentation);
        TResult result;
        try
        {
            result = import(transaction);
        }
        catch (Exception exception)
        {
            transaction.RollbackAfterFailure(exception);
            throw;
        }

        if (transaction.IsOpen)
        {
            transaction.Commit();
        }

        return result;
    }

    /// <summary>Runs <paramref name="import"/> in an import scope; see <see cref="Run{TResult}"/>.</summary>
    /// <param name="presentation">The presentation that is imported into.</param>
    /// <param name="import">The import.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="import"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="AggregateException">The import threw and undoing its changes failed too.</exception>
    public static void Run(Presentation presentation, Action<ImportTransaction> import)
    {
        ArgumentNullException.ThrowIfNull(import);
        _ = Run(presentation, transaction =>
        {
            import(transaction);
            return 0;
        });
    }

    /// <summary>Ends the scope and keeps the changes; they are published once, by this scope or by the enclosing transaction when <see cref="IsNested"/>.</summary>
    /// <exception cref="InvalidOperationException">The scope is not open, or the enclosing transaction ended under the import.</exception>
    public void Commit()
    {
        ThrowIfNotOpen();
        if (_own is not null)
        {
            _ = _own.Commit();
        }
        else
        {
            RequireSavepoint().Transaction.Release(_savepoint!);
        }

        _irreversibleAtEnd = 0;
        State = ImportTransactionState.Committed;
        _added = ComputeAdded();
    }

    /// <summary>Ends the scope and undoes every change of the import, in reverse order, as far as the changes can be undone (see <see cref="IrreversibleChangeCount"/>).</summary>
    /// <exception cref="InvalidOperationException">
    /// The scope is not open, the enclosing transaction ended under the import, or undoing a change failed (the scope is then
    /// <see cref="ImportTransactionState.Faulted"/>).
    /// </exception>
    public void Rollback()
    {
        ThrowIfNotOpen();
        int irreversible = CountIrreversible();
        try
        {
            if (_own is not null)
            {
                _own.Rollback();
            }
            else
            {
                Savepoint savepoint = RequireSavepoint();
                savepoint.Transaction.RollbackTo(savepoint);
                savepoint.Transaction.Release(savepoint);
            }
        }
        catch (InvalidOperationException)
        {
            State = ImportTransactionState.Faulted;
            throw;
        }

        _irreversibleAtEnd = irreversible;
        State = ImportTransactionState.RolledBack;
        _added = ComputeAdded();
    }

    /// <summary>Rolls the scope back when it is still open; does nothing otherwise.</summary>
    public void Dispose()
    {
        if (IsOpen)
        {
            Rollback();
        }
    }

    private void RollbackAfterFailure(Exception original)
    {
        if (!IsOpen)
        {
            return;
        }

        try
        {
            Rollback();
        }
        catch (InvalidOperationException failure)
        {
            throw new AggregateException(
                "The import failed and rolling it back failed too; the presentation may hold part of the import.",
                original,
                failure);
        }

        if (_irreversibleAtEnd > 0)
        {
            original.Data[IrreversibleChangesDataKey] = _irreversibleAtEnd;
        }
    }

    private int CountIrreversible()
    {
        if (_own is not null)
        {
            return _own.IrreversibleChanges.Count;
        }

        if (!_savepoint!.IsActive)
        {
            return 0;
        }

        IReadOnlyList<ChangeRecord> changes = _savepoint.Transaction.Changes;
        int count = 0;
        for (int i = _savepoint.Position; i < changes.Count; i++)
        {
            if (!changes[i].IsReversible)
            {
                count++;
            }
        }

        return count;
    }

    private List<BlobId> ComputeAdded()
    {
        if (!IsOpen && Presentation.IsDisposed)
        {
            return [];
        }

        IReadOnlyList<BlobId> now = Presentation.Blobs.GetIds();
        var added = new List<BlobId>();
        foreach (BlobId id in now)
        {
            if (Array.BinarySearch(_blobsBefore, id) < 0)
            {
                added.Add(id);
            }
        }

        return added;
    }

    private Savepoint RequireSavepoint()
    {
        Savepoint savepoint = _savepoint!;
        if (!savepoint.IsActive)
        {
            State = ImportTransactionState.Faulted;
            throw new InvalidOperationException(
                "The transaction that the import joined ended, or rolled back to a point before the import, while the import was still running.");
        }

        return savepoint;
    }

    private void ThrowIfNotOpen()
    {
        if (!IsOpen)
        {
            string state = State switch
            {
                ImportTransactionState.Committed => "committed",
                ImportTransactionState.RolledBack => "rolled back",
                _ => "faulted",
            };
            throw new InvalidOperationException("The import is " + state + "; it can no longer change.");
        }
    }
}
