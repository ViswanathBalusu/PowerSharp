// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>
/// Gives a hyperlink the target of the copy of a node (spec 07 section 6.11, FR-DOM-225): the rule that <c>Shape.CopyHyperlinksFrom</c>
/// applies to the click and hover actions of a copied shape, for the hyperlinks of copied text.
/// </summary>
internal static class HyperlinkRetargeting
{
    /// <summary>
    /// Returns the link that the copy of a node holds for <paramref name="link"/>. A link to a slide or custom show is passed through
    /// <paramref name="mapTarget"/>, so that the copy points at the copy of the target, or at the counterpart in the destination
    /// presentation; every other link, and every other property of a mapped link, is kept as it is.
    /// </summary>
    /// <param name="link">The link of the source, or <see langword="null"/>.</param>
    /// <param name="mapTarget">
    /// Maps a slide or custom-show node of the source onto the node of the copy, or onto <see langword="null"/> when it has no
    /// counterpart, in which case the link becomes <see cref="Hyperlink.None"/>. <see langword="null"/> keeps every target.
    /// </param>
    /// <returns>The link of the copy; <paramref name="link"/> itself when nothing maps.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="mapTarget"/> returned a node that is not a slide for a link to a slide.</exception>
    internal static Hyperlink? Retarget(Hyperlink? link, Func<ModelNode, ModelNode?>? mapTarget)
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
}
