// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;

namespace PowerSharp;

/// <summary>
/// A named, ordered selection of the slides of a presentation that can run as its own slide show (<c>p:custShow</c> of
/// <c>p:custShowLst</c>, ECMA-376 part 1 section 19.2.1.5, spec 07 section 4.14, FR-DOM-262, SR-DOM-007). The presentation
/// owns every custom show through <see cref="Presentation.CustomShows"/>.
/// </summary>
/// <remarks>
/// <para>
/// A show has a file ID that is unique among the shows of the presentation and never changes, a name that is unique among them
/// (compared ordinally, ignoring case), and a list of slides in show order. The list may name a slide more than once and may be
/// empty. It holds slides of the same presentation only; removing a slide from the presentation removes every occurrence of it
/// from every show (spec 07 section 6.6, FR-DOM-024).
/// </para>
/// <para>
/// A show that was removed from its presentation is detached: it keeps its ID, name and slides for reading, but cannot be
/// changed to a state that no presentation could check, so <see cref="SetSlides"/> refuses it. Removing a show resets the slide
/// show range that runs it and the hyperlinks that start it (FR-DOM-263).
/// </para>
/// </remarks>
public sealed class CustomShow : ModelNode
{
    private readonly List<Slide> _slides = [];
    private readonly ReadOnlyCollection<Slide> _slidesView;
    private string _name;

    /// <summary>Initializes a detached custom show. <see cref="CustomShowCollection"/> creates them.</summary>
    /// <param name="name">The name; the collection has checked it.</param>
    /// <param name="id">The file ID; the collection has allocated or reserved it.</param>
    internal CustomShow(string name, uint id)
    {
        _name = name;
        Id = id;
        _slidesView = _slides.AsReadOnly();
    }

    /// <summary>
    /// Gets the ID of the show (<c>p:custShow@id</c>, <c>xsd:unsignedInt</c>): unique among the shows of the presentation, stable
    /// for the life of the show and never given to another show of the presentation. It is the identifier that a hyperlink to
    /// the show stores (<c>ppaction://customshow?id=N</c>).
    /// </summary>
    public uint Id { get; }

    /// <summary>Gets or sets the name of the show (<c>p:custShow@name</c>), which is unique among the shows of the presentation, ordinally and ignoring case.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The value is empty, or another show of the presentation has the name, compared ordinally and ignoring case. Nothing
    /// changes. Changing only the case of the show's own name is allowed.
    /// </exception>
    public string Name
    {
        get => _name;
        set
        {
            CustomShowCollection.ThrowIfInvalidName(value, nameof(value));
            if (Presentation is { } presentation)
            {
                presentation.CustomShows.ThrowIfNameInUse(value, this, nameof(value));
            }

            ModelProperty.Set(this, ref _name, value);
        }
    }

    /// <summary>
    /// Gets the slides of the show in show order, a live read-only view. A slide may occur more than once. Every slide is a slide
    /// of the presentation of the show.
    /// </summary>
    public IReadOnlyList<Slide> Slides => _slidesView;

    /// <inheritdoc/>
    internal override string DiagnosticName => "custom show '" + _name + "' (ID " + Id.ToString(CultureInfo.InvariantCulture) + ")";

    /// <summary>
    /// Replaces the slides of the show. The list may repeat slides and may be empty; it is copied, so changing it later does not
    /// change the show. Setting the list the show already has changes nothing.
    /// </summary>
    /// <param name="slides">The new slides in show order; each must be a slide of the presentation of the show.</param>
    /// <exception cref="ArgumentNullException"><paramref name="slides"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="slides"/> contains <see langword="null"/> or a slide that is not a slide of the presentation. Nothing changes.</exception>
    /// <exception cref="InvalidOperationException">The show was removed from its presentation.</exception>
    public void SetSlides(IReadOnlyList<Slide> slides)
    {
        ArgumentNullException.ThrowIfNull(slides);
        Presentation? presentation = Presentation
            ?? throw new InvalidOperationException("The " + DiagnosticName + " was removed from its presentation and cannot be changed.");
        Slide[] copy = CopyChecked(slides, presentation);
        if (SameSlides(copy))
        {
            return;
        }

        ModelJournal.ListChanging(this, _slides);
        _slides.Clear();
        _slides.AddRange(copy);
        OnChanged(ChangeKind.Property);
    }

    /// <summary>
    /// Copies <paramref name="slides"/> after checking that none is <see langword="null"/> and each is a slide of
    /// <paramref name="presentation"/>.
    /// </summary>
    /// <param name="slides">The list to check.</param>
    /// <param name="presentation">The presentation the slides must belong to.</param>
    /// <returns>The copy.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slides"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An element is <see langword="null"/> or not a slide of <paramref name="presentation"/>.</exception>
    internal static Slide[] CopyChecked(IReadOnlyList<Slide> slides, Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(slides);
        var copy = new Slide[slides.Count];
        for (int i = 0; i < copy.Length; i++)
        {
            Slide? slide = slides[i];
            if (slide is null)
            {
                throw new ArgumentException("The slide list has no slide at position " + i.ToString(CultureInfo.InvariantCulture) + ".", nameof(slides));
            }

            if (!ReferenceEquals(slide.Presentation, presentation))
            {
                throw new ArgumentException(
                    "The slide at position " + i.ToString(CultureInfo.InvariantCulture)
                    + " is not a slide of the presentation of the custom show (FR-DOM-261). Use slides of the same presentation.",
                    nameof(slides));
            }

            copy[i] = slide;
        }

        return copy;
    }

    /// <summary>Sets the slides of a show that is being created, before it is attached; not a mutation.</summary>
    /// <param name="slides">The checked slides.</param>
    internal void SetInitialSlides(Slide[] slides)
    {
        _slides.AddRange(slides);
    }

    /// <summary>
    /// Removes every occurrence of <paramref name="slide"/> from the list, as one mutation of the show. The slide collection
    /// calls it, through the custom shows, for every slide it removes (spec 07 section 6.6).
    /// </summary>
    /// <param name="slide">The removed slide.</param>
    /// <returns><see langword="true"/> when the slide was in the list.</returns>
    internal bool RemoveSlide(Slide slide)
    {
        if (!_slides.Exists(candidate => ReferenceEquals(candidate, slide)))
        {
            return false;
        }

        ModelJournal.ListChanging(this, _slides);
        _ = _slides.RemoveAll(candidate => ReferenceEquals(candidate, slide));

        OnChanged(ChangeKind.Property);
        return true;
    }

    private bool SameSlides(Slide[] other)
    {
        if (other.Length != _slides.Count)
        {
            return false;
        }

        for (int i = 0; i < other.Length; i++)
        {
            if (!ReferenceEquals(other[i], _slides[i]))
            {
                return false;
            }
        }

        return true;
    }
}
