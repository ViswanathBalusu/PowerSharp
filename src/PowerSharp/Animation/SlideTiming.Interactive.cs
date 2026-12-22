// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Media;
using PowerSharp.Shapes;

namespace PowerSharp.Animation;

// The effects that shapes and bookmarks start (T20.11.06, FR-ANI-152, FR-ANI-264).
public sealed partial class SlideTiming
{
    /// <summary>Gets the sequences of effects that a click on a shape or a bookmark starts.</summary>
    public IReadOnlyList<InteractiveSequence> InteractiveSequences =>
        [.. (RootOrNull?.ChildrenOrNull ?? Enumerable.Empty<TimeNode>()).OfType<SequenceTimeNode>().Where(static node => node.Timing.NodeType == TimeNodeType.InteractiveSequence).Select(node => new InteractiveSequence(this, node))];

    /// <summary>Gets the sequence that a click on a shape starts, and adds it when there is none.</summary>
    /// <param name="trigger">The shape to click.</param>
    /// <returns>The sequence.</returns>
    /// <exception cref="ArgumentException">The shape is not on the page.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public InteractiveSequence AddInteractiveSequence(Shape trigger)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        return AddInteractiveSequence(CanonicalNodes.ClickOn(IdOnPage(trigger)));
    }

    /// <summary>Gets the sequence that a bookmark of a sound or a video starts, and adds it when there is none.</summary>
    /// <param name="media">The sound or the video.</param>
    /// <param name="bookmark">The bookmark.</param>
    /// <returns>The sequence.</returns>
    /// <exception cref="ArgumentException">The frame is not on the page, or does not have the bookmark.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public InteractiveSequence AddBookmarkSequence(MediaFrame media, MediaBookmark bookmark)
    {
        ArgumentNullException.ThrowIfNull(media);
        ArgumentNullException.ThrowIfNull(bookmark);
        uint id = IdOnPage(media);
        if (!media.Bookmarks.Contains(bookmark))
        {
            throw new ArgumentException("The frame has no bookmark " + bookmark.Name + ".", nameof(bookmark));
        }

        return AddInteractiveSequence(new TimeCondition(TriggerEvent.OnMediaBookmark, TimeValue.Zero, ElementReference.ForShape(id, bookmark.Name)));
    }

    /// <summary>Removes a sequence with its effects.</summary>
    /// <param name="sequence">The sequence.</param>
    /// <exception cref="ArgumentException">The timing does not have the sequence.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public void RemoveInteractiveSequence(InteractiveSequence sequence)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        if (!ReferenceEquals(sequence.Node.FindTiming(), this))
        {
            throw new ArgumentException("The timing does not have the sequence.", nameof(sequence));
        }

        ThrowIfNotCanonical();
        using var batch = ChangeBatch.Begin(this);
        sequence.Clear();
        EffectNodes.Detach(sequence.Node);
    }

    // The ID of a shape that has to be on the page of the timing.
    internal uint IdOnPage(Shape shape)
    {
        return shape.HasId && ReferenceEquals(shape.FindAncestor<SlideBase>(), FindAncestor<SlideBase>())
            ? shape.Id
            : throw new ArgumentException("The shape is not on the page of the timing.", nameof(shape));
    }

    private InteractiveSequence AddInteractiveSequence(TimeCondition trigger)
    {
        ThrowIfNotCanonical();
        using var batch = ChangeBatch.Begin(this);
        return new InteractiveSequence(this, CanonicalNodes.InteractiveSequence(this, trigger));
    }
}
