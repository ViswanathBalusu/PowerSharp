// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface.History;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Applies batches of operations to a presentation (spec 38 section 6.2, FR-AIX-031, FR-AIX-032, FR-AIX-034, FR-AIX-035, FR-AIX-139):
/// it reads the request, checks the version guard, validates the operations against their schemas, then validates and applies each
/// operation inside one transaction, and commits, or rolls back, and reports an <see cref="ApplyResult"/>.
/// </summary>
/// <remarks>
/// <para>The pipeline, for a batch of operations <c>0</c> to <c>n - 1</c>:</para>
/// <list type="number">
/// <item><description>
/// Reading (JSON entry points only): <see cref="RequestReader"/> reads the envelope strictly; its errors (<c>PSA3805</c>, <c>PSA3807</c>,
/// <c>PSA3808</c>) reject the request.
/// </description></item>
/// <item><description>
/// The version guard: an <see cref="ApplyOptions.IfMatchVersion"/> other than <see cref="Presentation.Version"/> rejects the batch with
/// <c>PSA3801</c> at <c>/ifMatchVersion</c> (section 6.4).
/// </description></item>
/// <item><description>
/// The schema stage, before anything changes: every operation is checked against the published schema of its descriptor and every
/// violation is reported (FR-AIX-135). A JSON request is checked as it was sent, so that a member it left out is not checked; typed
/// operations are checked with their defaults written out (spec 38 open question 7).
/// </description></item>
/// <item><description>
/// Semantic validation and application, operation by operation, inside one <see cref="DeckTransaction"/>: the <c>as</c> of operation
/// <c>k</c> is declared, its validator runs against the state that operations <c>0</c> to <c>k - 1</c> left (FR-AIX-136), and when it
/// reports nothing its applier runs and the alias is bound to the element it created or changed (FR-AIX-137). Validating against the
/// transaction state is how a batch validates in full before anything is committed (FR-AIX-031, open question 4).
/// </description></item>
/// <item><description>
/// The end: a real batch that succeeded commits, and its change set is published once; a dry run and a rejected batch roll back.
/// </description></item>
/// </list>
/// <para>
/// With <see cref="ApplyOptions.Atomic"/> (the default), the first operation that fails ends the batch: everything is rolled back,
/// the earlier operations are reported <see cref="OperationStatus.RolledBack"/>, the later ones <see cref="OperationStatus.Skipped"/>, and
/// the status is <see cref="ApplyStatus.Rejected"/>; schema errors reject the batch before any operation runs. Without it, each operation
/// runs inside a savepoint of the transaction: an operation that fails is rolled back alone and the batch goes on, and the status is
/// <see cref="ApplyStatus.Partial"/> when some operations were applied and some failed.
/// </para>
/// <para>
/// <b>Dry runs.</b> A dry run runs the same pipeline and always rolls back, so that it reports the same status, operation results and
/// errors as the real run would; the deck and its version are left unchanged (FR-AIX-032). An exact rollback (a dry run or a rejected
/// batch) sets the version back to <see cref="ApplyResult.VersionBefore"/>, and the versions used inside are never handed out again. It
/// also restores the ID allocators, so that the real run gives the refs that the dry run predicted (FR-AIX-034; the rule is in the remarks of
/// <see cref="AllocatorJournal"/>). A dry run works on the deck itself: until it returns, other threads must not read the presentation, as
/// during any mutation (spec 01 section 8).
/// </para>
/// <para>
/// <b>Operation log.</b> When the presentation was created or loaded with <c>EnableOperationLog</c>, each batch that is committed (a real
/// batch that applied an operation and changed the deck, atomic or partial) is reported to the operation log of the presentation (spec 40
/// FR-ENH-260): its time, <see cref="ApplyOptions.Actor"/>, versions and the operations that were applied, as JSON. Dry runs, rejected
/// batches and batches that change nothing are not logged. The operations are written before the commit; if that fails, the batch is
/// rolled back and rejected with <c>PSA3809</c>, so that no committed batch is missing from the log. Every typed and JSON entry point goes
/// through the same pipeline, so they are logged alike.
/// </para>
/// <para>
/// <b>Internal errors.</b> An exception thrown by a validator or an applier rolls back the batch (or, without
/// <see cref="ApplyOptions.Atomic"/>, the operation) and becomes <c>PSA3809</c> with a correlation ID and the exception in
/// <see cref="OpError.Exception"/> for the host's log (FR-AIX-139). The same code reports an operation that recorded a change the
/// transaction cannot undo (a model mutator that does not journal, FR-AIX-140) and an operation declared
/// <see cref="OperationFlags.ReadOnly"/> that changed the presentation; both are defects of the code, not of the request. If undoing a
/// change fails, the transaction is faulted, the batch is rejected with <c>PSA3809</c> and the deck may hold part of the batch.
/// </para>
/// <para>
/// An engine is immutable and can serve several presentations from several threads; a presentation itself takes one batch at a time
/// (spec 01 section 8), and an applier must not apply another batch to it.
/// </para>
/// </remarks>
public sealed class OperationEngine
{
    /// <summary>The most errors one result lists: 100, like <see cref="RequestReader.MaxErrors"/>.</summary>
    public const int MaxErrors = 100;

    /// <summary>Creates an engine with the core ref resolver.</summary>
    /// <param name="registry">The registered operations.</param>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
    public OperationEngine(OperationRegistry registry)
        : this(registry, null)
    {
    }

    /// <summary>Creates an engine.</summary>
    /// <param name="registry">The registered operations.</param>
    /// <param name="resolver">The resolver of refs with the step resolvers of the area modules, or <see langword="null"/> for <see cref="RefResolver.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
    public OperationEngine(OperationRegistry registry, RefResolver? resolver)
    {
        ArgumentNullException.ThrowIfNull(registry);
        Registry = registry;
        Resolver = resolver ?? RefResolver.Default;
    }

    /// <summary>Gets the registered operations.</summary>
    public OperationRegistry Registry { get; }

    /// <summary>Gets the resolver that validators use to turn refs into model nodes.</summary>
    public RefResolver Resolver { get; }

    /// <summary>Applies typed operations with <see cref="ApplyOptions.Default"/>.</summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="operations">The operations, in batch order.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="operations"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An operation is <see langword="null"/> or its type is not registered.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A transaction is already open on <paramref name="presentation"/>, or the schema of an operation cannot be used (a defect of its module).
    /// </exception>
    public ApplyResult Apply(Presentation presentation, IReadOnlyList<DeckOperation> operations)
    {
        return Apply(presentation, operations, null);
    }

    /// <summary>Applies typed operations, which are checked against their schemas with their defaults written out.</summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="operations">The operations, in batch order.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="ApplyOptions.Default"/>.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="operations"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An operation is <see langword="null"/> or its type is not registered.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A transaction is already open on <paramref name="presentation"/>, or the schema of an operation cannot be used (a defect of its module).
    /// </exception>
    public ApplyResult Apply(Presentation presentation, IReadOnlyList<DeckOperation> operations, ApplyOptions? options)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(operations);
        var batch = new DeckOperation[operations.Count];
        for (int i = 0; i < batch.Length; i++)
        {
            DeckOperation operation = operations[i]
                ?? throw new ArgumentException("Operation " + Number(i) + " is null.", nameof(operations));
            _ = Registry.GetDescriptor(operation);
            batch[i] = operation;
        }

        return Run(presentation, batch, options ?? ApplyOptions.Default, null);
    }

    /// <summary>Applies a request that <see cref="RequestReader"/> read or a caller built; its operations are treated as typed operations.</summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="request">The request.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The type of an operation is not registered.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A transaction is already open on <paramref name="presentation"/>, or the schema of an operation cannot be used (a defect of its module).
    /// </exception>
    public ApplyResult Apply(Presentation presentation, ApplyRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Apply(presentation, request.Operations, request.Options);
    }

    /// <summary>Reads a JSON request (spec 38 section 6.2) under <see cref="RequestLimits.Default"/> and applies it.</summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="json">The request envelope.</param>
    /// <returns>The result; a request that cannot be read is <see cref="ApplyStatus.Rejected"/> with the reader's errors.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A transaction is already open on <paramref name="presentation"/>, or the schema of an operation cannot be used (a defect of its module).
    /// </exception>
    public ApplyResult ApplyJson(Presentation presentation, string json)
    {
        return ApplyJson(presentation, json, null);
    }

    /// <summary>Reads a JSON request (spec 38 section 6.2) and applies it; the operations are checked against their schemas as the request has them.</summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="json">The request envelope.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for <see cref="RequestLimits.Default"/>.</param>
    /// <returns>The result; a request that cannot be read is <see cref="ApplyStatus.Rejected"/> with the reader's errors.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A transaction is already open on <paramref name="presentation"/>, or the schema of an operation cannot be used (a defect of its module).
    /// </exception>
    public ApplyResult ApplyJson(Presentation presentation, string json, RequestLimits? limits)
    {
        return ApplyJson(presentation, json, limits, null);
    }

    /// <summary>
    /// Reads a JSON request (spec 38 section 6.2) and applies it for an actor; the operations are checked against their schemas as the request has them.
    /// </summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="json">The request envelope.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for <see cref="RequestLimits.Default"/>.</param>
    /// <param name="actor">
    /// The actor that the operation log records for the batch (<see cref="ApplyOptions.Actor"/>), or <see langword="null"/> for the default
    /// actor of the log. The envelope has no actor member, so this is the way a host that applies JSON requests names who made the change.
    /// </param>
    /// <returns>The result; a request that cannot be read is <see cref="ApplyStatus.Rejected"/> with the reader's errors.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="actor"/> is empty, too long, has a control character or is not well-formed UTF-16.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A transaction is already open on <paramref name="presentation"/>, or the schema of an operation cannot be used (a defect of its module).
    /// </exception>
    public ApplyResult ApplyJson(Presentation presentation, string json, RequestLimits? limits, string? actor)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(json);
        OperationLogOptions.CheckActor(actor, nameof(actor));
        ObjectDisposedException.ThrowIf(presentation.IsDisposed, presentation);
        RequestReadResult read = RequestReader.Read(json, Registry, limits);
        return read.Succeeded ? RunJson(presentation, read.Request, json, actor) : Unread(presentation, read);
    }

    /// <summary>Reads a UTF-8 JSON request (spec 38 section 6.2) under <see cref="RequestLimits.Default"/> and applies it.</summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="utf8Json">The request envelope.</param>
    /// <returns>The result; a request that cannot be read is <see cref="ApplyStatus.Rejected"/> with the reader's errors.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A transaction is already open on <paramref name="presentation"/>, or the schema of an operation cannot be used (a defect of its module).
    /// </exception>
    public ApplyResult ApplyJson(Presentation presentation, ReadOnlyMemory<byte> utf8Json)
    {
        return ApplyJson(presentation, utf8Json, null);
    }

    /// <summary>Reads a UTF-8 JSON request (spec 38 section 6.2) and applies it; the operations are checked against their schemas as the request has them.</summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="utf8Json">The request envelope.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for <see cref="RequestLimits.Default"/>.</param>
    /// <returns>The result; a request that cannot be read is <see cref="ApplyStatus.Rejected"/> with the reader's errors.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A transaction is already open on <paramref name="presentation"/>, or the schema of an operation cannot be used (a defect of its module).
    /// </exception>
    public ApplyResult ApplyJson(Presentation presentation, ReadOnlyMemory<byte> utf8Json, RequestLimits? limits)
    {
        return ApplyJson(presentation, utf8Json, limits, null);
    }

    /// <summary>
    /// Reads a UTF-8 JSON request (spec 38 section 6.2) and applies it for an actor; the operations are checked against their schemas as the request has them.
    /// </summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="utf8Json">The request envelope.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for <see cref="RequestLimits.Default"/>.</param>
    /// <param name="actor">
    /// The actor that the operation log records for the batch (<see cref="ApplyOptions.Actor"/>), or <see langword="null"/> for the default
    /// actor of the log. The envelope has no actor member, so this is the way a host that applies JSON requests names who made the change.
    /// </param>
    /// <returns>The result; a request that cannot be read is <see cref="ApplyStatus.Rejected"/> with the reader's errors.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="actor"/> is empty, too long, has a control character or is not well-formed UTF-16.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A transaction is already open on <paramref name="presentation"/>, or the schema of an operation cannot be used (a defect of its module).
    /// </exception>
    public ApplyResult ApplyJson(Presentation presentation, ReadOnlyMemory<byte> utf8Json, RequestLimits? limits, string? actor)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        OperationLogOptions.CheckActor(actor, nameof(actor));
        ObjectDisposedException.ThrowIf(presentation.IsDisposed, presentation);
        RequestReadResult read = RequestReader.Read(utf8Json, Registry, limits);
        if (!read.Succeeded)
        {
            return Unread(presentation, read);
        }

        if (utf8Json.Span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            utf8Json = utf8Json[3..];
        }

        using var document = JsonDocument.Parse(utf8Json, new JsonDocumentOptions { MaxDepth = RequestReader.MaxDepth });
        return RunJson(presentation, read.Request, document.RootElement, actor);
    }

    private static ApplyResult Unread(Presentation presentation, RequestReadResult read)
    {
        var errors = new OpError[read.Errors.Count];
        for (int i = 0; i < errors.Length; i++)
        {
            errors[i] = OpError.From(read.Errors[i]);
        }

        long version = presentation.Version;
        return new ApplyResult(ApplyStatus.Rejected, false, version, version, [], errors, read.HasMoreErrors);
    }

    private static string Number(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private ApplyResult RunJson(Presentation presentation, ApplyRequest request, string json, string? actor)
    {
        // The reader ignores a leading byte order mark; so does this second read, which only looks up the ops as the request has them.
        ReadOnlyMemory<char> text = json.StartsWith('\uFEFF') ? json.AsMemory(1) : json.AsMemory();
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = RequestReader.MaxDepth });
        return RunJson(presentation, request, document.RootElement, actor);
    }

    private ApplyResult RunJson(Presentation presentation, ApplyRequest request, JsonElement root, string? actor)
    {
        DeckOperation[] batch = [.. request.Operations];
        JsonElement ops = root.GetProperty("ops");
        ApplyOptions options = actor is null ? request.Options : request.Options with { Actor = actor };
        return Run(presentation, batch, options, ops);
    }

    // The pipeline after reading: the version guard, the schema stage, then validation and application inside a transaction.
    private ApplyResult Run(Presentation presentation, DeckOperation[] batch, ApplyOptions options, JsonElement? rawOperations)
    {
        ObjectDisposedException.ThrowIf(presentation.IsDisposed, presentation);
        var run = new BatchRun(this, presentation, batch, options);
        if (options.IfMatchVersion is long expected && expected != run.VersionBefore)
        {
            run.AddError(
                new OpError(
                    PsaCodes.StaleRead,
                    null,
                    null,
                    "/ifMatchVersion",
                    PsaCodes.Format(
                        PsaCodes.StaleRead,
                        "The batch expects version " + Number(expected) + "; the deck is at version " + Number(run.VersionBefore) + ". Nothing was applied."),
                    null,
                    [Number(expected)],
                    Number(run.VersionBefore),
                    null));
            return run.Finish(ApplyStatus.Rejected);
        }

        SchemaStageResult schema = rawOperations is JsonElement raw ? SchemaStage.ValidateJson(raw, Registry) : SchemaStage.Validate(batch, Registry);
        return run.Execute(schema);
    }

    // The state of one batch while it runs.
    private sealed class BatchRun
    {
        private readonly OperationEngine _engine;
        private readonly Presentation _presentation;
        private readonly DeckOperation[] _batch;
        private readonly ApplyOptions _options;
        private readonly OperationStatus[] _statuses;
        private readonly ApplyContext?[] _applied;
        private readonly List<OpError> _errors = [];
        private bool _hasMoreErrors;

        // Whether every change the batch made can still be undone exactly: false once a change the transaction cannot undo was recorded,
        // or undoing failed, so that the version must not be set back.
        private bool _exact = true;

        public BatchRun(OperationEngine engine, Presentation presentation, DeckOperation[] batch, ApplyOptions options)
        {
            _engine = engine;
            _presentation = presentation;
            _batch = batch;
            _options = options;
            _statuses = new OperationStatus[batch.Length];
            Array.Fill(_statuses, OperationStatus.Skipped);
            _applied = new ApplyContext?[batch.Length];
            VersionBefore = presentation.Version;
        }

        public long VersionBefore { get; }

        public void AddError(OpError error)
        {
            if (_errors.Count >= MaxErrors)
            {
                _hasMoreErrors = true;
                return;
            }

            _errors.Add(error);
        }

        public ApplyResult Execute(SchemaStageResult schema)
        {
            // Operations that break their schema fail before anything changes.
            bool[] schemaFailed = new bool[_batch.Length];
            foreach (ValidationError error in schema.Errors)
            {
                int index = error.OperationIndex;
                AddError(OpError.From(error, index >= 0 && index < _batch.Length ? _batch[index].Id : null));
                if (index >= 0 && index < _batch.Length)
                {
                    schemaFailed[index] = true;
                    _statuses[index] = OperationStatus.Failed;
                }
            }

            _hasMoreErrors |= schema.HasMoreErrors;
            if (schema.Errors.Count > 0 && (_options.Atomic || schema.HasMoreErrors))
            {
                // An atomic batch is rejected as a whole; with errors left out, the operations they belong to are unknown, so nothing runs.
                return Finish(ApplyStatus.Rejected);
            }

            if (_batch.Length == 0)
            {
                return Finish(ApplyStatus.Applied);
            }

            var transaction = DeckTransaction.Begin(_presentation);
            try
            {
                return RunInTransaction(transaction, schemaFailed);
            }
            finally
            {
                if (transaction.IsOpen)
                {
                    // Only reached when something outside the guarded calls threw; leave the deck as it was.
                    transaction.Rollback();
                }
            }
        }

        public ApplyResult Finish(ApplyStatus status)
        {
            var operations = new OperationResult[_batch.Length];
            for (int i = 0; i < operations.Length; i++)
            {
                OperationStatus state = _statuses[i];
                operations[i] = new OperationResult(i, _batch[i], state, state == OperationStatus.Applied ? _applied[i] : null);
            }

            // After an exact rollback the version is set back already, so the deck's version is the answer in every case.
            return new ApplyResult(status, _options.DryRun, VersionBefore, _presentation.Version, operations, [.. _errors], _hasMoreErrors);
        }

        private ApplyResult RunInTransaction(DeckTransaction transaction, bool[] schemaFailed)
        {
            var aliases = new BatchAliases();
            int appliedCount = 0;
            int failedCount = 0;
            for (int k = 0; k < _batch.Length; k++)
            {
                if (schemaFailed[k])
                {
                    failedCount++;
                    continue;
                }

                Savepoint? savepoint = _options.Atomic ? null : transaction.CreateSavepoint("op " + Number(k));
                bool ok = RunOperation(transaction, aliases, k);
                if (!transaction.IsOpen)
                {
                    // Undoing a change failed inside the operation; the transaction is faulted and the batch cannot go on.
                    return Finish(ApplyStatus.Rejected);
                }

                if (ok)
                {
                    _statuses[k] = OperationStatus.Applied;
                    appliedCount++;
                    if (savepoint is not null)
                    {
                        transaction.Release(savepoint);
                    }

                    continue;
                }

                _statuses[k] = OperationStatus.Failed;
                failedCount++;
                if (_options.Atomic)
                {
                    for (int i = 0; i < k; i++)
                    {
                        if (_statuses[i] == OperationStatus.Applied)
                        {
                            _statuses[i] = OperationStatus.RolledBack;
                        }
                    }

                    return End(transaction, ApplyStatus.Rejected, k);
                }

                if (!TryRollback(() => transaction.RollbackTo(savepoint!), k))
                {
                    return Finish(ApplyStatus.Rejected);
                }

                transaction.Release(savepoint!);
            }

            ApplyStatus status = failedCount == 0 ? ApplyStatus.Applied : appliedCount == 0 ? ApplyStatus.Rejected : ApplyStatus.Partial;
            return End(transaction, status, -1);
        }

        // Ends the transaction: a real batch with an applied operation commits, anything else rolls back.
        private ApplyResult End(DeckTransaction transaction, ApplyStatus status, int failedIndex)
        {
            if (status != ApplyStatus.Rejected && !_options.DryRun && transaction.Changes.Count > 0)
            {
                OperationLogRecorder? log = _presentation.OperationLogRecorder;
                string? operationsJson = null;
                if (log is null || TryWriteLog(out operationsJson))
                {
                    ChangeSet changes = transaction.Commit();
                    _ = log?.Record(_options.Actor, changes.VersionBefore, changes.VersionAfter, operationsJson!);
                    return Finish(status);
                }

                // The batch cannot be logged, so it is not committed: an audit log that misses a change is worse than a rejected batch.
                status = ApplyStatus.Rejected;
                failedIndex = -1;
                for (int i = 0; i < _statuses.Length; i++)
                {
                    if (_statuses[i] == OperationStatus.Applied)
                    {
                        _statuses[i] = OperationStatus.RolledBack;
                    }
                }
            }

            if (status != ApplyStatus.Rejected && !_options.DryRun)
            {
                // Applied without a change: the results may still name an ID that a read assigned, so no ID is given back.
                transaction.KeepAllocatedIds();
            }

            if (!TryRollback(transaction.Rollback, failedIndex))
            {
                return Finish(ApplyStatus.Rejected);
            }

            if (_exact)
            {
                // The model is exactly as it was when the batch began; so is its version (FR-AIX-031, FR-AIX-032).
                _presentation.VersionStamp.RestoreAfterExactRollback(VersionBefore);
            }

            return Finish(status);
        }

        // Writes the operations that were applied as the JSON of the operation log entry (FR-ENH-260); when that fails, records PSA3809 and returns false.
        [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "An unexpected exception of the operation writers becomes PSA3809 and the batch is rolled back (FR-AIX-139).")]
        private bool TryWriteLog(out string? operationsJson)
        {
            var applied = new List<DeckOperation>(_batch.Length);
            for (int i = 0; i < _batch.Length; i++)
            {
                if (_statuses[i] == OperationStatus.Applied)
                {
                    applied.Add(_batch[i]);
                }
            }

            try
            {
                operationsJson = OperationLogRecorder.WriteOperations(_engine.Registry, applied);
                return true;
            }
            catch (Exception exception)
            {
                operationsJson = null;
                AddInternal(-1, "The operations of the batch could not be written to the operation log.", exception);
                return false;
            }
        }

        // Validates and applies operation k; returns whether it succeeded. Errors go to the result.
        [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "An unexpected exception of a validator or applier becomes PSA3809 and the batch or operation is rolled back (FR-AIX-139).")]
        private bool RunOperation(DeckTransaction transaction, BatchAliases aliases, int k)
        {
            DeckOperation operation = _batch[k];
            OperationDescriptor descriptor = _engine.Registry.GetDescriptor(operation);
            int changesBefore = transaction.Changes.Count;
            string stage = "validated";
            try
            {
                var validation = new ValidationContext(_presentation, k, aliases, _engine.Resolver);
                if (operation.As is { } alias && aliases.Declare(alias, k) is { } aliasError)
                {
                    validation.Add(aliasError);
                }

                descriptor.Validate(operation, validation);
                if (transaction.Changes.Count != changesBefore)
                {
                    AddInternal(k, "The validator of operation '" + operation.Op + "' changed the presentation; validators only read it.", null);
                    return false;
                }

                if (validation.HasErrors)
                {
                    foreach (ValidationError error in validation.Errors)
                    {
                        AddError(OpError.From(error, operation.Id));
                    }

                    _hasMoreErrors |= validation.HasMoreErrors;
                    return false;
                }

                stage = "applied";
                var applied = new ApplyContext(_presentation, k, aliases, _engine.Resolver);
                descriptor.Apply(operation, applied);
                if (!transaction.IsReversible)
                {
                    _exact = false;
                    AddInternal(k, "Operation " + Number(k) + " ('" + operation.Op + "') made a change of the presentation that cannot be undone.", null);
                    return false;
                }

                if (descriptor.IsReadOnly && transaction.Changes.Count != changesBefore)
                {
                    AddInternal(k, "Operation '" + operation.Op + "' is declared read-only but changed the presentation.", null);
                    return false;
                }

                if (operation.As is { } declared && aliases.IsDeclared(declared))
                {
                    _ = aliases.Bind(declared, applied);
                }

                _applied[k] = applied;
                return true;
            }
            catch (Exception exception)
            {
                if (!transaction.IsOpen || !transaction.IsReversible)
                {
                    _exact = false;
                }

                AddInternal(k, "Operation " + Number(k) + " ('" + operation.Op + "') failed with an unexpected error while it was " + stage + ".", exception);
                return false;
            }
        }

        // Rolls back with the given action; when undoing fails, records PSA3809 and returns false.
        private bool TryRollback(Action rollback, int index)
        {
            try
            {
                rollback();
                return true;
            }
            catch (InvalidOperationException exception)
            {
                _exact = false;
                AddInternal(index, "Undoing a change failed while the batch was rolled back.", exception);
                return false;
            }
        }

        // The correlation ID of an internal error: 32 lowercase hexadecimal digits, the first 16 bytes of SHA-256 over the ID seed of
        // the presentation, the version when the batch began, the version when the error happened, the operation and the exception type.
        // No randomness (constraint C8): the version when the error happened is never handed out twice, so the ID differs between
        // failures of a presentation unless the same batch fails before any change at the same version, which is the same failure.
        private string CorrelationId(int index, Exception? exception)
        {
            string name = "PowerSharp/PSA3809/" + _presentation.Ids.Seed.ToString("D", CultureInfo.InvariantCulture) + "/" + Number(VersionBefore) + "/"
                + Number(_presentation.Version) + "/" + Number(index) + "/" + (index >= 0 ? _batch[index].Op : string.Empty) + "/"
                + (exception?.GetType().FullName ?? string.Empty);
            Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
            _ = SHA256.HashData(Encoding.UTF8.GetBytes(name), hash);
            return Convert.ToHexStringLower(hash[..16]);
        }

        private void AddInternal(int index, string what, Exception? exception)
        {
            string correlationId = CorrelationId(index, exception);
            string rolledBack = !_exact
                ? " Not every change could be undone, so the deck may hold part of the batch."
                : _options.Atomic ? string.Empty : " Because atomic is false, only this operation was rolled back; the other operations are not affected.";
            AddError(
                new OpError(
                    PsaCodes.InternalError,
                    index < 0 ? null : index,
                    index < 0 ? null : _batch[index].Id,
                    index < 0 ? string.Empty : OpError.PointerOf(index),
                    PsaCodes.Format(PsaCodes.InternalError, what + rolledBack + " Correlation ID: " + correlationId + "."),
                    null,
                    [],
                    null,
                    null,
                    correlationId,
                    exception));
        }
    }
}
