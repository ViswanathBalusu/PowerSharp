// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.TextFit;

/// <summary>
/// The groups of items that share a size through a constraint with <c>op="equ"</c> (FR-SMA-193, FR-SMA-194). Text of a size that the user chose (<c>custT</c>) keeps it
/// and is in no group of font sizes.
/// </summary>
internal static class SharedSizeGroups
{
    // Text that shares a size can change the heights that another group shares, and the other way round.
    private const int Rounds = 4;

    /// <summary>Lays children out and gives those that share a size (<c>op="equ"</c>) the least font size and the greatest grown height or width of their group.</summary>
    internal static LayoutBlock Arrange(ConstraintSolver solver, LayoutItem item, Func<LayoutBlock> place)
    {
        List<ConstraintBinding> groups = [.. solver.Groups.Where(group => group.Declarer == item)];
        foreach (ConstraintBinding group in groups)
        {
            SetShared(solver, group, null);
        }

        LayoutBlock block = place();
        for (int round = 0; round < Rounds && groups.Count > 0; round++)
        {
            var blocks = new Dictionary<LayoutItem, LayoutBlock>();
            foreach (LayoutBlock inner in block.SelfAndDescendants())
            {
                _ = blocks.TryAdd(inner.Item, inner);
            }

            bool changed = false;
            foreach (ConstraintBinding group in groups)
            {
                LayoutBlock[] members = [.. group.Targets.Select(blocks.GetValueOrDefault).OfType<LayoutBlock>()];
                if (FindShared(group.Constraint.Type, members) is { } shared)
                {
                    SetShared(solver, group, shared);
                    changed = true;
                }
            }

            if (!changed)
            {
                break;
            }

            block = place();
        }

        return block;
    }

    private static double? FindShared(ConstraintType type, LayoutBlock[] members)
    {
        switch (type)
        {
            case ConstraintType.PrimaryFontSize or ConstraintType.SecondaryFontSize:
                double[] sizes = [.. members.Where(static member => member.Item.Custom?.CustomText != true)
                    .Select(member => type == ConstraintType.PrimaryFontSize ? member.PrimaryPt : member.SecondaryPt).Where(static size => size > 0)];
                return sizes.Length > 0 && sizes.Max() - sizes.Min() > LayoutPass.Tolerance ? sizes.Min() : null;
            case ConstraintType.Height when members.Any(static member => member.GrewHigher):
                double highest = members.Where(static member => member.GrewHigher).Max(static member => member.Height);
                return members.Any(member => member.Height < highest - LayoutPass.Tolerance) ? highest : null;
            case ConstraintType.Width when members.Any(static member => member.GrewWider):
                double widest = members.Where(static member => member.GrewWider).Max(static member => member.Width);
                return members.Any(member => member.Width < widest - LayoutPass.Tolerance) ? widest : null;
            default:
                return null;
        }
    }

    private static void SetShared(ConstraintSolver solver, ConstraintBinding group, double? value)
    {
        foreach (LayoutItem target in group.Targets)
        {
            if (value is null || !ConstraintSolver.IsFontSize(group.Constraint.Type) || target.Custom?.CustomText != true)
            {
                solver.Store.Share(target, group.Constraint.Type, value);
            }
        }
    }
}
