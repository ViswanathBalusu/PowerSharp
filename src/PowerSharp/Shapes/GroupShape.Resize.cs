// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

// The resize of a group (spec 09 sections 4.2 and 6.2, FR-SHP-059, T09.06.05).
public sealed partial class GroupShape
{
    /// <summary>
    /// Makes sure that the children scale when the extent of the group changes. The scale is the extent of the group divided by the child extent, so a group
    /// that declares a child space needs nothing (FR-SHP-059). One without a child extent, or with 0 on an axis, has the scale 1 at any size
    /// (FR-SHP-055): it gets the child space it had in effect, which is as large as its frame was, before the new extent applies.
    /// </summary>
    /// <param name="transform">The transform that is about to be stored.</param>
    /// <returns>The transform, with a child space when the group needs one.</returns>
    private DeclaredGroupTransform KeepChildrenInStep(DeclaredGroupTransform transform)
    {
        // A group without children has nothing to keep in step: shapes that are added later have the size they are given.
        if (Shapes.Count == 0 || transform.Extent is not { } after)
        {
            return transform;
        }

        Size2D before = GetEffectiveFrame().Value.Extent;
        if (after == before)
        {
            return transform;
        }

        Size2D space = transform.ChildExtent ?? default;
        var completed = new Size2D(
            space.Width == Length.Zero ? before.Width : space.Width,
            space.Height == Length.Zero ? before.Height : space.Height);
        return completed == space
            ? transform
            : transform with { ChildOffset = transform.ChildOffset ?? default(Point2D), ChildExtent = completed };
    }
}
