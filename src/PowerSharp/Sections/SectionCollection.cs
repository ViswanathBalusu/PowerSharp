// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>
/// The sections of a presentation in slide order (spec 07 section 3.4, FR-DOM-140, FR-DOM-141). The sections partition the slide
/// sequence into contiguous runs; a presentation either has no sections or has sections that cover every slide exactly once
/// (INV-DOM-5). The presentation owns the sections: a section's <see cref="ModelNode.Parent"/> is <see langword="null"/> and its
/// <see cref="ModelNode.Presentation"/> is the presentation.
/// </summary>
/// <remarks>
/// <para>
/// The collection is never <see langword="null"/>; a presentation without sections has an empty one. It is a list of the sections
/// in slide order; <c>IndexOf</c> gives the position of a section. The runs behind the sections, and the lookup from a slide to
/// its section, are kept by the section index (<c>SectionIndex</c>). <c>Add</c>, <c>AddEmpty</c>, <c>Append</c>, <c>Remove</c>,
/// <c>Move</c>, <c>MoveSlides</c> and <c>Clear</c> are T07.03.02; the maintenance of the runs when slides change is T07.03.03; the
/// format readers create the sections they read through <see cref="CreateSection(string)"/> and the collection's internal attach
/// methods.
/// </para>
/// <para>
/// New sections get a deterministic GUID from the ID seed of the presentation (FR-DOM-150) and the next ref number (FR-DOM-174).
/// Both counters only increase: an ID or number that was handed out is not handed out again, also when the section was removed or a
/// transaction that created it was rolled back.
/// </para>
/// </remarks>
public sealed class SectionCollection : ModelCollection<Section>
{
    private readonly Presentation _presentation;
    private readonly SectionIndex _index;
    private int _lastRefNumber;

    /// <summary>Initializes the empty section collection of <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation that owns the sections.</param>
    internal SectionCollection(Presentation presentation)
        : base(presentation)
    {
        _presentation = presentation;
        _index = new SectionIndex(this, presentation);
    }

    /// <summary>Gets the index of the runs of the sections.</summary>
    internal SectionIndex Index => _index;

    /// <summary>
    /// Creates a detached, empty section with a new deterministic ID and the next ref number (FR-DOM-150, FR-DOM-174). The section
    /// joins the presentation when it is attached.
    /// </summary>
    /// <param name="name">The name; it may be empty and need not be unique.</param>
    /// <returns>The new section.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">All 2,147,483,647 ref numbers are used.</exception>
    internal Section CreateSection(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        int refNumber = AllocateRefNumber();
        return new Section(_presentation, _presentation.Ids.NewSectionId(), refNumber, name);
    }

    /// <summary>
    /// Creates a detached, empty section for a section read from a file: it keeps <paramref name="id"/> when that GUID is usable
    /// (not empty and not used by another section of the presentation), else it gets a new deterministic one, and it takes the next
    /// ref number, so that sections read in document order are numbered in document order (FR-DOM-174).
    /// </summary>
    /// <param name="id">The GUID of <c>p14:section@id</c>.</param>
    /// <param name="name">The name.</param>
    /// <param name="idKept"><see langword="true"/> when the section has <paramref name="id"/>; <see langword="false"/> when it was replaced.</param>
    /// <returns>The new section.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">All 2,147,483,647 ref numbers are used.</exception>
    internal Section CreateSection(Guid id, string name, out bool idKept)
    {
        ArgumentNullException.ThrowIfNull(name);
        int refNumber = AllocateRefNumber();
        idKept = id != Guid.Empty && _presentation.Ids.TryReserveGuid(id);
        return new Section(_presentation, idKept ? id : _presentation.Ids.NewSectionId(), refNumber, name);
    }

    /// <inheritdoc/>
    private protected override void OnAttaching(Section item)
    {
        if (!ReferenceEquals(item.HomePresentation, _presentation))
        {
            throw new InvalidOperationException(
                "Cannot attach " + item.DiagnosticName + ": it was created for another presentation. A section belongs to the presentation it was created for.");
        }
    }

    /// <inheritdoc/>
    private protected override void OnAttached(Section item)
    {
        _index.Recompute(0);
    }

    /// <inheritdoc/>
    private protected override void OnDetached(Section item)
    {
        // The detached section keeps its run, so that putting it back (an undo) restores the partition the caller had.
        _index.Recompute(0);
    }

    private int AllocateRefNumber()
    {
        if (_lastRefNumber == int.MaxValue)
        {
            throw new InvalidOperationException("The presentation has used every section ref number.");
        }

        return ++_lastRefNumber;
    }
}
