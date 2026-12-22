// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp;

/// <summary>
/// The slides of a presentation in show order (<c>p:sldIdLst</c>, spec 07 sections 3.4 and 4.2, IR-DOM-002). The
/// presentation owns every slide in it: a slide's <see cref="ModelNode.Parent"/> is <see langword="null"/> and its
/// <see cref="ModelNode.Presentation"/> is the presentation.
/// </summary>
/// <remarks>
/// <para>
/// The collection is never <see langword="null"/>; a presentation without slides has an empty one. Each call that adds, removes or moves slides is
/// one change of the presentation and one undo step. The format readers
/// attach the slides they read through the collection, which keeps the presentation's ID index (<see cref="FindById"/>) and
/// <see cref="Slide.Index"/> current. Every insertion, removal and move also keeps the sections of the presentation consistent with the
/// slide order (spec 07 section 6.5, FR-DOM-141, FR-DOM-148).
/// </para>
/// </remarks>
public sealed class SlideCollection : ModelCollection<Slide>, ISlidePositions
{
    private static readonly ResourceLimits s_defaultLimits = new();

    private readonly Presentation _presentation;

    // The links that the removal under way reset.
    private IReadOnlyList<HyperlinkUse> _resetLinks = [];

    // Whether a caller waits for the links; a removal by undo or rollback has none and must leave no trace in this object.
    private bool _reportsResetLinks;

    /// <summary>Initializes the empty slide collection of <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation that owns the slides.</param>
    internal SlideCollection(Presentation presentation)
        : base(presentation)
    {
        _presentation = presentation;
    }

    /// <inheritdoc/>
    int ISlidePositions.FirstSlideNumber => _presentation.FirstSlideNumber;

    /// <summary>Returns the slide with the file ID <paramref name="id"/> (<c>p:sldId@id</c>, FR-DOM-004).</summary>
    /// <param name="id">The slide ID.</param>
    /// <returns>The slide, or <see langword="null"/> when no slide of the presentation has the ID.</returns>
    public Slide? FindById(uint id)
    {
        return _presentation.PageIndex.Find(id) as Slide;
    }

    /// <summary>Gets or sets the limits that new slides are checked against (<c>MaxSlides</c>); the defaults until a reader sets those of the load.</summary>
    internal ResourceLimits Limits { get; set; } = s_defaultLimits;

    /// <summary>Adds a slide based on a layout at the end; see <see cref="Insert"/>.</summary>
    /// <param name="layout">A layout of the presentation.</param>
    /// <returns>The new slide.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">No master of the presentation has the layout.</exception>
    /// <exception cref="InvalidOperationException">The layout belongs to another presentation.</exception>
    /// <exception cref="ResourceLimitExceededException">The presentation has as many slides as it may have, or has used every slide ID.</exception>
    public Slide Add(SlideLayout layout)
    {
        return Insert(Count, layout);
    }

    /// <summary>
    /// Inserts a slide based on a layout (FR-DOM-021 to FR-DOM-023). It gets one empty placeholder for each placeholder of the layout; the date, footer and slide number only
    /// when the header and footer flags of the layout, or of its master when the layout has none, ask for them. It joins the section of the slide before it, or the first section at position 0.
    /// </summary>
    /// <param name="index">The position of the new slide, 0 to <see cref="ModelCollection{T}.Count"/>.</param>
    /// <param name="layout">A layout of the presentation.</param>
    /// <returns>The new slide.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not a position from 0 to the number of slides.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">No master of the presentation has the layout.</exception>
    /// <exception cref="InvalidOperationException">The layout belongs to another presentation.</exception>
    /// <exception cref="ResourceLimitExceededException">The presentation has as many slides as it may have, or has used every slide ID.</exception>
    public Slide Insert(int index, SlideLayout layout)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Count);
        ArgumentNullException.ThrowIfNull(layout);
        if (!ReferenceEquals(layout.HomePresentation, _presentation))
        {
            throw new InvalidOperationException(
                "Cannot base a slide on " + layout.DiagnosticName + ": the layout belongs to another presentation. Copy it with the Importer of this presentation first.");
        }

        if (layout.Master is not { } master || !ReferenceEquals(master.Presentation, _presentation))
        {
            throw new ArgumentException("No slide master of the presentation has the layout.", nameof(layout));
        }

        ThrowIfNoRoom(1);

        PresentationVersion stamp = _presentation.VersionStamp;
        using var mutation = MutationScope.Begin(stamp);
        Slide? slide = null;
        stamp.BeginBatch();
        try
        {
            slide = SlideFactory.Create(_presentation, layout, index);
            AttachAt(index, slide);
        }
        finally
        {
            stamp.EndBatch(ChangeKind.Insert, _presentation, slide, index, null);
        }

        return slide;
    }

    /// <summary>Copies a slide to the end of the presentation; see <see cref="InsertClone"/>.</summary>
    /// <param name="source">The slide.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The copy.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> is in no presentation, or the options name something of another presentation.</exception>
    /// <exception cref="ResourceLimitExceededException">The presentation has as many slides as the limit allows.</exception>
    public Slide AddClone(Slide source, CloneOptions? options = null)
    {
        return InsertClone(Count, source, options);
    }

    /// <summary>
    /// Copies a slide with its notes, comments, customer data, tags, timing and transition (FR-DOM-280). The copy has a slide ID and creation ID of its own; its shapes keep their IDs. A slide of this
    /// presentation keeps its layout; one of another presentation is imported (<see cref="Importer.ImportSlides"/>, FR-DOM-281).
    /// </summary>
    /// <param name="index">The position of the copy.</param>
    /// <param name="source">The slide.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The copy.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than <see cref="ModelCollection{T}.Count"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> is in no presentation, or the options name something of another presentation.</exception>
    /// <exception cref="ResourceLimitExceededException">The presentation has as many slides as the limit allows.</exception>
    public Slide InsertClone(int index, Slide source, CloneOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Count);
        if (!ReferenceEquals(source.HomePresentation, _presentation))
        {
            return _presentation.Importer.ImportSlides(source.HomePresentation, [source], index, options).Slides[0];
        }

        _ = RequireIndex(source, nameof(source));
        options ??= CloneOptions.Default;
        LayoutResolver.ThrowIfInvalid(_presentation, options);
        ThrowIfNoRoom(1);
        PresentationVersion stamp = _presentation.VersionStamp;
        using var mutation = MutationScope.Begin(stamp);
        Slide? copy = null;
        stamp.BeginBatch();
        try
        {
            // The copy is made whole and detached, so that a refusal leaves the slides as they were.
            Slide created = SlideCloner.CreateEmpty(_presentation, source.Layout);
            SlideCloner.Fill(source, created, options, importer: null);
            AttachAt(index, created);
            copy = created;
            if (options.IncludeComments)
            {
                new ReferenceRemapper(_presentation).CopyComments(source, copy);
            }

            SlideCloner.Place([copy], index, options);
        }
        finally
        {
            stamp.EndBatch(ChangeKind.Insert, _presentation, copy, index, null);
        }

        return copy;
    }

    /// <summary>Checks the limit on the number of slides.</summary>
    /// <param name="count">The number of slides to add.</param>
    /// <exception cref="ResourceLimitExceededException">There is no room for them.</exception>
    internal void ThrowIfNoRoom(int count)
    {
        if (Count + (long)count > Limits.MaxSlides)
        {
            (_presentation.EditDiagnostics ?? new DiagnosticsReporter(DiagnosticsSinks.Null)).ThrowLimitExceeded(LimitIds.MaxSlides, Limits.MaxSlides, Count + (long)count);
        }
    }

    /// <summary>
    /// Removes a slide with its notes and comments (FR-DOM-024). It leaves its section, which stays even when it is empty, every custom show and the outline; links that jump to it
    /// lose their action, reported as <c>PS0703</c>. The IDs of the other slides do not change.
    /// </summary>
    /// <param name="slide">The slide.</param>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The slide is not one of the slides of the presentation.</exception>
    public void Remove(Slide slide)
    {
        _ = RemoveWithCascade(RequireIndex(slide, nameof(slide)));
    }

    /// <summary>Removes the slide at a position; see <see cref="Remove"/>.</summary>
    /// <param name="index">The position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not the position of a slide.</exception>
    public void RemoveAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        _ = RemoveWithCascade(index);
    }

    /// <summary>
    /// Moves a slide so that it ends at a position (FR-DOM-025). It joins the section of the slide that is then before it, or the first section at position 0. Moving a slide to its own
    /// position changes nothing.
    /// </summary>
    /// <param name="slide">The slide.</param>
    /// <param name="newIndex">The position after the move.</param>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The slide is not one of the slides of the presentation.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="newIndex"/> is not the position of a slide.</exception>
    public void Move(Slide slide, int newIndex)
    {
        int index = RequireIndex(slide, nameof(slide));
        ArgumentOutOfRangeException.ThrowIfNegative(newIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(newIndex, Count);
        MoveGroup([index], newIndex);
    }

    /// <summary>
    /// Moves slides so that they follow each other from a position on, in the order they have in the presentation, whatever their order in the list (FR-DOM-025). They join the section of
    /// the slide that is then before them, or the first section at position 0. An empty list, and slides that are already there, change nothing.
    /// </summary>
    /// <param name="slides">The slides, each once.</param>
    /// <param name="newIndex">The position of the first of them after the move, 0 to the number of slides that are not moved.</param>
    /// <exception cref="ArgumentNullException"><paramref name="slides"/> or one of the slides is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A slide is listed twice or is not one of the slides of the presentation.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="newIndex"/> is not a position from 0 to the number of slides that are not moved.</exception>
    public void Move(IReadOnlyList<Slide> slides, int newIndex)
    {
        ArgumentNullException.ThrowIfNull(slides);
        int[] positions = PositionsOf(slides, nameof(slides));
        ArgumentOutOfRangeException.ThrowIfNegative(newIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(newIndex, Count - positions.Length);
        MoveGroup(positions, newIndex);
    }

    /// <summary>Removes a slide with the cascade of spec 07 section 6.6 as one change.</summary>
    /// <param name="index">The position of the slide.</param>
    /// <returns>The links that jumped to the slide and now have no action.</returns>
    internal IReadOnlyList<HyperlinkUse> RemoveWithCascade(int index)
    {
        Slide slide = this[index];
        PresentationVersion stamp = _presentation.VersionStamp;
        using var mutation = MutationScope.Begin(stamp);
        stamp.BeginBatch();
        try
        {
            _reportsResetLinks = true;
            _ = DetachAt(index);
            return _resetLinks;
        }
        finally
        {
            _reportsResetLinks = false;
            _resetLinks = [];
            stamp.EndBatch(ChangeKind.Remove, _presentation, slide, index, null);
        }
    }

    /// <summary>Returns the positions of slides in slide order, found in one pass.</summary>
    /// <param name="slides">The slides.</param>
    /// <param name="parameterName">The name of the argument that lists them.</param>
    /// <returns>The positions, ascending.</returns>
    /// <exception cref="ArgumentNullException">One of the slides is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A slide is listed twice or is not one of the slides of the presentation.</exception>
    internal int[] PositionsOf(IReadOnlyList<Slide> slides, string parameterName)
    {
        var requested = new HashSet<Slide>(slides.Count, ReferenceEqualityComparer.Instance);
        for (int i = 0; i < slides.Count; i++)
        {
            Slide slide = slides[i] ?? throw new ArgumentNullException(parameterName, "The list holds a null slide at position " + i + ".");
            if (!requested.Add(slide))
            {
                throw new ArgumentException("The list holds the same slide twice (position " + i + ").", parameterName);
            }
        }

        int[] positions = new int[requested.Count];
        int found = 0;
        for (int i = 0; i < Count && found < positions.Length; i++)
        {
            if (requested.Contains(this[i]))
            {
                positions[found++] = i;
            }
        }

        return found == positions.Length
            ? positions
            : throw new ArgumentException("A slide is not one of the slides of this presentation.", parameterName);
    }

    /// <summary>Moves slides together, without a look at the sections when the caller suspended their index.</summary>
    /// <param name="positions">The positions of the slides, ascending.</param>
    /// <param name="blockStart">The position of the first of them after the move.</param>
    internal void MoveBlock(ReadOnlySpan<int> positions, int blockStart)
    {
        // The slide that the block goes in front of (it is not moved), as a position in the current order; at the end when the block goes last.
        int pivot = BeforeMove(positions, blockStart);
        int beforePivot = 0;
        while (beforePivot < positions.Length && positions[beforePivot] < pivot)
        {
            beforePivot++;
        }

        // Slides behind the pivot move in front of it, first to last, each to just after the one before; then the slides in front of
        // it move up to just before them, last to first. A slide always moves over slides that are not moved.
        for (int j = 0; j < positions.Length - beforePivot; j++)
        {
            _ = MoveItem(positions[beforePivot + j], pivot + j);
        }

        for (int j = beforePivot - 1; j >= 0; j--)
        {
            _ = MoveItem(positions[j], pivot - beforePivot + j);
        }
    }

    /// <inheritdoc/>
    private protected override void OnAttaching(Slide item)
    {
        item.ThrowIfFromAnotherPresentation(_presentation);
        _presentation.PageIndex.ThrowIfCannotAdd(item);
    }

    /// <inheritdoc/>
    private protected override void OnAttached(Slide item)
    {
        _presentation.PageIndex.Add(item);
        item.Positions = this;
        DependentsIndex.Add(item, item.Layout);
    }

    /// <inheritdoc/>
    private protected override void OnDetached(Slide item)
    {
        _presentation.PageIndex.Remove(item);
        item.Positions = null;
        DependentsIndex.Remove(item);
        if (IsUndoing)
        {
            // The journal itself writes back what referred to the slide. The slides of an import refer to each other before they are added.
            return;
        }

        IReadOnlyList<HyperlinkUse> reset = SlideRemovalCascade.Run(_presentation, item);
        if (_reportsResetLinks)
        {
            _resetLinks = reset;
        }
    }

    /// <inheritdoc/>
    private protected override void OnInserted(int index, Slide item)
    {
        // The slide joins the section of the slide before it, or the first section (FR-DOM-148, spec 07 section 6.5). When a journal
        // undoes a change, it writes the journaled run fields back itself.
        if (!IsUndoing)
        {
            _presentation.SectionsOrNull?.Index.OnSlideInserted(index);
        }
    }

    /// <inheritdoc/>
    private protected override void OnRemoving(int index, Slide item)
    {
        // The slide leaves its section; an emptied section stays (spec 07 section 6.6).
        if (!IsUndoing)
        {
            _presentation.SectionsOrNull?.Index.OnSlideRemoving(index);
        }
    }

    /// <inheritdoc/>
    private protected override void OnMoved(int fromIndex, int toIndex, Slide item)
    {
        // The slide leaves its section and joins the section of its new predecessor (spec 07 section 6.5, FR-DOM-025).
        if (!IsUndoing)
        {
            _presentation.SectionsOrNull?.Index.OnSlideMoved(fromIndex, toIndex);
        }
    }

    // The current position of the slide that is at `position` among the slides that are not moved.
    private static int BeforeMove(ReadOnlySpan<int> moved, int position)
    {
        foreach (int p in moved)
        {
            if (p > position)
            {
                break;
            }

            position++;
        }

        return position;
    }

    // Moves the slides as one change; the slides at `positions` are ascending.
    private void MoveGroup(int[] positions, int blockStart)
    {
        int moved = positions.Length;
        if (moved == 0 || (positions[0] == blockStart && positions[^1] - positions[0] == moved - 1))
        {
            return;
        }

        PresentationVersion stamp = _presentation.VersionStamp;
        using var mutation = MutationScope.Begin(stamp);
        stamp.BeginBatch();
        try
        {
            if (_presentation.SectionsOrNull is { Count: > 0 } sections)
            {
                SectionIndex index = sections.Index;
                int[] counts = new int[sections.Count];
                for (int i = 0; i < counts.Length; i++)
                {
                    counts[i] = sections[i].Count;
                }

                foreach (int position in positions)
                {
                    counts[index.FindSectionIndex(position)]--;
                }

                counts[blockStart == 0 ? 0 : index.FindSectionIndex(BeforeMove(positions, blockStart - 1))] += moved;
                using SectionIndex.Suspension suspension = index.Suspend();
                index.SetCounts(counts);
                MoveBlock(positions, blockStart);
            }
            else
            {
                MoveBlock(positions, blockStart);
            }
        }
        finally
        {
            stamp.EndBatch(_presentation, changed: false);
        }
    }

    private int RequireIndex(Slide slide, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(slide, parameterName);
        int index = IndexOf(slide);
        return index >= 0 ? index : throw new ArgumentException("The slide is not one of the slides of this presentation.", parameterName);
    }
}
