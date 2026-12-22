// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Constraints;

/// <summary>A constraint or rule of a layout node and the items that it applies to.</summary>
/// <param name="Declarer">The item whose layout node has the constraint.</param>
/// <param name="Constraint">The constraint.</param>
/// <param name="Targets">The items it applies to, in the order of the presentation tree.</param>
internal sealed record ConstraintBinding(LayoutItem Declarer, Constraint Constraint, IReadOnlyList<LayoutItem> Targets);

/// <summary>Finds the items that constraints and rules apply to, by <c>for</c>, <c>forName</c> and <c>ptType</c> (FR-SMA-152).</summary>
internal static class ConstraintCollector
{
    /// <summary>Gets the constraints of all items, in the order of the presentation tree and then of the document.</summary>
    /// <param name="root">The root.</param>
    /// <param name="visit">Counts the items that are looked at and says whether to go on.</param>
    internal static List<ConstraintBinding> Collect(LayoutItem root, Func<bool> visit)
    {
        var bindings = new List<ConstraintBinding>();
        foreach (LayoutItem item in root.SelfAndDescendants())
        {
            foreach (Constraint constraint in item.Instance.Constraints)
            {
                if (!visit())
                {
                    return bindings;
                }

                if (constraint.Type is not (ConstraintType.None or ConstraintType.Unknown))
                {
                    bindings.Add(new ConstraintBinding(item, constraint, Select(item, constraint.For, constraint.ForName, constraint.PointType, visit)));
                }
            }
        }

        return bindings;
    }

    /// <summary>Gets the items that a constraint, a rule or a reference selects, in the order of the presentation tree.</summary>
    /// <param name="from">The item whose layout node has the constraint.</param>
    /// <param name="relationship">The item itself, its children or its descendants.</param>
    /// <param name="name">The name of the layout node, or <see langword="null"/> or empty for all.</param>
    /// <param name="filter">The type of the data point that the item was made for.</param>
    /// <param name="visit">Counts the items that are looked at and says whether to go on.</param>
    internal static IReadOnlyList<LayoutItem> Select(LayoutItem from, ConstraintRelationship relationship, string? name, ElementTypeFilter filter, Func<bool> visit)
    {
        if (relationship is ConstraintRelationship.Self or ConstraintRelationship.Unknown)
        {
            return [from];
        }

        var found = new List<LayoutItem>();
        foreach (LayoutItem item in relationship == ConstraintRelationship.Child ? from.Children : from.Descendants())
        {
            if (!visit())
            {
                break;
            }

            if ((string.IsNullOrEmpty(name) || string.Equals(item.Name, name, StringComparison.Ordinal)) && IterationSelector.Passes(item.Instance.Context, filter))
            {
                found.Add(item);
            }
        }

        return found;
    }
}
