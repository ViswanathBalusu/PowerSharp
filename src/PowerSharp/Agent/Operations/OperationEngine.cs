// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Applies batches of operations to a presentation (spec 38 section 6.2, FR-AIX-031 to FR-AIX-035, FR-AIX-139, FR-AIX-143): it reads the
/// request, checks the version guard, validates the operations against their schemas, then validates and applies each operation inside one
/// transaction, lints the changed slides, and commits, or rolls back, and reports an <see cref="ApplyResult"/>.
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
/// transaction state is how a batch validates in full before anything is committed (FR-AIX-031, open question 4). Each operation has an
/// <see cref="Primitives.Operations.OperationScope"/> of its own, whose reporter collects the diagnostics that the model raises into
/// <see cref="OperationResult.Diagnostics"/>, next to the warnings of the operation (FR-DIA-310).
/// </description></item>
/// <item><description>
/// Lint, with <see cref="ApplyOptions.Lint"/> and unless the batch failed: <see cref="Linter"/> checks the slides that the batch changed and
/// <see cref="ApplyResult.Lint"/> holds what it found. It runs before the commit, so that a dry run reports the same, and it never makes a batch fail.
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
/// <b>Cancellation and progress</b> (FR-AIX-143). The token is checked before the batch, before and after each operation, inside operations that use
/// their scope, during lint and before the commit; after the commit has begun it has no effect. A cancelled batch is rolled back whole, also
/// without <see cref="ApplyOptions.Atomic"/>, the version and the ID allocators are restored, and the result is
/// <see cref="ApplyStatus.Rejected"/> with <c>PSA0502</c> as its first error (FR-DIA-196); no <see cref="OperationCanceledException"/> is thrown. An
/// <see cref="OperationCanceledException"/> of an operation while the token is not cancelled is an internal error like any other.
/// <see cref="ApplyOptions.Progress"/> receives the progress; when it throws, the batch is rolled back and its exception propagates.
/// </para>
/// <para>
/// <b>Diagnostics outside the result.</b> When a real batch stays, the diagnostics of its applied operations are also passed on to the reporter that
/// the presentation was loaded with, as the same edits without the engine would report them. Nothing of a dry run or a rolled-back operation
/// reaches it.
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

    private const string BatchCancelledCode = "PSA0502";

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
        : this(registry, resolver, null)
    {
    }

    /// <summary>Creates an engine that lints with the rules of area modules or of the host.</summary>
    /// <param name="registry">The registered operations.</param>
    /// <param name="resolver">The resolver of refs with the step resolvers of the area modules, or <see langword="null"/> for <see cref="RefResolver.Default"/>.</param>
    /// <param name="linter">The linter of the changed slides (<see cref="ApplyOptions.Lint"/>), or <see langword="null"/> for the core rules.</param>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
    public OperationEngine(OperationRegistry registry, RefResolver? resolver, DeckLinter? linter)
    {
        ArgumentNullException.ThrowIfNull(registry);
        Registry = registry;
        Resolver = resolver ?? RefResolver.Default;
        Linter = linter ?? new DeckLinter(LintRuleRegistry.Core, Resolver);
    }

    /// <summary>Gets the registered operations.</summary>
    public OperationRegistry Registry { get; }

    /// <summary>Gets the resolver that validators use to turn refs into model nodes.</summary>
    public RefResolver Resolver { get; }

    /// <summary>Gets the linter that checks the slides a batch changed.</summary>
    public DeckLinter Linter { get; }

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
        return Apply(presentation, operations, options, CancellationToken.None);
    }

    /// <summary>Applies typed operations, which are checked against their schemas with their defaults written out, and can be cancelled.</summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="operations">The operations, in batch order.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="ApplyOptions.Default"/>.</param>
    /// <param name="cancellationToken">A token that cancels the batch: it is then rolled back and the result is rejected with <c>PSA0502</c>; nothing is thrown.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="operations"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An operation is <see langword="null"/> or its type is not registered.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A transaction is already open on <paramref name="presentation"/>, or the schema of an operation cannot be used (a defect of its module).
    /// </exception>
    public ApplyResult Apply(Presentation presentation, IReadOnlyList<DeckOperation> operations, ApplyOptions? options, CancellationToken cancellationToken)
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

        return Run(presentation, batch, options ?? ApplyOptions.Default, null, cancellationToken);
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
        return Apply(presentation, request, CancellationToken.None);
    }

    /// <summary>Applies a request that <see cref="RequestReader"/> read or a caller built, and can be cancelled; its operations are treated as typed operations.</summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">A token that cancels the batch: it is then rolled back and the result is rejected with <c>PSA0502</c>; nothing is thrown.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The type of an operation is not registered.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A transaction is already open on <paramref name="presentation"/>, or the schema of an operation cannot be used (a defect of its module).
    /// </exception>
    public ApplyResult Apply(Presentation presentation, ApplyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Apply(presentation, request.Operations, request.Options, cancellationToken);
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
        return ApplyJson(presentation, json, limits, actor, null, CancellationToken.None);
    }

    /// <summary>
    /// Reads a JSON request (spec 38 section 6.2) and applies it for an actor, with progress and cancellation; the operations are checked against
    /// their schemas as the request has them.
    /// </summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="json">The request envelope.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for <see cref="RequestLimits.Default"/>.</param>
    /// <param name="actor">The actor that the operation log records for the batch (<see cref="ApplyOptions.Actor"/>), or <see langword="null"/> for the default actor of the log.</param>
    /// <param name="progress">The handler of <see cref="ApplyOptions.Progress"/>, which the envelope cannot hold, or <see langword="null"/> for none.</param>
    /// <param name="cancellationToken">A token that cancels the batch: it is then rolled back and the result is rejected with <c>PSA0502</c>; nothing is thrown.</param>
    /// <returns>The result; a request that cannot be read is <see cref="ApplyStatus.Rejected"/> with the reader's errors.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="actor"/> is empty, too long, has a control character or is not well-formed UTF-16.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A transaction is already open on <paramref name="presentation"/>, or the schema of an operation cannot be used (a defect of its module).
    /// </exception>
    public ApplyResult ApplyJson(
        Presentation presentation,
        string json,
        RequestLimits? limits,
        string? actor,
        IProgress<ProgressInfo>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(json);
        OperationLogOptions.CheckActor(actor, nameof(actor));
        ObjectDisposedException.ThrowIf(presentation.IsDisposed, presentation);
        RequestReadResult read = RequestReader.Read(json, Registry, limits);
        return read.Succeeded ? RunJson(presentation, read.Request, json, actor, progress, cancellationToken) : Unread(presentation, read);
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
        return ApplyJson(presentation, utf8Json, limits, actor, null, CancellationToken.None);
    }

    /// <summary>
    /// Reads a UTF-8 JSON request (spec 38 section 6.2) and applies it for an actor, with progress and cancellation; the operations are checked against
    /// their schemas as the request has them.
    /// </summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="utf8Json">The request envelope.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for <see cref="RequestLimits.Default"/>.</param>
    /// <param name="actor">The actor that the operation log records for the batch (<see cref="ApplyOptions.Actor"/>), or <see langword="null"/> for the default actor of the log.</param>
    /// <param name="progress">The handler of <see cref="ApplyOptions.Progress"/>, which the envelope cannot hold, or <see langword="null"/> for none.</param>
    /// <param name="cancellationToken">A token that cancels the batch: it is then rolled back and the result is rejected with <c>PSA0502</c>; nothing is thrown.</param>
    /// <returns>The result; a request that cannot be read is <see cref="ApplyStatus.Rejected"/> with the reader's errors.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="actor"/> is empty, too long, has a control character or is not well-formed UTF-16.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A transaction is already open on <paramref name="presentation"/>, or the schema of an operation cannot be used (a defect of its module).
    /// </exception>
    public ApplyResult ApplyJson(
        Presentation presentation,
        ReadOnlyMemory<byte> utf8Json,
        RequestLimits? limits,
        string? actor,
        IProgress<ProgressInfo>? progress,
        CancellationToken cancellationToken)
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
        return RunJson(presentation, read.Request, document.RootElement, actor, progress, cancellationToken);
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

    private ApplyResult RunJson(
        Presentation presentation,
        ApplyRequest request,
        string json,
        string? actor,
        IProgress<ProgressInfo>? progress,
        CancellationToken cancellationToken)
    {
        // The reader ignores a leading byte order mark; so does this second read, which only looks up the ops as the request has them.
        ReadOnlyMemory<char> text = json.StartsWith('\uFEFF') ? json.AsMemory(1) : json.AsMemory();
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = RequestReader.MaxDepth });
        return RunJson(presentation, request, document.RootElement, actor, progress, cancellationToken);
    }

    private ApplyResult RunJson(
        Presentation presentation,
        ApplyRequest request,
        JsonElement root,
        string? actor,
        IProgress<ProgressInfo>? progress,
        CancellationToken cancellationToken)
    {
        DeckOperation[] batch = [.. request.Operations];
        JsonElement ops = root.GetProperty("ops");
        ApplyOptions options = request.Options with { Actor = actor, Progress = progress };
        return Run(presentation, batch, options, ops, cancellationToken);
    }

    // The pipeline after reading: the version guard, the schema stage, then validation and application inside a transaction.
    private ApplyResult Run(Presentation presentation, DeckOperation[] batch, ApplyOptions options, JsonElement? rawOperations, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(presentation.IsDisposed, presentation);
        using var run = new BatchRun(this, presentation, batch, options, cancellationToken);
        if (cancellationToken.IsCancellationRequested)
        {
            return run.Cancelled();
        }

        if (VersionGuard.Check(options.IfMatchVersion, run.VersionBefore) is { } stale)
        {
            run.AddError(stale);
            return run.Finish(ApplyStatus.Rejected);
        }

        SchemaStageResult schema = rawOperations is JsonElement raw ? SchemaStage.ValidateJson(raw, Registry) : SchemaStage.Validate(batch, Registry);
        return run.Execute(schema);
    }

    // The state of one batch while it runs.
    private sealed class BatchRun : IDisposable
    {
        private readonly OperationEngine _engine;
        private readonly Presentation _presentation;
        private readonly OperationLogRecorder? _logBefore;
        private readonly DeckOperation[] _batch;
        private readonly ApplyOptions _options;
        private readonly CancellationToken _cancellation;
        private readonly BatchProgress _progress;
        private readonly OperationStatus[] _statuses;
        private readonly ApplyContext?[] _applied;
        private readonly OperationDiagnostics?[] _diagnostics;
        private readonly List<OpError> _errors = [];
        private bool _hasMoreErrors;

        // The source decks of importSlides, shared by the operations of the batch.
        private readonly Slides.ImportSources _sources;

        // The reporter that the presentation had before the batch; it comes back when the batch ends.
        private readonly DiagnosticsReporter? _editDiagnostics;

        // The slides before the batch, when lint is on.
        private HashSet<uint> _slidesBefore = [];
        private LintReport? _lint;
        private Diagnostic[] _lintDiagnostics = [];
        private DeckViewChange[] _diff = [];
        private bool _hasMoreDiff;

        // The views before the changes, when the caller wants a diff.
        private DiffRecorder? _recorder;

        // Whether every change the batch made can still be undone exactly: false once a change the transaction cannot undo was recorded,
        // or undoing failed, so that the version must not be set back.
        private bool _exact = true;

        public BatchRun(OperationEngine engine, Presentation presentation, DeckOperation[] batch, ApplyOptions options, CancellationToken cancellation)
        {
            _engine = engine;
            _presentation = presentation;
            _batch = batch;
            _options = options;
            _cancellation = cancellation;
            _progress = new BatchProgress(options.Progress, options.TimeProvider, batch.Length);
            _statuses = new OperationStatus[batch.Length];
            Array.Fill(_statuses, OperationStatus.Skipped);
            _applied = new ApplyContext?[batch.Length];
            _diagnostics = new OperationDiagnostics?[batch.Length];
            _editDiagnostics = presentation.EditDiagnostics;
            _sources = new Slides.ImportSources(options.SourceDecks);
            VersionBefore = presentation.Version;
            _logBefore = presentation.OperationLogRecorder;
        }

        public void Dispose()
        {
            _sources.Dispose();
        }

        private enum Outcome
        {
            // The operation was applied.
            Applied,

            // The operation failed; its errors are in the result.
            Failed,

            // The operation was cancelled half way.
            Interrupted,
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

            _progress.Begin();
            if (_batch.Length == 0)
            {
                if (_cancellation.IsCancellationRequested)
                {
                    return Cancelled();
                }

                _lint = _options.Lint ? LintStage.Empty(_engine.Linter, VersionBefore) : null;
                _progress.Complete();
                return Finish(ApplyStatus.Applied);
            }

            var transaction = DeckTransaction.Begin(_presentation);
            try
            {
                _presentation.VersionStamp.EnterBatchVersion();
                _presentation.EditDiagnostics = null;
                if (_options.Lint)
                {
                    _slidesBefore = LintStage.SlideIds(_presentation);
                }

                return RunInTransaction(transaction, schemaFailed);
            }
            finally
            {
                if (transaction.IsOpen)
                {
                    Abandon(transaction);
                }

                _presentation.EditDiagnostics = _editDiagnostics;
            }
        }

        // The result of a batch that was cancelled; whatever it did is undone already.
        public ApplyResult Cancelled()
        {
            string detail = _exact
                ? "Nothing of it was applied; the deck and its version are as they were."
                : "Not every change could be undone, so the deck may hold part of the batch.";
            if (_errors.Count >= MaxErrors)
            {
                _errors.RemoveAt(_errors.Count - 1);
                _hasMoreErrors = true;
            }

            // First, because it is about the batch as a whole; operations that failed before, when the batch is not atomic, keep their errors.
            _errors.Insert(
                0,
                new OpError(
                    BatchCancelledCode,
                    null,
                    null,
                    string.Empty,
                    PsaCodes.Format(BatchCancelledCode, detail),
                    null,
                    [],
                    null,
                    "Send the batch again if its changes are still wanted."));
            return Finish(ApplyStatus.Rejected);
        }

        public ApplyResult Finish(ApplyStatus status)
        {
            OperationResult[] operations = Results();

            // After an exact rollback the version is set back already, so the deck's version is the answer in every case.
            long version = _presentation.Version;
            LintReport? lint = status == ApplyStatus.Rejected ? null : _lint?.WithVersion(version);
            return new ApplyResult(
                status,
                _options.DryRun,
                VersionBefore,
                version,
                operations,
                [.. _errors],
                _hasMoreErrors,
                lint,
                status == ApplyStatus.Rejected ? null : _diff,
                status != ApplyStatus.Rejected && _hasMoreDiff);
        }

        private OperationResult[] Results()
        {
            var operations = new OperationResult[_batch.Length];
            for (int i = 0; i < operations.Length; i++)
            {
                OperationStatus state = _statuses[i];
                operations[i] = new OperationResult(i, _batch[i], state, state == OperationStatus.Applied ? _applied[i] : null, _diagnostics[i]);
            }

            return operations;
        }

        private ApplyResult RunInTransaction(DeckTransaction transaction, bool[] schemaFailed)
        {
            var aliases = new BatchAliases();
            _recorder = _options.ReturnDiff ? new DiffRecorder(transaction, _engine.Resolver) : null;
            int appliedCount = 0;
            int failedCount = 0;
            for (int k = 0; k < _batch.Length; k++)
            {
                if (_cancellation.IsCancellationRequested)
                {
                    return Cancel(transaction);
                }

                if (schemaFailed[k])
                {
                    failedCount++;
                    _progress.Advance(k + 1);
                    continue;
                }

                Savepoint? savepoint = _options.Atomic ? null : transaction.CreateSavepoint("op " + Number(k));
                Outcome outcome = RunOperation(transaction, aliases, k);
                _progress.ThrowIfFaulted();
                _statuses[k] = outcome switch
                {
                    Outcome.Applied => OperationStatus.Applied,
                    Outcome.Failed => OperationStatus.Failed,
                    _ => OperationStatus.RolledBack,
                };
                if (!transaction.IsOpen)
                {
                    // Undoing a change failed inside the operation; the transaction is faulted and the batch cannot go on.
                    RollBackStatuses();
                    _statuses[k] = OperationStatus.Failed;
                    return Finish(ApplyStatus.Rejected);
                }

                if (outcome == Outcome.Interrupted || _cancellation.IsCancellationRequested)
                {
                    return Cancel(transaction);
                }

                if (outcome == Outcome.Applied)
                {
                    appliedCount++;
                    if (savepoint is not null)
                    {
                        transaction.Release(savepoint);
                    }

                    _progress.Advance(k + 1);
                    continue;
                }

                failedCount++;
                if (_options.Atomic)
                {
                    RollBackStatuses();
                    return End(transaction, ApplyStatus.Rejected, k);
                }

                if (!TryRollback(() => transaction.RollbackTo(savepoint!), k))
                {
                    RollBackStatuses();
                    return Finish(ApplyStatus.Rejected);
                }

                transaction.Release(savepoint!);
                _progress.Advance(k + 1);
            }

            ApplyStatus status = failedCount == 0 ? ApplyStatus.Applied : appliedCount == 0 ? ApplyStatus.Rejected : ApplyStatus.Partial;
            return End(transaction, status, -1);
        }

        // Ends the transaction: a real batch with an applied operation commits, anything else rolls back.
        private ApplyResult End(DeckTransaction transaction, ApplyStatus status, int failedIndex)
        {
            if (status != ApplyStatus.Rejected && _options.Lint)
            {
                _progress.BeginLint();
            }

            if (status != ApplyStatus.Rejected && _options.Lint && !TryLint(transaction))
            {
                RollBackStatuses();
                return Finish(ApplyStatus.Rejected);
            }

            if (status != ApplyStatus.Rejected && _cancellation.IsCancellationRequested)
            {
                return Cancel(transaction);
            }

            bool commits = status != ApplyStatus.Rejected && !_options.DryRun && transaction.Changes.Count > 0;
            if (commits)
            {
                _options.Committing?.Invoke(_presentation, Results());
            }

            // A batch that removed the log is not in the new one: its operations and its actor would bring back what was removed (FR-ENH-263).
            OperationLogRecorder? log = commits && ReferenceEquals(_presentation.OperationLogRecorder, _logBefore) ? _logBefore : null;
            string? operationsJson = null;
            if (log is not null && !TryWriteLog(out operationsJson))
            {
                // The batch cannot be logged, so it is not committed: an audit log that misses a change is worse than a rejected batch.
                status = ApplyStatus.Rejected;
                commits = false;
                failedIndex = -1;
                RollBackStatuses();
            }

            if (status != ApplyStatus.Rejected)
            {
                // Before the commit, so that a handler that throws still ends the batch (FR-DIA-214). From here on nothing can be cancelled.
                _progress.Complete();
                if (!_options.DryRun)
                {
                    ForwardDiagnostics();
                }
            }

            if (status != ApplyStatus.Rejected && _recorder is not null)
            {
                _diff = DeckViewDiff.Capture(_recorder, AppliedContexts(), out _hasMoreDiff);
            }

            if (commits)
            {
                // History reports to the reporter of the presentation when it records the commit.
                _presentation.EditDiagnostics = _editDiagnostics;
                ChangeSet changes = transaction.Commit();
                _ = log?.Record(_options.Actor, changes.VersionBefore, changes.VersionAfter, operationsJson!);
                return Finish(status);
            }

            if (status != ApplyStatus.Rejected && !_options.DryRun)
            {
                // Applied without a change: the results may still name an ID that a read assigned, so no ID is given back.
                transaction.KeepAllocatedIds();
            }

            if (!TryRollback(transaction.Rollback, failedIndex))
            {
                RollBackStatuses();
                return Finish(ApplyStatus.Rejected);
            }

            RestoreVersion();
            return Finish(status);
        }

        private IEnumerable<ApplyContext> AppliedContexts()
        {
            for (int i = 0; i < _statuses.Length; i++)
            {
                if (_statuses[i] == OperationStatus.Applied && _applied[i] is { } context)
                {
                    yield return context;
                }
            }
        }

        // Rolls back a cancelled batch, atomic or not (FR-DIA-196).
        private ApplyResult Cancel(DeckTransaction transaction)
        {
            RollBackStatuses();
            _exact &= transaction.IsReversible;
            if (TryRollback(transaction.Rollback, -1))
            {
                RestoreVersion();
            }

            return Cancelled();
        }

        // Leaves the deck as it was when an exception goes through to the caller: one of the progress handler, or of something outside the guarded calls.
        private void Abandon(DeckTransaction transaction)
        {
            _exact &= transaction.IsReversible;
            try
            {
                transaction.Rollback();
            }
            catch (InvalidOperationException)
            {
                // The exception that ended the batch matters more than the failed rollback, which left the transaction faulted.
                _exact = false;
            }

            RestoreVersion();
        }

        // After an exact rollback the model is as it was when the batch began, and so is its version (FR-AIX-031, FR-AIX-032).
        private void RestoreVersion()
        {
            if (_exact)
            {
                _presentation.VersionStamp.RestoreAfterExactRollback(VersionBefore);
            }
        }

        private void RollBackStatuses()
        {
            for (int i = 0; i < _statuses.Length; i++)
            {
                if (_statuses[i] == OperationStatus.Applied)
                {
                    _statuses[i] = OperationStatus.RolledBack;
                }
            }
        }

        // Lints the changed slides; returns false only when the transaction is faulted. A rule that changed the deck, which the linter notes, is undone.
        private bool TryLint(DeckTransaction transaction)
        {
            Savepoint savepoint = transaction.CreateSavepoint("lint");
            using var diagnostics = new OperationDiagnostics(cancellation: _cancellation);
            _presentation.EditDiagnostics = diagnostics.Reporter;
            try
            {
                _lint = LintStage.Run(_engine.Linter, _presentation, transaction.Changes, _slidesBefore, _cancellation);
                diagnostics.Complete();
                _lintDiagnostics = diagnostics.ToRaised();
            }
            catch (Exception) when (_cancellation.IsCancellationRequested)
            {
                // The caller looks at the token next and rolls the batch back.
                return true;
            }
            finally
            {
                _presentation.EditDiagnostics = null;
            }

            _exact &= transaction.IsReversible;
            if (!TryRollback(() => transaction.RollbackTo(savepoint), -1))
            {
                return false;
            }

            transaction.Release(savepoint);
            return true;
        }

        // Passes what the model reported on to the reporter of the presentation, as the edits without the engine would have reported it.
        private void ForwardDiagnostics()
        {
            if (_editDiagnostics is null)
            {
                return;
            }

            for (int i = 0; i < _batch.Length; i++)
            {
                if (_statuses[i] == OperationStatus.Applied && _diagnostics[i] is { } diagnostics)
                {
                    Forward(_editDiagnostics, diagnostics.ToRaised());
                }
            }

            Forward(_editDiagnostics, _lintDiagnostics);

            static void Forward(DiagnosticsReporter reporter, Diagnostic[] raised)
            {
                foreach (Diagnostic diagnostic in raised)
                {
                    reporter.Report(diagnostic);
                }
            }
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

        // Runs operation k in a scope of its own, with the reporter of the scope as the one that the model uses.
        private Outcome RunOperation(DeckTransaction transaction, BatchAliases aliases, int k)
        {
            IProgress<ProgressInfo>? progress = _progress.BeginOperation(k);
            var diagnostics = new OperationDiagnostics(progress, _options.TimeProvider, _cancellation);
            _diagnostics[k] = diagnostics;
            _presentation.EditDiagnostics = diagnostics.Reporter;
            try
            {
                return RunOperation(transaction, aliases, k, diagnostics, progress);
            }
            finally
            {
                // The rollback of an operation goes through the mutators of the model too; what they say about it is of no interest.
                _presentation.EditDiagnostics = null;
                _progress.EndOperation();
                diagnostics.Dispose();
            }
        }

        // Validates and applies operation k; errors go to the result.
        [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "An unexpected exception of a validator or applier becomes PSA3809 and the batch or operation is rolled back (FR-AIX-139).")]
        private Outcome RunOperation(DeckTransaction transaction, BatchAliases aliases, int k, OperationDiagnostics diagnostics, IProgress<ProgressInfo>? progress)
        {
            DeckOperation operation = _batch[k];
            OperationDescriptor descriptor = _engine.Registry.GetDescriptor(operation);
            int changesBefore = transaction.Changes.Count;
            string stage = "validated";
            var batch = new BatchInfo(_engine.Registry, VersionBefore, IsUntouched: changesBefore == 0);
            try
            {
                var validation = new ValidationContext(_presentation, k, aliases, _engine.Resolver, diagnostics) { Resources = _options.Resources, Layout = _options.Layout, IsAtomic = _options.Atomic, Sources = _sources, Host = _options.Host, Batch = batch };
                if (operation.As is { } alias && aliases.Declare(alias, k) is { } aliasError)
                {
                    validation.Add(aliasError);
                }

                descriptor.Validate(operation, validation);
                if (transaction.Changes.Count != changesBefore)
                {
                    _exact &= transaction.IsReversible;
                    AddInternal(k, "The validator of operation '" + operation.Op + "' changed the presentation; validators only read it.", null);
                    return Outcome.Failed;
                }

                if (validation.HasErrors)
                {
                    foreach (ValidationError error in validation.Errors)
                    {
                        AddError(OpError.From(error, operation.Id));
                    }

                    _hasMoreErrors |= validation.HasMoreErrors;
                    return Outcome.Failed;
                }

                stage = "applied";
                var applied = new ApplyContext(_presentation, k, aliases, _engine.Resolver, diagnostics, progress) { Recorder = _recorder, IsDryRun = _options.DryRun, Layout = _options.Layout, Resources = _options.Resources, Sources = _sources, Host = _options.Host, Batch = batch };
                descriptor.Apply(operation, applied);

                // The scope ends here: what it still holds is released, and the final report of the operation is the one of the batch.
                _progress.EndOperation();
                diagnostics.Complete();
                if (!transaction.IsReversible)
                {
                    _exact = false;
                    AddInternal(k, "Operation " + Number(k) + " ('" + operation.Op + "') made a change of the presentation that cannot be undone.", null);
                    return Outcome.Failed;
                }

                if (descriptor.IsReadOnly && transaction.Changes.Count != changesBefore)
                {
                    AddInternal(k, "Operation '" + operation.Op + "' is declared read-only but changed the presentation.", null);
                    return Outcome.Failed;
                }

                if (operation.As is { } declared && aliases.IsDeclared(declared))
                {
                    _ = aliases.Bind(declared, applied);
                }

                _applied[k] = applied;
                return Outcome.Applied;
            }
            catch (Exception exception)
            {
                if (!transaction.IsOpen || !transaction.IsReversible)
                {
                    _exact = false;
                }

                // An exception of the progress handler belongs to the caller, whatever the operation made of it.
                _progress.ThrowIfFaulted();
                if (exception is OperationCanceledException && _cancellation.IsCancellationRequested)
                {
                    return Outcome.Interrupted;
                }

                if (exception is NestedOperationException nested)
                {
                    foreach (OpError error in nested.Errors)
                    {
                        AddError(error.Inside(k, operation.Id));
                    }

                    return Outcome.Failed;
                }

                // A limit or the time budget is not a defect: it has its own operation error (FR-DIA-312).
                if (ResourceOperationErrors.TryMap(exception, k, operation.Id) is { } resourceError)
                {
                    AddError(resourceError);
                    return Outcome.Failed;
                }

                AddInternal(k, "Operation " + Number(k) + " ('" + operation.Op + "') failed with an unexpected error while it was " + stage + ".", exception);
                return Outcome.Failed;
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
        // failures of a presentation: every batch runs at a version of its own.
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
