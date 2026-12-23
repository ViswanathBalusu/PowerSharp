// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;

namespace PowerSharp.Shapes;

// Ungrouping (spec 09 section 6.11, FR-SHP-203, FR-SHP-204, FR-SHP-208, IR-SHP-010, T09.09.02, T09.09.03).
public sealed partial class ShapeTree
{
    /// <summary>
    /// Replaces a group by the shapes in it, at its z position. Each shape gets the frame, rotation and flips that keep it where it is on the slide, and keeps its ID and everything that refers to it; a group
    /// inside the group stays a group (FR-SHP-203, FR-SHP-208).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The shapes of a hidden group become hidden. Comments that are anchored to the group become comments of the slide. Ungrouping is one change of the presentation and one undo step.
    /// </para>
    /// <para>
    /// A shape that takes the fill of the group (<see cref="Fill.Group"/>) gets that fill as its own. The effects, the 3D scene, the hyperlinks and the animations of the group itself are dropped;
    /// <see cref="UngroupResult.Dropped"/> says which of them the group had.
    /// </para>
    /// </remarks>
    /// <param name="group">A group of this tree, at the top or inside another group.</param>
    /// <returns>The shapes that were in the group, from the backmost to the frontmost.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="group"/> is not in this tree.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A shape would be outside the coordinates of the format.</exception>
    /// <exception cref="InvalidOperationException">The group holds groups that are nested too deeply to be read (FR-SHP-302), which would be lost.</exception>
    public UngroupResult Ungroup(GroupShape group)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (!ReferenceEquals(group.Tree, this))
        {
            throw new ArgumentException(group.DiagnosticName + " is not in " + DiagnosticName + ".", nameof(group));
        }

        foreach (PreservedPayload payload in group.PreservedOrNull ?? (IEnumerable<PreservedPayload>)[])
        {
            if (payload.LocalName == "grpSp")
            {
                throw new InvalidOperationException(
                    "Cannot ungroup " + group.DiagnosticName + ": it holds a group beyond the nesting limit MaxGroupDepth, which is kept as XML and has no place outside. Load the presentation with a higher limit.");
            }
        }

        // Measured before the first change, in which every frame is still that of the group.
        Shape[] children = [.. group.Shapes];
        var frames = new ShapeFrame[children.Length];
        for (int i = 0; i < children.Length; i++)
        {
            frames[i] = ShapePose.Of(children[i]).ToFrameIn(group.ParentGroup);
        }

        ShapeCollection parent = group.ParentCollection!;
        int index = parent.IndexOf(group);
        UngroupDrops dropped = DropsOf(group);
        using var batch = ChangeBatch.Begin(this);
        if (group.FormatOrNull?.Fill is { } fill and not GroupFill)
        {
            MaterializeGroupFill(children, fill);
        }

        for (int i = 0; i < children.Length; i++)
        {
            ShapeFrame before = children[i].GetEffectiveFrame().Value;
            group.Shapes.MoveOut(children[i], parent, index + 1 + i);
            if (frames[i] != before)
            {
                children[i].DeclareFrame(frames[i]);
            }

            if (group.IsHidden)
            {
                children[i].IsHidden = true;
            }
        }

        parent.RemoveAt(index);
        return new UngroupResult(children, dropped);
    }

    private UngroupDrops DropsOf(GroupShape group)
    {
        UngroupDrops drops = UngroupDrops.None;
        if (group.FormatOrNull is { } format)
        {
            drops |= format.Effects is null or EffectList { IsEmpty: true } ? UngroupDrops.None : UngroupDrops.Effects;
            drops |= format.Scene3D is null ? UngroupDrops.None : UngroupDrops.Scene3D;
        }

        if (group.ClickAction is not null || group.HoverAction is not null)
        {
            drops |= UngroupDrops.Hyperlinks;
        }

        // The removal of the group takes the effects and builds that name it out of the timing (FR-ANI-250).
        if (group.HasId && Parent is SlideBase page && SlideTiming.Of(page) is { } timing
            && ((timing.BuildsOrNull?.Any(entry => entry.ShapeId == group.Id) ?? false)
                || (timing.RootOrNull is { } root && EffectNodes.NodesOf(root).Exists(node => EffectNodes.ShapeOf(EffectNodes.TargetOf(node)) == group.Id))))
        {
            drops |= UngroupDrops.Animations;
        }

        return drops;
    }

    // A shape that takes its fill from the group being removed gets it as its own (FR-SHP-204). A group inside that declares a fill gives its shapes that one, so the walk ends there.
    private static void MaterializeGroupFill(IEnumerable<Shape> shapes, Fill fill)
    {
        foreach (Shape shape in shapes)
        {
            switch (shape)
            {
                case GroupShape inner when inner.FormatOrNull?.Fill is GroupFill:
                    inner.Format.Fill = fill;
                    break;
                case GroupShape inner when inner.FormatOrNull?.Fill is null:
                    MaterializeGroupFill(inner.Shapes, fill);
                    break;
                case AutoShape { FormatOrNull: { Fill: GroupFill } format }:
                    format.Fill = fill;
                    break;
                case Connector { FormatOrNull: { Fill: GroupFill } format }:
                    format.Fill = fill;
                    break;
                case PictureFrame { FormatOrNull: { Fill: GroupFill } format }:
                    format.Fill = fill;
                    break;
                case ZoomFrame { FormatOrNull: { Fill: GroupFill } format }:
                    format.Fill = fill;
                    break;
                default:
                    break;
            }
        }
    }
}
