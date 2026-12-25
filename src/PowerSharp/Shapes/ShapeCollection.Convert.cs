// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

// A frame that becomes a group of shapes (spec 18 FR-SMA-220).
public sealed partial class ShapeCollection
{
    /// <summary>
    /// Puts another shape in the place of a shape of this collection; it takes the ID and the creation ID. The shape that was there is detached and has a
    /// new ID, and connectors that were glued to it are freed. The caller holds the change batch.
    /// </summary>
    /// <param name="shape">The shape.</param>
    /// <param name="replacement">The new shape, detached.</param>
    internal void ReplaceKeepingId(Shape shape, Shape replacement)
    {
        ShapeTree tree = OwningTree!;
        int index = IndexOf(shape);
        FreeConnectorEnds([shape]);
        replacement.CreationId = shape.CreationId;
        replacement.IssueId(shape.Id, tree, ModelJournal.FindAllocators(tree, replacement));
        AttachAt(index, replacement);
        _isMovingOut = true;
        try
        {
            _ = DetachAt(index + 1);
        }
        finally
        {
            _isMovingOut = false;
        }

        shape.ExistingCustomData?.Leave();
        tree.AssignNewId(shape);
    }

    /// <summary>
    /// Puts a group in the place of a shape of this collection. The group takes the ID and the creation ID, so that comments, hyperlinks and animations go on to refer to it; connectors are freed, because a group has no
    /// connection sites. Shapes of the group without a name get one. The caller holds the change batch.
    /// </summary>
    /// <param name="shape">The shape, which is detached afterwards and has a new ID.</param>
    /// <param name="group">The group, detached.</param>
    internal void ReplaceWithGroup(Shape shape, GroupShape group)
    {
        ReplaceKeepingId(shape, group);
        ShapeTree tree = OwningTree!;
        foreach (Shape child in group.Shapes)
        {
            if (child.Name.Length == 0)
            {
                string kind = child is AutoShape { IsTextBox: true } ? NamingOptions.TextBox
                    : NamingOptions.GetPresetName(child.DeclaredGeometry is PresetGeometry { Preset: not PresetShape.Unknown } preset ? preset.Preset : PresetShape.Rectangle);
                child.Name = kind + " " + (child.Id - 1).ToString(CultureInfo.InvariantCulture);
            }
        }
    }
}
