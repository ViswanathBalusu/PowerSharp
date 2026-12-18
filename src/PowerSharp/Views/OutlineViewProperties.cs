// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp;

/// <summary>
/// The properties of the outline view (<c>p:outlineViewPr</c>, <c>CT_OutlineViewProperties</c> of ECMA-376 part 1 section
/// 19.2.2, spec 07 section 4.13, FR-DOM-243, SR-DOM-093): the scale and origin of <see cref="CommonViewProperties"/> and the
/// per-slide collapse list.
/// </summary>
/// <remarks>
/// <para>
/// The collapse list holds the slides the view has a record for, in the order of the file, each with its collapsed flag. An
/// entry refers to a slide of the presentation the properties belong to. When a slide is removed from the presentation its
/// entry is removed with it, and that counts as one mutation of the properties (FR-DOM-243, FR-DOM-024).
/// </para>
/// <para>
/// Properties that belong to no presentation yet accept any slide; assigning them to <see cref="ViewProperties.Outline"/>
/// then checks every entry.
/// </para>
/// </remarks>
public sealed class OutlineViewProperties : CommonViewProperties
{
    private readonly List<OutlineSlideEntry> _entries = [];
    private readonly IReadOnlyList<OutlineSlideEntry> _entriesView;

    /// <summary>Initializes properties that declare nothing and have an empty collapse list.</summary>
    public OutlineViewProperties()
    {
        _entriesView = _entries.AsReadOnly();
    }

    /// <summary>Gets the collapse list in file order. A live read-only view; an entry's slide is always a slide of the presentation once the properties are part of one.</summary>
    public IReadOnlyList<OutlineSlideEntry> Entries => _entriesView;

    /// <inheritdoc/>
    internal override string DiagnosticName => "OutlineViewProperties";

    /// <summary>Tells whether the outline view shows the text of a slide collapsed.</summary>
    /// <param name="slide">The slide.</param>
    /// <returns><see langword="true"/> when the list has an entry for the slide and it is collapsed; a slide without an entry is not collapsed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    public bool IsCollapsed(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        int index = IndexOf(slide);
        return index >= 0 && _entries[index].Collapsed;
    }

    /// <summary>
    /// Sets whether the outline view shows the text of a slide collapsed: updates the slide's entry, or appends one when the
    /// slide has none. Setting the value the entry already has changes nothing.
    /// </summary>
    /// <param name="slide">A slide of the presentation.</param>
    /// <param name="collapsed"><see langword="true"/> to collapse the slide's outline text.</param>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The properties are part of a presentation and <paramref name="slide"/> is not one of its slides.</exception>
    public void SetCollapsed(Slide slide, bool collapsed)
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (Presentation is { } presentation && !ReferenceEquals(slide.Presentation, presentation))
        {
            throw new ArgumentException("The slide is not a slide of the presentation that owns the outline view properties.", nameof(slide));
        }

        int index = IndexOf(slide);
        if (index < 0)
        {
            ModelJournal.ListChanging(this, _entries);
            _entries.Add(new OutlineSlideEntry(slide, collapsed));
            OnChanged(ChangeKind.Property);
        }
        else if (_entries[index].Collapsed != collapsed)
        {
            ModelJournal.ListChanging(this, _entries);
            _entries[index] = new OutlineSlideEntry(slide, collapsed);
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>Removes the entry of a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <returns><see langword="true"/> when an entry was removed; <see langword="false"/> when the slide had none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    public bool Remove(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        int index = IndexOf(slide);
        if (index < 0)
        {
            return false;
        }

        ModelJournal.ListChanging(this, _entries);
        _entries.RemoveAt(index);
        OnChanged(ChangeKind.Property);
        return true;
    }

    /// <summary>Removes every entry. Clearing an empty list changes nothing.</summary>
    public void Clear()
    {
        if (_entries.Count == 0)
        {
            return;
        }

        ModelJournal.ListChanging(this, _entries);
        _entries.Clear();
        OnChanged(ChangeKind.Property);
    }

    /// <summary>Checks that every entry refers to a slide of <paramref name="presentation"/>, before the properties become part of it.</summary>
    /// <param name="presentation">The presentation the properties are assigned to.</param>
    /// <exception cref="ArgumentException">An entry refers to a slide that is not a slide of <paramref name="presentation"/>.</exception>
    internal void ThrowIfEntriesNotIn(Presentation presentation)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            if (!ReferenceEquals(_entries[i].Slide.Presentation, presentation))
            {
                throw new ArgumentException("The outline view properties have an entry for a slide that is not a slide of the presentation.");
            }
        }
    }

    private int IndexOf(Slide slide)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            if (ReferenceEquals(_entries[i].Slide, slide))
            {
                return i;
            }
        }

        return -1;
    }
}
