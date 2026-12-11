// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The slides of a presentation in show order (<c>p:sldIdLst</c>, spec 07 sections 3.4 and 4.2, IR-DOM-002). The
/// presentation owns every slide in it: a slide's <see cref="ModelNode.Parent"/> is <see langword="null"/> and its
/// <see cref="ModelNode.Presentation"/> is the presentation.
/// </summary>
/// <remarks>
/// <para>
/// The collection is never <see langword="null"/>; a presentation without slides has an empty one. Adding, inserting,
/// cloning, removing and moving slides are added by T07.09.01, T07.09.02 and the cloning tasks of E07; the format readers
/// attach the slides they read through the collection, which keeps the presentation's ID index (<see cref="FindById"/>) and
/// <see cref="Slide.Index"/> current.
/// </para>
/// </remarks>
public sealed class SlideCollection : ModelCollection<Slide>, ISlidePositions
{
    // The schema default of p:presentation@firstSlideNum; T07.01.04 replaces it with Presentation.FirstSlideNumber.
    private const int DefaultFirstSlideNumber = 1;

    private readonly Presentation _presentation;

    /// <summary>Initializes the empty slide collection of <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation that owns the slides.</param>
    internal SlideCollection(Presentation presentation)
        : base(presentation)
    {
        _presentation = presentation;
    }

    /// <inheritdoc/>
    int ISlidePositions.FirstSlideNumber => DefaultFirstSlideNumber;

    /// <summary>Returns the slide with the file ID <paramref name="id"/> (<c>p:sldId@id</c>, FR-DOM-004).</summary>
    /// <param name="id">The slide ID.</param>
    /// <returns>The slide, or <see langword="null"/> when no slide of the presentation has the ID.</returns>
    public Slide? FindById(uint id)
    {
        return _presentation.PageIndex.Find(id) as Slide;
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
    }

    /// <inheritdoc/>
    private protected override void OnDetached(Slide item)
    {
        _presentation.PageIndex.Remove(item);
        item.Positions = null;
    }
}
