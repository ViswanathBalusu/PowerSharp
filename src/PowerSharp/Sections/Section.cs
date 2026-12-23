// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;

namespace PowerSharp;

/// <summary>
/// A named, contiguous run of slides (<c>p14:section</c>, spec 07 section 3.4, FR-DOM-140). The sections of a presentation
/// partition its slide sequence: every slide is in exactly one section, in slide order (INV-DOM-5); a section can be empty.
/// </summary>
/// <remarks>
/// <para>
/// A section does not hold its slides. It holds the position of its first slide and the number of slides in its run, and the
/// presentation's slide order supplies the slides, so <see cref="Slides"/> is a live view and reordering slides needs no
/// bookkeeping of the section's own list (spec 07 section 6.5). The section index (<c>SectionIndex</c>) keeps the runs of all
/// sections consistent.
/// </para>
/// <para>
/// <see cref="Id"/> is a deterministic GUID from the ID seed of the presentation (spec 07 section 6.10, FR-DOM-150) unless the
/// section was read from a file, which keeps its own. <see cref="RefNumber"/> is the number of a <c>section:&lt;n&gt;</c>
/// reference (spec 07 section 12.2, FR-DOM-174): it is allocated in document order when the file is loaded and then one greater
/// than the largest number used so far, and it is never reused within the life of the presentation. Names may be empty and need
/// not be unique (FR-DOM-150).
/// </para>
/// <para>
/// Sections are created by the section collection of a presentation; <c>Add</c>, <c>AddEmpty</c> and <c>Append</c> follow with
/// T07.03.02. A section that was removed from the presentation is detached: it has no slides.
/// </para>
/// </remarks>
public sealed class Section : ModelNode
{
    private readonly SectionSlideList _slides;
    private string _name;

    // The run of the section: the index of its first slide in the presentation's slides and the number of slides. Both are
    // maintained by the section index in step with the slide order; they are instance fields so that an open transaction can
    // write the old values back (FR-AIX-140).
    private int _start;
    private int _count;

    /// <summary>Initializes a detached, empty section.</summary>
    /// <param name="presentation">The presentation the section is created for.</param>
    /// <param name="id">The section GUID.</param>
    /// <param name="refNumber">The number of the <c>section:&lt;n&gt;</c> reference.</param>
    /// <param name="name">The name.</param>
    internal Section(Presentation presentation, Guid id, int refNumber, string name)
    {
        HomePresentation = presentation;
        Id = id;
        RefNumber = refNumber;
        _name = name;
        _slides = new SectionSlideList(this);
    }

    /// <summary>Gets the ID of the section (<c>p14:section@id</c>): unique in the presentation and never reused.</summary>
    public Guid Id { get; }

    /// <summary>
    /// Gets the number a <c>section:&lt;n&gt;</c> reference uses (FR-DOM-174). Numbers start at 1, are allocated in document order
    /// at load and then incrementally, and are never reused in the presentation, also after the section was removed.
    /// </summary>
    public int RefNumber { get; }

    /// <summary>
    /// Gets or sets the name of the section (<c>p14:section@name</c>). It may be empty and need not be unique (FR-DOM-150).
    /// </summary>
    /// <exception cref="ArgumentNullException">The new value is <see langword="null"/>. Nothing changes.</exception>
    public string Name
    {
        get => _name;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (string.Equals(_name, value, StringComparison.Ordinal))
            {
                return;
            }

            ModelProperty.WillSet(this, ref _name);
            _name = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets the slides of the section in slide order: a live view of its run. It is empty for an empty section and for a section
    /// that is not attached to a presentation. Reading an element takes constant time.
    /// </summary>
    public IReadOnlyList<Slide> Slides => _slides;

    /// <summary>
    /// Gets the first slide of the section, or <see langword="null"/> when the section is empty or not attached to a presentation.
    /// Takes constant time.
    /// </summary>
    public Slide? FirstSlide
    {
        get
        {
            SectionSlideList slides = _slides;
            return slides.Count == 0 ? null : slides[0];
        }
    }

    /// <summary>Gets the presentation the section was created for; the section can only be attached to it.</summary>
    internal Presentation HomePresentation { get; }

    /// <summary>Gets the index of the first slide of the section in the presentation's slides; meaningful while the section is attached.</summary>
    internal int Start => _start;

    /// <summary>Gets the number of slides in the run of the section; meaningful while the section is attached.</summary>
    internal int Count => _count;

    /// <summary>Gets or sets a value indicating whether a zoom to this section was ever made; see <see cref="Slide.MayBeTarget"/>.</summary>
    internal bool MayBeTarget { get; set; }

    /// <inheritdoc/>
    internal override string DiagnosticName => "section " + RefNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Stores the run of the section. The change is reported to an open transaction so that it can be undone, and is not recorded
    /// as a mutation of its own: it is part of the slide or section operation that caused it, which records itself.
    /// </summary>
    /// <param name="start">The index of the first slide of the run.</param>
    /// <param name="count">The number of slides in the run.</param>
    internal void SetRun(int start, int count)
    {
        if (_start != start)
        {
            ModelJournal.UnversionedFieldChanging(this, ref _start);
            _start = start;
        }

        if (_count != count)
        {
            ModelJournal.UnversionedFieldChanging(this, ref _count);
            _count = count;
        }
    }

    /// <summary>Sets the number of slides as a change of its own, for a border that moves while every slide stays where it is.</summary>
    /// <param name="count">The number of slides.</param>
    internal void MoveBorder(int count)
    {
        if (_count == count)
        {
            return;
        }

        ModelProperty.WillSet(this, ref _count);
        _count = count;
        OnChanged(ChangeKind.Property);
    }

    /// <summary>The live list of the slides of one section.</summary>
    private sealed class SectionSlideList : IReadOnlyList<Slide>
    {
        private readonly Section _section;

        internal SectionSlideList(Section section)
        {
            _section = section;
        }

        public int Count
        {
            get
            {
                // The run is clamped to the slides that exist, so that a reader that runs while an operation is half done sees a
                // shorter list, never a missing slide.
                Presentation? presentation = _section.Presentation;
                if (presentation is null)
                {
                    return 0;
                }

                int available = presentation.Slides.Count - _section._start;
                return Math.Clamp(_section._count, 0, Math.Max(available, 0));
            }
        }

        public Slide this[int index]
        {
            get
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
                return _section.Presentation!.Slides[_section._start + index];
            }
        }

        public IEnumerator<Slide> GetEnumerator()
        {
            int count = Count;
            for (int i = 0; i < count; i++)
            {
                yield return this[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}
