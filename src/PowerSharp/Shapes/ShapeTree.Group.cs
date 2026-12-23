// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

// Grouping (spec 09 section 6.11, FR-SHP-200..202, FR-SHP-208, IR-SHP-010, T09.09.01).
public sealed partial class ShapeTree
{
    /// <summary>
    /// Groups two or more shapes of this tree that have the same parent. The group is where the frontmost of them was, its frame is the union of their rotated bounds, and the shapes keep their order, their
    /// frames, their IDs and everything that refers to them (FR-SHP-200, FR-SHP-201, FR-SHP-208).
    /// </summary>
    /// <remarks>
    /// The group gets a new ID and the name <c>Group &lt;ID - 1&gt;</c>, with the display name of <see cref="ShapeNamingOptions.Group"/>. Grouping is one change of the presentation and one undo step.
    /// </remarks>
    /// <param name="shapes">Distinct shapes, in any order: shapes at the top of the tree, or shapes inside one group.</param>
    /// <returns>The new group.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shapes"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// There are fewer than two shapes, a shape is listed twice, is not in this tree, has another parent than the others or is a placeholder (FR-SHP-202).
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The bounds of the group would be outside the coordinates of the format.</exception>
    public GroupShape Group(IReadOnlyList<Shape> shapes)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        ShapeCollection parent = CheckMembers(shapes);
        var members = new HashSet<Shape>(shapes, ReferenceEqualityComparer.Instance);
        var ordered = new List<Shape>(members.Count);
        int front = 0;
        for (int i = 0; i < parent.Count; i++)
        {
            if (members.Contains(parent[i]))
            {
                ordered.Add(parent[i]);
                front = i;
            }
        }

        Rect2D frame = GetUnion(ordered);
        var group = new GroupShape
        {
            DeclaredGroupTransform = new DeclaredGroupTransform(frame.Location, frame.Size, frame.Location, frame.Size, null, null, null),
        };
        using var batch = ChangeBatch.Begin(this);
        PowerSharp.Animation.TimingMaintenance.OnShapesRemoving(this, ShapeCollection.ListSubtrees([.. ordered]));
        parent.Insert(front + 1, group);
        string name = (Presentation?.ShapeNaming ?? ShapeNamingOptions.Default).Group;
        group.Name = group.HasId ? name + " " + (group.Id - 1).ToString(CultureInfo.InvariantCulture) : name;
        foreach (Shape member in ordered)
        {
            parent.MoveOut(member, group.Shapes, group.Shapes.Count);
        }

        return group;
    }

    /// <summary>Gets the union of the rotated bounds of shapes in the space of their parent (section 6.11).</summary>
    /// <param name="shapes">At least one shape.</param>
    /// <returns>The union.</returns>
    internal static Rect2D GetUnion(IReadOnlyList<Shape> shapes)
    {
        Rect2D union = Bounds(shapes[0]);
        for (int i = 1; i < shapes.Count; i++)
        {
            Rect2D bounds = Bounds(shapes[i]);

            // Not Rect2D.Union, which may leave out a rectangle without area: a line has a place too.
            union = Rect2D.FromEdges(
                Length.Min(union.Left, bounds.Left),
                Length.Min(union.Top, bounds.Top),
                Length.Max(union.Right, bounds.Right),
                Length.Max(union.Bottom, bounds.Bottom));
        }

        return union;

        static Rect2D Bounds(Shape shape)
        {
            return RotationSupport.GetRenderedFrame(shape, shape.GetEffectiveFrame().Value).RotatedBounds;
        }
    }

    private ShapeCollection CheckMembers(IReadOnlyList<Shape> shapes)
    {
        var seen = new HashSet<Shape>(shapes.Count, ReferenceEqualityComparer.Instance);
        ShapeCollection? parent = null;
        for (int i = 0; i < shapes.Count; i++)
        {
            Shape shape = shapes[i] ?? throw new ArgumentNullException(nameof(shapes), "The list holds a null shape at position " + i.ToString(CultureInfo.InvariantCulture) + ".");
            if (!seen.Add(shape))
            {
                throw new ArgumentException("The list holds " + shape.DiagnosticName + " twice.", nameof(shapes));
            }

            if (!ReferenceEquals(shape.Tree, this))
            {
                throw new ArgumentException(shape.DiagnosticName + " is not in " + DiagnosticName + "; only shapes of one page can be grouped.", nameof(shapes));
            }

            parent ??= shape.ParentCollection;
            if (!ReferenceEquals(shape.ParentCollection, parent))
            {
                throw new ArgumentException("The shapes have different parents: " + shape.DiagnosticName + " is elsewhere than the first one. Move them into one parent first.", nameof(shapes));
            }

            if (shape.Placeholder is not null)
            {
                throw new ArgumentException(shape.DiagnosticName + " is a placeholder, and placeholders cannot be grouped.", nameof(shapes));
            }
        }

        return shapes.Count >= 2 ? parent! : throw new ArgumentException("A group needs two or more shapes.", nameof(shapes));
    }
}
