// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Shapes;

namespace PowerSharp.Animation;

/// <summary>Effects that a click on a shape starts, or a bookmark that a sound or a video reaches (FR-ANI-044, FR-ANI-264).</summary>
public sealed class InteractiveSequence : AnimationSequence
{
    private readonly SequenceTimeNode _node;

    internal InteractiveSequence(SlideTiming timing, SequenceTimeNode node)
        : base(timing)
    {
        _node = node;
    }

    /// <inheritdoc/>
    public override SequenceTimeNode Node => _node;

    /// <summary>Gets or sets the shape that starts the effects: the one to click, or the sound or video that has <see cref="TriggerBookmark"/>. A shape that is set is one to click.</summary>
    /// <exception cref="ArgumentException">The shape is not on the page, or there is none.</exception>
    /// <exception cref="InvalidOperationException">Another sequence has the trigger.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public Shape? TriggerShape
    {
        get => CanonicalNodes.TriggerOf(_node) is { Target: ElementReference { ShapeId: { } id } } && Timing.FindAncestor<SlideBase>() is { } page ? page.Shapes.FindById(id) : null;
        set
        {
            Timing.ThrowIfNotCanonical();
            uint id = Timing.IdOnPage(value ?? throw new ArgumentException("An interactive sequence needs a shape that starts it.", nameof(value)));
            TimeCondition trigger = CanonicalNodes.ClickOn(id);
            if (CanonicalNodes.FindInteractiveSequence(Timing, trigger) is { } other)
            {
                if (ReferenceEquals(other, _node))
                {
                    return;
                }

                throw new InvalidOperationException("Another sequence has the shape as its trigger already; move the effects to it.");
            }

            using var batch = ChangeBatch.Begin(Timing);
            Replace(_node.Timing.StartConditions, trigger);
            Replace(_node.NextConditions, trigger);
        }
    }

    /// <summary>Gets the name of the bookmark that starts the effects, or <see langword="null"/> when a click does.</summary>
    public string? TriggerBookmark => CanonicalNodes.TriggerOf(_node) is { Event: TriggerEvent.OnMediaBookmark, Target: ElementReference element } ? element.BookmarkName : null;

    private protected override object Identity => _node;

    internal override SequenceTimeNode GetOrAddNode()
    {
        // A sequence leaves the timing with its last effect.
        if (_node.Parent is null)
        {
            Timing.Root.Children.Add(_node);
        }

        return _node;
    }

    private static void Replace(ConditionList conditions, TimeCondition trigger)
    {
        for (int i = 0; i < conditions.Count; i++)
        {
            if (conditions[i].Event is TriggerEvent.OnClick or TriggerEvent.OnMediaBookmark)
            {
                conditions.Replace(i, trigger);
                return;
            }
        }

        conditions.Add(trigger);
    }
}
