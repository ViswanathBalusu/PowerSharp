// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.SmartArt;

/// <summary>Evaluates the <c>dgm:if</c> elements of a layout definition (FR-SMA-136, spec 18 section 6.3).</summary>
internal sealed class ConditionEvaluator(DataNavigator navigator, IterationSelector selector)
{
    private readonly HashSet<IfElement> _unreadable = [];

    // The values of the branches whose axis starts at the document point: they are the same for every context, and a loop over the nodes asks for them once per node.
    private readonly Dictionary<IfElement, int> _ofDocument = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the number of <c>if</c> elements with a function, operator or value that cannot be evaluated (PS1810).</summary>
    internal int UnreadableCount => _unreadable.Count;

    /// <summary>Evaluates a branch.</summary>
    /// <param name="branch">The branch.</param>
    /// <param name="context">The context point.</param>
    /// <param name="instance">The current instance, for the layout variables.</param>
    /// <returns>Whether the comparison holds; <see langword="false"/> as well when a limit of the selector was broken or the branch cannot be evaluated.</returns>
    internal bool Evaluate(IfElement branch, SmartArtPoint context, PresentationInstance instance)
    {
        if (branch.Operator is < FunctionOperator.Equal or >= FunctionOperator.Unknown
            || branch.Function is < FunctionType.Count or >= FunctionType.Unknown
            || !VariableResolver.TryParse(branch.Value, out int value))
        {
            _ = _unreadable.Add(branch);
            return false;
        }

        int actual;
        if (branch.Function == FunctionType.Variable)
        {
            actual = VariableResolver.Resolve(instance, branch.Argument ?? LayoutVariableKind.None);
        }
        else if (_ofDocument.TryGetValue(branch, out int known))
        {
            actual = known;
        }
        else if (selector.Select(context, branch.Iteration) is { } points)
        {
            actual = Measure(branch, points);

            // An explanation wants to hear of the nodes that a selection leaves out, every time.
            if (branch.Iteration.Axis is [AxisType.Root, ..] && selector.Excluded is null)
            {
                _ofDocument.Add(branch, actual);
            }
        }
        else
        {
            return false;
        }

        return branch.Operator switch
        {
            FunctionOperator.Equal => actual == value,
            FunctionOperator.NotEqual => actual != value,
            FunctionOperator.GreaterThan => actual > value,
            FunctionOperator.LessThan => actual < value,
            FunctionOperator.GreaterThanOrEqual => actual >= value,
            _ => actual <= value,
        };
    }

    // Every function but cnt and maxDepth looks at the first point only.
    private int Measure(IfElement branch, IReadOnlyList<SmartArtPoint> points)
    {
        if (branch.Function == FunctionType.Count)
        {
            return points.Count;
        }

        if (points.Count == 0)
        {
            return branch.Function == FunctionType.MaxDepth ? 1 : 0;
        }

        int level = navigator.LevelOf(points[0]);
        if (branch.Function == FunctionType.Depth)
        {
            return level;
        }

        if (branch.Function == FunctionType.MaxDepth)
        {
            return points.Max(navigator.LevelOf) - level + 1;
        }

        (int position, int count) = selector.FindPosition(points[0], branch.Iteration);
        return position == 0 ? 0 : branch.Function switch
        {
            FunctionType.Position => position,
            FunctionType.ReversePosition => count - position + 1,
            FunctionType.PositionEven => 1 - (position % 2),
            _ => position % 2,
        };
    }
}
