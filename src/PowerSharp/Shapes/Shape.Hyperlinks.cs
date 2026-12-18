// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes;

// The hyperlink slots of a shape (spec 09 section 5.2, T09.01.04, FR-SHP-025, SR-SHP-020): the a:hlinkClick and a:hlinkHover
// children of p:cNvPr, held as chapter 07 Hyperlink values. Reading and writing the elements and their relationships is the
// work of the format tasks (T07.07.05); the lookup of every use in a slide or presentation is T07.07.04.
public abstract partial class Shape
{
    private Hyperlink? _clickAction;
    private Hyperlink? _hoverAction;

    /// <summary>
    /// Gets or sets what happens when the shape is clicked (<c>p:cNvPr/a:hlinkClick</c>, FR-SHP-025), or <see langword="null"/>
    /// when the shape has no click action; assigning <see langword="null"/> clears it. <see cref="Hyperlink.None"/> is a
    /// stored action that does nothing and is distinct from <see langword="null"/>.
    /// </summary>
    /// <remarks>
    /// A <see cref="Hyperlink"/> is an immutable value, so the property holds what was assigned: change a link by assigning
    /// <c>link with { … }</c>. Assigning a value equal to the current one changes nothing. PowerSharp never follows the link
    /// (spec 07 section 8.3).
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The shape belongs to a presentation and the link jumps to a slide or custom show that does not belong to that
    /// presentation (FR-DOM-225). Nothing changes.
    /// </exception>
    public Hyperlink? ClickAction
    {
        get => _clickAction;
        set
        {
            ThrowIfTargetIsForeign(value);
            ModelProperty.Set(this, ref _clickAction, value);
        }
    }

    /// <summary>
    /// Gets or sets what happens when the pointer rests on the shape (<c>p:cNvPr/a:hlinkHover</c>, FR-SHP-025), or
    /// <see langword="null"/> when the shape has no hover action; assigning <see langword="null"/> clears it. The value rules
    /// are those of <see cref="ClickAction"/>.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The shape belongs to a presentation and the link jumps to a slide or custom show that does not belong to that
    /// presentation (FR-DOM-225). Nothing changes.
    /// </exception>
    public Hyperlink? HoverAction
    {
        get => _hoverAction;
        set
        {
            ThrowIfTargetIsForeign(value);
            ModelProperty.Set(this, ref _hoverAction, value);
        }
    }

    /// <summary>
    /// Takes over the click and hover actions of <paramref name="source"/> for a copy of it, as one mutation of this shape. A
    /// link to a slide or custom show is passed through <paramref name="mapTarget"/>, so that the copy points at the copy of
    /// the target, or at the destination presentation's counterpart when the shape is imported; every other link, and every
    /// other property of a mapped link, is kept as it is. Relationships of the file are not copied: a writer creates them from
    /// the link values (T07.07.05).
    /// </summary>
    /// <param name="source">The shape that is copied.</param>
    /// <param name="mapTarget">
    /// Maps a slide or custom-show node of <paramref name="source"/> to the node of the copy, or to <see langword="null"/> when
    /// it has no counterpart, in which case the link becomes <see cref="Hyperlink.None"/> (FR-DOM-225). <see langword="null"/>
    /// keeps every target.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="mapTarget"/> returned a node that is not a slide for a link to a slide.</exception>
    /// <exception cref="ArgumentException">A mapped target does not belong to the presentation of this shape. Nothing changes.</exception>
    internal void CopyHyperlinksFrom(Shape source, Func<ModelNode, ModelNode?>? mapTarget = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        Hyperlink? click = RemapTarget(source._clickAction, mapTarget);
        Hyperlink? hover = RemapTarget(source._hoverAction, mapTarget);
        ThrowIfTargetIsForeign(click);
        ThrowIfTargetIsForeign(hover);

        bool changed = !Equals(_clickAction, click) || !Equals(_hoverAction, hover);
        if (changed)
        {
            ModelProperty.WillSet(this, ref _clickAction);
            ModelProperty.WillSet(this, ref _hoverAction);
        }

        _clickAction = click;
        _hoverAction = hover;
        if (changed)
        {
            OnChanged(ChangeKind.Property);
        }
    }

    private static Hyperlink? RemapTarget(Hyperlink? link, Func<ModelNode, ModelNode?>? mapTarget)
    {
        if (link is null || mapTarget is null)
        {
            return link;
        }

        if (link.ActionType == HyperlinkActionType.Slide && link.TargetSlide is { } slide)
        {
            ModelNode? mapped = mapTarget(slide);
            return mapped switch
            {
                null => Hyperlink.None,
                Slide target => WithSharedProperties(Hyperlink.ToSlide(target), link),
                _ => throw new InvalidOperationException("A link to a slide can only be mapped to a slide, not to a " + mapped.GetType().Name + "."),
            };
        }

        if (link.ActionType == HyperlinkActionType.CustomShow && link.CustomShowTarget is { } show)
        {
            ModelNode? mapped = mapTarget(show);
            return mapped is null
                ? Hyperlink.None
                : WithSharedProperties(Hyperlink.ToCustomShow(mapped, link.ReturnAfterCustomShow), link);
        }

        return link;
    }

    // The properties that every action has; the action and its target come from the link that was created.
    private static Hyperlink WithSharedProperties(Hyperlink created, Hyperlink from)
    {
        return created with
        {
            Tooltip = from.Tooltip,
            TargetFrame = from.TargetFrame,
            History = from.History,
            HighlightClick = from.HighlightClick,
            EndSounds = from.EndSounds,
            Sound = from.Sound,
            ColorSource = from.ColorSource,
        };
    }

    // A slide or custom-show target must belong to the presentation of the shape (FR-DOM-225). A shape that is not part of a
    // presentation cannot tell, so it accepts any target. Resetting links whose target leaves a presentation, and checking a
    // shape that is inserted into another presentation, belong to T07.07.04.
    private void ThrowIfTargetIsForeign(Hyperlink? value)
    {
        ModelNode? target = value?.TargetSlide ?? value?.CustomShowTarget;
        if (target is null)
        {
            return;
        }

        Presentation? own = Presentation;
        if (own is not null && !ReferenceEquals(own, target.Presentation))
        {
            throw new ArgumentException(
                "The link jumps to " + target.DiagnosticName + ", which does not belong to the presentation of "
                + DiagnosticName + ". Link to a slide or custom show of the same presentation.",
                nameof(value));
        }
    }
}
