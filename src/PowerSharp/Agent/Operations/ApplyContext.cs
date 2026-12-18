// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// What an operation applier works with: the presentation to change, the position of the operation in the batch, and the lists in which
/// it reports the refs it created, changed and deleted (spec 38 sections 6.2 and 6.3, FR-AIX-030, FR-AIX-035).
/// </summary>
/// <remarks>
/// <para>
/// The engine creates one context per operation and applies the operation inside a transaction, which records every model change and
/// rolls it back when the batch fails (FR-AIX-031, FR-AIX-140); an applier only changes the model and reports. The reported refs become the
/// per-operation result of <c>ApplyResult</c>.
/// </para>
/// <para>
/// Each list keeps the order of the first report and ignores a ref that it already holds. Refs are canonical (<see cref="ElementRef.Of(object)"/>
/// gives the ref of a node), so that a result never contains a positional alias or document text.
/// </para>
/// </remarks>
public sealed class ApplyContext
{
    private readonly RefList _created = new();
    private readonly RefList _changed = new();
    private readonly RefList _deleted = new();

    /// <summary>Creates the context of one operation.</summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="operationIndex">The zero-based position of the operation in the batch.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operationIndex"/> is negative.</exception>
    internal ApplyContext(Presentation presentation, int operationIndex)
        : this(presentation, operationIndex, null, null)
    {
    }

    /// <summary>Creates the context of one operation of a batch.</summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="operationIndex">The zero-based position of the operation in the batch.</param>
    /// <param name="aliases">The aliases of the batch, or <see langword="null"/> for an empty set.</param>
    /// <param name="resolver">The resolver of refs, or <see langword="null"/> for <see cref="RefResolver.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operationIndex"/> is negative.</exception>
    internal ApplyContext(Presentation presentation, int operationIndex, BatchAliases? aliases, RefResolver? resolver)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentOutOfRangeException.ThrowIfNegative(operationIndex);
        Presentation = presentation;
        OperationIndex = operationIndex;
        Aliases = aliases ?? new BatchAliases();
        Resolver = resolver ?? RefResolver.Default;
    }

    /// <summary>Gets the presentation to change.</summary>
    public Presentation Presentation { get; }

    /// <summary>Gets the zero-based position of the operation in the batch.</summary>
    public int OperationIndex { get; }

    /// <summary>Gets the aliases that earlier operations of the batch declared and bound (FR-AIX-137), the same set the validator saw.</summary>
    public BatchAliases Aliases { get; }

    /// <summary>Gets the resolver that turns refs into model nodes, the same one the validator used.</summary>
    public RefResolver Resolver { get; }

    /// <summary>Gets the refs of the elements the operation created, in the order of their first report.</summary>
    public IReadOnlyList<ElementRef> Created => _created.View;

    /// <summary>Gets the refs of the elements the operation changed, in the order of their first report.</summary>
    public IReadOnlyList<ElementRef> Changed => _changed.View;

    /// <summary>Gets the refs of the elements the operation deleted, in the order of their first report.</summary>
    public IReadOnlyList<ElementRef> Deleted => _deleted.View;

    /// <summary>
    /// Resolves a ref that the operation's validator has checked to the model node it addresses: a canonical ref, an input alias or a
    /// ref that starts with a batch alias (<c>$box/text</c>), against the presentation as the preceding operations left it.
    /// </summary>
    /// <typeparam name="TNode">The model type the operation needs, such as <c>Shape</c> or <c>Slide</c>.</typeparam>
    /// <param name="target">The ref text, as the operation has it.</param>
    /// <returns>The node.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The ref does not resolve to a <typeparamref name="TNode"/>. The validator should have reported that; the engine turns the
    /// exception into <c>PSA3809</c> and rolls the change back.
    /// </exception>
    public TNode ResolveTarget<TNode>(string target)
        where TNode : class
    {
        ArgumentNullException.ThrowIfNull(target);
        string pointer = "/ops/" + OperationIndex.ToString(CultureInfo.InvariantCulture);
        if (Aliases.Expand(target, OperationIndex, pointer, out string expanded) is null
            && RefAliases.TryNormalize(Presentation, expanded, out ElementRef? reference)
            && Resolver.TryResolve(Presentation, reference, out object? node, out _)
            && node is TNode typed)
        {
            return typed;
        }

        throw new InvalidOperationException(
            "Operation " + OperationIndex.ToString(CultureInfo.InvariantCulture) + " targets '" + MessageText.Sanitize(target) + "', which does not resolve to a "
                + typeof(TNode).Name + "; its validator should have rejected it.");
    }

    /// <summary>Reports an element the operation created.</summary>
    /// <param name="reference">The canonical ref of the new element.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    public void ReportCreated(ElementRef reference)
    {
        _created.Add(reference);
    }

    /// <summary>Reports an element the operation changed.</summary>
    /// <param name="reference">The canonical ref of the element.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    public void ReportChanged(ElementRef reference)
    {
        _changed.Add(reference);
    }

    /// <summary>Reports an element the operation deleted.</summary>
    /// <param name="reference">The canonical ref the element had before it was deleted.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    public void ReportDeleted(ElementRef reference)
    {
        _deleted.Add(reference);
    }

    // An insertion-ordered set of refs with a read-only view.
    private sealed class RefList
    {
        private readonly List<ElementRef> _items = [];
        private readonly HashSet<ElementRef> _seen = [];

        public RefList()
        {
            View = new ReadOnlyCollection<ElementRef>(_items);
        }

        public ReadOnlyCollection<ElementRef> View { get; }

        public void Add(ElementRef reference)
        {
            ArgumentNullException.ThrowIfNull(reference);
            if (_seen.Add(reference))
            {
                _items.Add(reference);
            }
        }
    }
}
