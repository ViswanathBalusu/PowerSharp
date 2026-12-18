// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using PowerSharp.Agent.Refs;

namespace PowerSharp.Agent.Operations;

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
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentOutOfRangeException.ThrowIfNegative(operationIndex);
        Presentation = presentation;
        OperationIndex = operationIndex;
    }

    /// <summary>Gets the presentation to change.</summary>
    public Presentation Presentation { get; }

    /// <summary>Gets the zero-based position of the operation in the batch.</summary>
    public int OperationIndex { get; }

    /// <summary>Gets the refs of the elements the operation created, in the order of their first report.</summary>
    public IReadOnlyList<ElementRef> Created => _created.View;

    /// <summary>Gets the refs of the elements the operation changed, in the order of their first report.</summary>
    public IReadOnlyList<ElementRef> Changed => _changed.View;

    /// <summary>Gets the refs of the elements the operation deleted, in the order of their first report.</summary>
    public IReadOnlyList<ElementRef> Deleted => _deleted.View;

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
