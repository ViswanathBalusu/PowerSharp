// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Constraints;

/// <summary>What is known about the values of all items: the constraints that give them, and what rules and shared sizes made of them.</summary>
internal sealed class ValueStore
{
    private readonly Dictionary<(int Item, ConstraintType Type), Entry> _entries = [];
    private readonly Dictionary<(int Item, ConstraintType Type), double> _replaced = [];
    private readonly Dictionary<(int Item, ConstraintType Type), double> _shared = [];
    private readonly Dictionary<(int Item, ConstraintType Type), double> _fitted = [];
    private readonly Dictionary<(int Item, ConstraintType Type), double> _known = [];

    /// <summary>Adds a constraint to one of its targets.</summary>
    internal void Add(LayoutItem target, ConstraintBinding binding)
    {
        (int, ConstraintType) key = (target.Index, binding.Constraint.Type);
        if (!_entries.TryGetValue(key, out Entry? entry))
        {
            _entries.Add(key, entry = new Entry());
        }

        Constraint constraint = binding.Constraint;
        bool hasReference = constraint.ReferenceType != ConstraintType.None;
        switch (constraint.Operator)
        {
            // A bound without a reference has no effect in PowerPoint.
            case BoolOperator.GreaterThanOrEqual or BoolOperator.LessThanOrEqual:
                if (hasReference)
                {
                    entry.Bounds.Add(binding);
                }

                break;
            case BoolOperator.Equal when !hasReference && constraint.Value == 0:
                break;

            // Without a value it only names the distance that the connector finds itself.
            case BoolOperator.None when !hasReference && constraint.Type == ConstraintType.ConnectorDistance && constraint.Value == 0:
                break;
            case BoolOperator.Equal when hasReference && binding.Declarer == target:
                entry.Enforced = binding;
                break;
            default:
                // The nearest ancestor wins, and the item itself comes last. In one list the later constraint wins.
                // A value for a group gives way to the values of the same list for its members.
                int least = constraint.Operator == BoolOperator.Equal ? 1 : 0;
                if (entry.Assignment is not { } existing || Rank(binding.Declarer, target) + least <= Rank(existing.Declarer, target))
                {
                    entry.Assignment = binding;
                }

                break;
        }
    }

    /// <summary>Gets the constraint that sets a value, or <see langword="null"/>.</summary>
    internal ConstraintBinding? FindAssignment(LayoutItem item, ConstraintType type)
    {
        return _entries.TryGetValue((item.Index, type), out Entry? entry) ? entry.Enforced ?? entry.Assignment : null;
    }

    /// <summary>Gets the constraints that bound a value.</summary>
    internal IReadOnlyList<ConstraintBinding> GetBounds(LayoutItem item, ConstraintType type)
    {
        return _entries.TryGetValue((item.Index, type), out Entry? entry) ? entry.Bounds : [];
    }

    /// <summary>Gets the value that a rule put in the place of the constraints.</summary>
    internal bool TryGetReplaced(LayoutItem item, ConstraintType type, out double value)
    {
        return _replaced.TryGetValue((item.Index, type), out value);
    }

    /// <summary>Replaces a value, or takes the replacement away with <see langword="null"/>.</summary>
    internal void Replace(LayoutItem item, ConstraintType type, double? value)
    {
        Set(_replaced, item, type, value);
    }

    /// <summary>Gets the value that a group shares: the least font size, or the greatest height or width.</summary>
    internal bool TryGetShared(LayoutItem item, ConstraintType type, out double value)
    {
        return _shared.TryGetValue((item.Index, type), out value);
    }

    /// <summary>Sets the value that a group shares, or takes it away with <see langword="null"/>.</summary>
    internal void Share(LayoutItem item, ConstraintType type, double? value)
    {
        Set(_shared, item, type, value);
    }

    /// <summary>Gets the font size at which the text of an item fits.</summary>
    internal bool TryGetFitted(LayoutItem item, ConstraintType type, out double value)
    {
        return _fitted.TryGetValue((item.Index, type), out value);
    }

    /// <summary>Sets the font size at which the text of an item fits, or takes it away with <see langword="null"/>.</summary>
    internal void Fit(LayoutItem item, ConstraintType type, double? value)
    {
        Set(_fitted, item, type, value);
    }

    /// <summary>Gets a value that was computed since the last change.</summary>
    internal bool TryGetKnown(LayoutItem item, ConstraintType type, out double value)
    {
        return _known.TryGetValue((item.Index, type), out value);
    }

    /// <summary>Remembers a value until the next change.</summary>
    internal void Remember(LayoutItem item, ConstraintType type, double value)
    {
        _known[(item.Index, type)] = value;
    }

    /// <summary>Forgets the computed values, because something they depend on changed.</summary>
    internal void Forget()
    {
        _known.Clear();
    }

    private void Set(Dictionary<(int Item, ConstraintType Type), double> values, LayoutItem item, ConstraintType type, double? value)
    {
        if (value is { } number)
        {
            values[(item.Index, type)] = number;
            _known.Clear();
        }
        else if (values.Remove((item.Index, type)))
        {
            _known.Clear();
        }
    }

    private static int Rank(LayoutItem declarer, LayoutItem target)
    {
        return declarer == target ? int.MaxValue / 2 : target.Depth - declarer.Depth;
    }

    private sealed class Entry
    {
        internal ConstraintBinding? Assignment { get; set; }

        // op="equ" with a reference, of the item itself: PowerPoint keeps it whatever the parent says.
        internal ConstraintBinding? Enforced { get; set; }

        internal List<ConstraintBinding> Bounds { get; } = [];
    }
}
