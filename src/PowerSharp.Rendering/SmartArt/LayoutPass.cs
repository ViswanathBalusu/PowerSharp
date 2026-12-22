// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Rendering.SmartArt.Algorithms;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.Rendering.SmartArt.TextFit;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt;

/// <summary>The size phase of a layout: every item arranges its children in the box that it gets (spec 18 section 6.8, phases 3 to 7).</summary>
internal sealed class LayoutPass(ConstraintSolver solver, TextMeasurer text, int maxRelayouts, CancellationToken cancellationToken)
{
    /// <summary>Lengths that differ by less count as equal, in millimeters.</summary>
    internal const double Tolerance = 1e-6;

    /// <summary>Content that is larger than its box by less still fits, in millimeters.</summary>
    internal const double FitTolerance = 0.01;

    // PowerPoint ends its search for a scale when no more than this is left, in millimeters.
    private const double EnoughSlack = 0.3;
    private const int ScaleSteps = 12;

    // Text that shares a size can change the heights that another group shares, and the other way round.
    private const int SharingRounds = 4;

    // What is nested deeper takes its box as it is.
    private const int MaxDepth = 120;

    private int _relayouts;

    internal ConstraintSolver Solver => solver;

    internal TextMeasurer Text => text;

    /// <summary>Gets a value indicating whether rules asked for more layouts than <c>SmartArtMaxRelayouts</c> allows.</summary>
    internal bool IsOutOfRelayouts => _relayouts > maxRelayouts;

    /// <summary>Gets or sets a value indicating whether something was laid out in another way than the definition says.</summary>
    internal bool Approximated { get; set; }

    /// <summary>Counts a layout that a rule asks for.</summary>
    /// <returns>Whether the limit allows it.</returns>
    internal bool CountRelayout()
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ++_relayouts <= maxRelayouts && !solver.IsExhausted;
    }

    /// <summary>Lays an item out in its box.</summary>
    internal LayoutBlock Arrange(LayoutItem item, LayoutSlot slot)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (solver.IsExhausted)
        {
            return new LayoutBlock(item, 0, 0, 0, 0);
        }

        if (item.Depth > MaxDepth)
        {
            Approximated = true;
            return new LayoutBlock(item, 0, 0, slot.Width, slot.Height);
        }

        (double width, double height) = (item.GivenWidth, item.GivenHeight);
        solver.Give(item, slot.Width, slot.Height);
        try
        {
            if (item.Algorithm is AlgorithmType.Text or AlgorithmType.Space or AlgorithmType.Connector)
            {
                return ArrangeLeaf(item, slot);
            }

            if (item.Children.Count == 0)
            {
                return new LayoutBlock(item, slot.Width / 2, slot.Height / 2, 0, 0);
            }

            LayoutBlock block = ArrangeContainer(item, slot);
            if (item.GrowsHigher && (block.IsScaled || !block.Fits) && slot.MaxHeight > slot.Height + Tolerance)
            {
                solver.Give(item, slot.Width, slot.MaxHeight);
                block = ArrangeContainer(item, slot with { Height = slot.MaxHeight });
            }

            return block;
        }
        finally
        {
            solver.Give(item, width, height);
        }
    }

    /// <summary>Lays a child out in the box that its parent chose.</summary>
    internal LayoutBlock ArrangeChild(LayoutItem child, double width, double height, LayoutSlot parent, bool probe)
    {
        bool grows = child.Parent is { GrowsHigher: true };
        return Arrange(child, new LayoutSlot(width, height, Math.Max(width, parent.Width), Math.Max(height, grows ? parent.MaxHeight : parent.Height), probe && !child.FollowsText));
    }

    /// <summary>Gets the size of a child in a container that lets its children flow, from the constraints and the scale of the container.</summary>
    /// <param name="child">The child.</param>
    /// <param name="slot">The box of the container; no child is larger.</param>
    /// <param name="scaleX">The scale of widths.</param>
    /// <param name="scaleY">The scale of heights.</param>
    /// <param name="cuts">Whether a child is at most as large as the container; a container that scales both directions scales the full size instead.</param>
    internal (double Width, double Height) SizeOf(LayoutItem child, LayoutSlot slot, double scaleX, double scaleY, bool cuts = true)
    {
        // Members of a group with equal sizes get the size of the first when the container has to scale.
        bool isScaled = scaleX != 1 || scaleY != 1;
        (double width, double height) = GetSize(isScaled ? solver.GetLeader(child, ConstraintType.Width) : child, slot, scaleX, scaleY, cuts);
        if (isScaled && solver.GetLeader(child, ConstraintType.Height) is var leader && leader != solver.GetLeader(child, ConstraintType.Width))
        {
            height = GetSize(leader, slot, scaleX, scaleY, cuts).Height;
        }

        return CustomPlacementApplier.Resize(child, width, height, scaleX, scaleY);
    }

    private (double Width, double Height) GetSize(LayoutItem child, LayoutSlot slot, double scaleX, double scaleY, bool cuts)
    {
        double full = cuts ? Cut(solver.Get(child, ConstraintType.Width), slot.Width) : solver.Get(child, ConstraintType.Width);
        double width = full * scaleX;
        double height = HeightFor(child, full);
        if (scaleX != 1 || scaleY != 1)
        {
            // A height that follows the width of the child itself is scaled with it already.
            double scaled = HeightFor(child, width);
            height = Math.Abs(scaled - height) > Tolerance ? scaled : height * scaleY;
        }

        return (width, cuts ? Cut(height, slot.Height) : height);
    }

    /// <summary>Lays children out so that they fit: first as they are, then after the rules of the container, and then at the largest scale.</summary>
    /// <param name="item">The container.</param>
    /// <param name="slot">Its box.</param>
    /// <param name="place">Places the children at a scale; the second argument says whether only the sizes matter.</param>
    internal LayoutBlock Flow(LayoutItem item, LayoutSlot slot, Func<double, bool, LayoutBlock> place)
    {
        RuleApplier.Reset(this, item);
        bool hasRules = RuleApplier.HasRulesForContent(item);
        LayoutBlock block = Share(item, () => place(1, slot.Probe && !hasRules));
        if (hasRules && !block.AllFits)
        {
            block = RuleApplier.Apply(this, item, block, () => Share(item, () => place(1, false)));
        }

        if (block.Fits)
        {
            return block;
        }

        // At least one half, so that nothing disappears when even the smallest scale does not fit.
        (double low, double high) = (0, 1);
        for (int i = 0; i < ScaleSteps && !solver.IsExhausted; i++)
        {
            double middle = (low + high) / 2;
            block = Share(item, () => place(middle, true));
            if (!block.Fits)
            {
                high = middle;
                continue;
            }

            low = middle;
            if (block.Slack <= EnoughSlack)
            {
                break;
            }
        }

        double scale = low > 0 ? low : high;
        if (!slot.Probe || scale != low || !block.Fits)
        {
            block = Share(item, () => place(scale, slot.Probe));
        }

        block.IsScaled = true;
        return block;
    }

    /// <summary>Lays children out and gives those that share a size (<c>op="equ"</c>) the least font size and the greatest grown height or width of their group.</summary>
    internal LayoutBlock Share(LayoutItem item, Func<LayoutBlock> place)
    {
        List<ConstraintBinding> groups = [.. solver.Groups.Where(group => group.Declarer == item)];
        foreach (ConstraintBinding group in groups)
        {
            SetShared(group, null);
        }

        LayoutBlock block = place();
        for (int round = 0; round < SharingRounds && groups.Count > 0; round++)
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
                    SetShared(group, shared);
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
                return sizes.Length > 0 && sizes.Max() - sizes.Min() > Tolerance ? sizes.Min() : null;
            case ConstraintType.Height when members.Any(static member => member.GrewHigher):
                double highest = members.Where(static member => member.GrewHigher).Max(static member => member.Height);
                return members.Any(member => member.Height < highest - Tolerance) ? highest : null;
            case ConstraintType.Width when members.Any(static member => member.GrewWider):
                double widest = members.Where(static member => member.GrewWider).Max(static member => member.Width);
                return members.Any(member => member.Width < widest - Tolerance) ? widest : null;
            default:
                return null;
        }
    }

    private void SetShared(ConstraintBinding group, double? value)
    {
        foreach (LayoutItem target in group.Targets)
        {
            if (value is null || !ConstraintSolver.IsFontSize(group.Constraint.Type) || target.Custom?.CustomText != true)
            {
                solver.Store.Share(target, group.Constraint.Type, value);
            }
        }
    }

    private LayoutBlock ArrangeContainer(LayoutItem item, LayoutSlot slot)
    {
        switch (item.Algorithm)
        {
            case AlgorithmType.Linear:
                return LinearAlgorithm.Arrange(this, item, slot);
            case AlgorithmType.Snake:
                return SnakeAlgorithm.Arrange(this, item, slot);
            case AlgorithmType.Cycle:
                return CycleAlgorithm.Arrange(this, item, slot);
            case AlgorithmType.Pyramid:
                return PyramidAlgorithm.Arrange(this, item, slot);
            case AlgorithmType.HierarchyChild:
                Approximated = true;
                return LinearAlgorithm.Arrange(this, item, slot);
            case AlgorithmType.HierarchyRoot:
                Approximated = true;
                return LinearAlgorithm.Arrange(this, item, slot, DiagramLinearDirection.FromTop);
            case AlgorithmType.Unknown:
                Approximated = true;
                return CompositeAlgorithm.Arrange(this, item, slot);
            default:
                return CompositeAlgorithm.Arrange(this, item, slot);
        }
    }

    private LayoutBlock ArrangeLeaf(LayoutItem item, LayoutSlot slot)
    {
        if (item.Algorithm != AlgorithmType.Text || item.Instance.PresentationOf.Count == 0 || slot.Probe)
        {
            return new LayoutBlock(item, 0, 0, slot.Width, slot.Height, ArrangeInside(item, slot.Width, slot.Height));
        }

        (double width, double height, double overflow) = RuleApplier.FitText(this, item, slot);
        return new LayoutBlock(item, 0, 0, width, height, ArrangeInside(item, width, height))
        {
            OverflowPt = overflow,
            PrimaryPt = solver.Get(item, ConstraintType.PrimaryFontSize),
            SecondaryPt = solver.Get(item, ConstraintType.SecondaryFontSize),
            GrewHigher = height > slot.Height + Tolerance,
            GrewWider = width > slot.Width + Tolerance,
        };
    }

    /// <summary>Lays out what a leaf contains, such as the text of a connector: it has the box of the leaf.</summary>
    internal IReadOnlyList<PlacedBlock> ArrangeInside(LayoutItem item, double width, double height)
    {
        return item.Children.Count == 0
            ? []
            : [.. item.Children.Select(child => new PlacedBlock(Arrange(child, new LayoutSlot(width, height, width, height)), 0, 0))];
    }

    private double HeightFor(LayoutItem child, double width)
    {
        (double givenWidth, double givenHeight) = (child.GivenWidth, child.GivenHeight);
        solver.Give(child, width, givenHeight);
        double height = solver.Get(child, ConstraintType.Height);
        solver.Give(child, givenWidth, givenHeight);
        return height;
    }

    // Only space can be negative; it makes its neighbors overlap.
    private static double Cut(double value, double available)
    {
        return Math.Min(value, Math.Max(0, available));
    }
}
