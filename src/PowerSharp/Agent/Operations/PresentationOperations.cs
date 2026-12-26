// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The entry point that applies operations to a presentation without any setup (spec 38 section 6.2, FR-AIX-030): the
/// <see cref="Apply(Presentation, IReadOnlyList{DeckOperation}, ApplyOptions?)"/> extension of <see cref="Presentation"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Apply(Presentation, IReadOnlyList{DeckOperation}, ApplyOptions?)"/> runs the shared <see cref="OperationEngine"/> over
/// <see cref="OperationRegistry.Core"/>, so every built-in operation (<see cref="CoreOperationModules"/>) is reachable without a registry
/// of the caller. A host that also uses operations of other packages creates its own <see cref="OperationEngine"/> over a registry that
/// adds their modules to <see cref="OperationRegistryBuilder.AddCore"/>, and calls <see cref="OperationEngine.Apply(Presentation, IReadOnlyList{DeckOperation}, ApplyOptions?)"/>.
/// </para>
/// <para>
/// A batch runs in one transaction on the calling thread and ends either committed or rolled back. With the overload that takes a
/// <see cref="CancellationToken"/> a cancelled batch is rolled back whole and reported as rejected with <c>PSA0502</c> (FR-AIX-143);
/// <see cref="ApplyOptions.Progress"/> receives its progress.
/// </para>
/// </remarks>
public static class PresentationOperations
{
    // The engine is immutable, so one instance serves every presentation and thread.
    private static readonly Lazy<OperationEngine> s_engine = new(static () => new OperationEngine(OperationRegistry.Core));

    /// <summary>
    /// Applies a batch of operations to a presentation: parse, schema validation, semantic validation against the current deck, application
    /// inside a transaction, and the result (spec 38 sections 6.2 and 6.3). With <see cref="ApplyOptions.Atomic"/> (the default) any failure
    /// rolls the deck back to its state before the batch; a dry run leaves the deck unchanged and reports what the real run would.
    /// </summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="ops">The operations, in batch order; each of a type that a core module registers.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="ApplyOptions.Default"/>.</param>
    /// <returns>The result: the status, the versions before and after, one result per operation and the errors.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="ops"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An operation is <see langword="null"/>, or its type is in no core module.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">A transaction is already open on <paramref name="presentation"/>.</exception>
    [SuppressMessage("ApiDesign", "RS0027:API with optional parameter(s) should have the most parameters amongst its public overloads", Justification = "The longer overload has no optional parameter, so no call is ambiguous; the signature of spec 38 section 6.2 stays as it is.")]
    public static ApplyResult Apply(this Presentation presentation, IReadOnlyList<DeckOperation> ops, ApplyOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(ops);
        return s_engine.Value.Apply(presentation, ops, options);
    }

    /// <summary>
    /// Applies a batch of operations like <see cref="Apply(Presentation, IReadOnlyList{DeckOperation}, ApplyOptions?)"/>, and rolls it back, atomic or
    /// not, when <paramref name="cancellationToken"/> is cancelled before it is committed.
    /// </summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="ops">The operations, in batch order; each of a type that a core module registers.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="ApplyOptions.Default"/>.</param>
    /// <param name="cancellationToken">A token that cancels the batch: the result is then rejected with <c>PSA0502</c>; nothing is thrown.</param>
    /// <returns>The result: the status, the versions before and after, one result per operation and the errors.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="ops"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An operation is <see langword="null"/>, or its type is in no core module.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">A transaction is already open on <paramref name="presentation"/>.</exception>
    public static ApplyResult Apply(this Presentation presentation, IReadOnlyList<DeckOperation> ops, ApplyOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(ops);
        return s_engine.Value.Apply(presentation, ops, options, cancellationToken);
    }
}
