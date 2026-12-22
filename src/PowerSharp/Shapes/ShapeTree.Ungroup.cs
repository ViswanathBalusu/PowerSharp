// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Shapes;

// Ungrouping (spec 09 section 6.11, FR-SHP-203, FR-SHP-208, IR-SHP-010, T09.09.02). What the group itself has, its fill and effects, is the matter of FR-SHP-204 (T09.09.03).
public sealed partial class ShapeTree
{
    /// <summary>
    /// Replaces a group by the shapes in it, at its z position. Each shape gets the frame, rotation and flips that keep it where it is on the slide, and keeps its ID and everything that refers to it; a group
    /// inside the group stays a group (FR-SHP-203, FR-SHP-208).
    /// </summary>
    /// <remarks>
    /// The shapes of a hidden group become hidden. Comments that are anchored to the group become comments of the slide. Ungrouping is one change of the presentation and one undo step.
    /// </remarks>
    /// <param name="group">A group of this tree, at the top or inside another group.</param>
    /// <returns>The shapes that were in the group, from the backmost to the frontmost.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="group"/> is not in this tree.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A shape would be outside the coordinates of the format.</exception>
    /// <exception cref="InvalidOperationException">The group holds groups that are nested too deeply to be read (FR-SHP-302), which would be lost.</exception>
    public IReadOnlyList<Shape> Ungroup(GroupShape group)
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
        using var batch = ChangeBatch.Begin(this);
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
        return children;
    }
}
