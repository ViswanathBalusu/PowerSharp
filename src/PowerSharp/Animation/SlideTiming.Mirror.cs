// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx.Animation;

namespace PowerSharp.Animation;

// The animations of a mirrored slide (T20.13.07, FR-ANI-237).
public sealed partial class SlideTiming
{
    /// <summary>
    /// Mirrors the animations of the page, for a deck in a language that is written from right to left: motion paths, the effects of the catalog with a direction, such as Fly In from the left, and
    /// the options of the transition of the page with one. Mirroring twice gives back what was there, and the text of the file with it.
    /// </summary>
    /// <remarks>
    /// The shapes stay where they are. An effect whose behaviors are not those of the catalog stays as it is, except for its motion paths, and so does an effect that has a direction but no option for
    /// it, such as Swish. A page without a timing mirrors its transition with <see cref="Transitions.SlideTransition.Mirror"/>.
    /// </remarks>
    /// <param name="axis">The axis. <see cref="MirrorAxis.Horizontal"/> makes left and right change places.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="axis"/> is not a member of the enumeration.</exception>
    /// <exception cref="InvalidOperationException">The timing is read-only.</exception>
    public void Mirror(MirrorAxis axis)
    {
        ModelProperty.ThrowIfUndefined(axis, nameof(axis));
        ThrowIfReadOnly();
        using var batch = ChangeBatch.Begin(this);
        TimingMirror.Mirror(this, axis);
        if (Parent is SlideBase page)
        {
            PageAnimationMapper.TransitionOf(page)?.Mirror(axis);
        }
    }
}
