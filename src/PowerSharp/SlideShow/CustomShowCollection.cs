// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;

namespace PowerSharp;

/// <summary>
/// The custom shows of a presentation in file order (<c>p:custShowLst</c>, spec 07 section 3.4 and 4.14, FR-DOM-262,
/// FR-DOM-263, SR-DOM-007). The presentation owns every show: a show's <see cref="ModelNode.Parent"/> is <see langword="null"/>
/// and its <see cref="ModelNode.Presentation"/> is the presentation.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Add"/> assigns the ID of the new show: one greater than the largest show ID ever used in the presentation, so the
/// first show has ID 0 and an ID is never reused, also after its show was removed. Names are unique, compared ordinally and
/// ignoring case; <see cref="Add"/> and <see cref="CustomShow.Name"/> refuse a name that is in use.
/// </para>
/// <para>
/// <see cref="Remove"/> resets what refers to the show (FR-DOM-263): a slide show range that runs it becomes
/// <see cref="SlideShowRange.All"/>, and the hyperlinks that start it become <see cref="Hyperlink.None"/>. When anything was
/// reset, the removal reports <c>PS0706</c> once to the editing diagnostics of the presentation.
/// </para>
/// </remarks>
public sealed class CustomShowCollection : ModelCollection<CustomShow>
{
    private readonly Presentation _presentation;
    private readonly IdAllocator _ids = new("CustomShowIds", 0, uint.MaxValue);
    private List<Func<CustomShow, int>>? _referrers;

    /// <summary>Initializes the empty custom show collection of <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation that owns the shows.</param>
    internal CustomShowCollection(Presentation presentation)
        : base(presentation)
    {
        _presentation = presentation;
        AddReferrer(removed => HyperlinkTargetTracker.OnCustomShowRemoved(presentation, removed));
    }

    private IAllocatorJournal? Journal => ModelJournal.FindAllocators(_presentation);

    /// <summary>
    /// Creates a custom show with the next ID and appends it (FR-DOM-262).
    /// </summary>
    /// <param name="name">The name, not empty and not used by another show, compared ordinally and ignoring case.</param>
    /// <param name="slides">The slides in show order; may repeat slides or be empty. The list is copied.</param>
    /// <returns>The new show.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="slides"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is empty or used by another show, or <paramref name="slides"/> contains <see langword="null"/> or a
    /// slide that is not a slide of this presentation. Nothing changes.
    /// </exception>
    public CustomShow Add(string name, IReadOnlyList<Slide> slides)
    {
        ThrowIfInvalidName(name, nameof(name));
        ThrowIfNameInUse(name, null, nameof(name));
        Slide[] checkedSlides = CustomShow.CopyChecked(slides, _presentation);
        return Attach(name, _ids.Allocate(Journal), checkedSlides);
    }

    /// <summary>Returns the show with the file ID <paramref name="id"/> (<c>p:custShow@id</c>).</summary>
    /// <param name="id">The ID.</param>
    /// <returns>The show, or <see langword="null"/> when no show of the presentation has the ID.</returns>
    public CustomShow? FindById(uint id)
    {
        foreach (CustomShow show in this)
        {
            if (show.Id == id)
            {
                return show;
            }
        }

        return null;
    }

    /// <summary>Returns the show named <paramref name="name"/>, compared ordinally and ignoring case.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The show, or <see langword="null"/> when no show has the name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public CustomShow? FindByName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (CustomShow show in this)
        {
            if (string.Equals(show.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return show;
            }
        }

        return null;
    }

    /// <summary>
    /// Removes <paramref name="show"/> and resets what refers to it (FR-DOM-263): a slide show range that runs it becomes
    /// <see cref="SlideShowRange.All"/> and the hyperlinks that start it become <see cref="Hyperlink.None"/>, with <c>PS0706</c>.
    /// The ID of the show is not reused.
    /// </summary>
    /// <param name="show">The show to remove.</param>
    /// <returns><see langword="true"/> when the show was removed; <see langword="false"/> when it is not in this collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="show"/> is <see langword="null"/>.</exception>
    public bool Remove(CustomShow show)
    {
        ArgumentNullException.ThrowIfNull(show);
        return DetachItem(show);
    }

    /// <summary>Removes every show, resetting what refers to each as <see cref="Remove"/> does. Clearing an empty collection changes nothing.</summary>
    public void Clear()
    {
        DetachAll();
    }

    /// <summary>
    /// Appends a show read from a file with the ID it carries, which is reserved and kept (SR-DOM-007). The format readers call
    /// it, after they dropped the references to missing slides with <c>PS0706</c>.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="id">The <c>p:custShow@id</c>, or <see langword="null"/> to allocate the next ID.</param>
    /// <param name="slides">The slides in show order; each must be a slide of the presentation.</param>
    /// <returns>The new show.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="slides"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is empty or used, <paramref name="id"/> is used, or <paramref name="slides"/> has a null or foreign
    /// slide. Nothing is reserved; readers test <see cref="IsIdUsed"/> and <see cref="IsNameInUse"/> first and repair.
    /// </exception>
    internal CustomShow AddLoaded(string name, uint? id, IReadOnlyList<Slide> slides)
    {
        ThrowIfInvalidName(name, nameof(name));
        ThrowIfNameInUse(name, null, nameof(name));
        if (id is { } used && _ids.IsUsed(used))
        {
            throw new ArgumentException("The custom show ID " + used.ToString(CultureInfo.InvariantCulture) + " is already used.", nameof(id));
        }

        Slide[] checkedSlides = CustomShow.CopyChecked(slides, _presentation);
        uint resolved;
        if (id is { } given)
        {
            _ids.TryReserve(given, Journal);
            resolved = given;
        }
        else
        {
            resolved = _ids.Allocate(Journal);
        }

        return Attach(name, resolved, checkedSlides);
    }

    /// <summary>Returns whether a show ID was reserved or allocated, also for a show that was removed.</summary>
    /// <param name="id">The ID.</param>
    /// <returns><see langword="true"/> when the ID is used and will not be allocated again.</returns>
    internal bool IsIdUsed(uint id)
    {
        return _ids.IsUsed(id);
    }

    /// <summary>Returns whether a show has the name, compared ordinally and ignoring case.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when a show of this collection has the name.</returns>
    internal bool IsNameInUse(string name)
    {
        return FindByName(name) is not null;
    }

    /// <summary>
    /// Registers what refers to custom shows from outside this collection, such as the hyperlink index of the presentation
    /// (T07.07.04). When a show is removed, <paramref name="resetReferences"/> runs with it after the slide show range was
    /// reset; it resets the references it owns and returns how many it reset.
    /// </summary>
    /// <param name="resetReferences">The reset; it must not throw.</param>
    /// <exception cref="ArgumentNullException"><paramref name="resetReferences"/> is <see langword="null"/>.</exception>
    internal void AddReferrer(Func<CustomShow, int> resetReferences)
    {
        ArgumentNullException.ThrowIfNull(resetReferences);
        (_referrers ??= []).Add(resetReferences);
    }

    /// <summary>
    /// Removes every occurrence of <paramref name="slide"/> from every show (spec 07 section 6.6). The slide collection calls it,
    /// through the presentation, for every slide it removes.
    /// </summary>
    /// <param name="slide">The removed slide, now detached.</param>
    internal void OnSlideRemoved(Slide slide)
    {
        foreach (CustomShow show in this)
        {
            show.RemoveSlide(slide);
        }
    }

    /// <summary>Checks that a name can name a show: not <see langword="null"/> and not empty.</summary>
    /// <param name="name">The name.</param>
    /// <param name="paramName">The parameter that holds it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty.</exception>
    internal static void ThrowIfInvalidName(string name, string paramName)
    {
        ArgumentNullException.ThrowIfNull(name, paramName);
        if (name.Length == 0)
        {
            throw new ArgumentException("A custom show needs a name; the name is empty.", paramName);
        }
    }

    /// <summary>Checks that no show other than <paramref name="except"/> has <paramref name="name"/>, compared ordinally and ignoring case.</summary>
    /// <param name="name">The name.</param>
    /// <param name="except">The show that is renamed, or <see langword="null"/> for a new show.</param>
    /// <param name="paramName">The parameter that holds the name.</param>
    /// <exception cref="ArgumentException">Another show has the name.</exception>
    internal void ThrowIfNameInUse(string name, CustomShow? except, string paramName)
    {
        foreach (CustomShow show in this)
        {
            if (!ReferenceEquals(show, except) && string.Equals(show.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    "The custom show name '" + name + "' is already used by the " + show.DiagnosticName
                    + "; names are compared ignoring case (FR-DOM-262). Choose another name.",
                    paramName);
            }
        }
    }

    /// <inheritdoc/>
    private protected override void OnDetached(CustomShow item)
    {
        int resets = 0;
        if (_presentation.ExistingSlideShow is { } settings && ReferenceEquals(settings.Range.Show, item))
        {
            settings.Range = SlideShowRange.All;
            resets++;
        }

        if (_referrers is not null)
        {
            foreach (Func<CustomShow, int> reset in _referrers)
            {
                resets += reset(item);
            }
        }

        if (resets > 0 && _presentation.EditDiagnostics is { } reporter)
        {
            reporter.Report(
                DiagnosticDescriptors.CustomShowRepaired,
                deduplicationKey: "customShowRemoved:" + item.Id.ToString(CultureInfo.InvariantCulture));
        }
    }

    private CustomShow Attach(string name, uint id, Slide[] slides)
    {
        var show = new CustomShow(name, id);
        show.SetInitialSlides(slides);
        AttachLast(show);
        return show;
    }
}
