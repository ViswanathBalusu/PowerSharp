// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Constraints;

/// <summary>
/// Applies rules when the content does not fit (FR-SMA-158): in document order, each toward its value and no further than needed, and then the next one.
/// </summary>
/// <remarks>
/// Measured in PowerPoint 16.0 build 20625 (docs/smartart/engine-notes.md): font sizes are whole points; a rule with only a factor puts it in the place of the
/// factor of the constraint, and does nothing when the constraint has no reference; and a rule that ends at its value without success leaves it there for the
/// next rule. A length doubles until the text fits and is then halved back until at most 2 % of it are left.
/// </remarks>
internal static class RuleApplier
{
    private const int LengthSteps = 12;

    // The change of a length for a flow ends when this much room is left, in millimeters.
    private const double EnoughSlack = 0.05;

    // Growth for text ends when the rest is no more than this part of the length.
    private const double EnoughGrowth = 0.02;
    private const int GrowthSteps = 12;

    /// <summary>Whether an item has rules for the items in it.</summary>
    internal static bool HasRulesForContent(LayoutItem item)
    {
        foreach (Rule rule in item.Instance.Rules)
        {
            if (IsUsable(rule) && rule.For is ConstraintRelationship.Child or ConstraintRelationship.Descendant)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Takes back what the rules of an item did in an earlier layout.</summary>
    internal static void Reset(LayoutPass pass, LayoutItem item)
    {
        foreach (Rule rule in item.Instance.Rules)
        {
            if (IsUsable(rule) && rule.For is ConstraintRelationship.Child or ConstraintRelationship.Descendant)
            {
                foreach (LayoutItem target in Select(pass, item, rule))
                {
                    pass.Solver.Store.Replace(target, rule.Type, null);
                }
            }
        }
    }

    /// <summary>Applies the rules of a container to the items in it.</summary>
    /// <param name="pass">The layout.</param>
    /// <param name="item">The container.</param>
    /// <param name="block">What its layout gave without the rules.</param>
    /// <param name="arrange">Lays the content out again.</param>
    /// <returns>The last layout.</returns>
    internal static LayoutBlock Apply(LayoutPass pass, LayoutItem item, LayoutBlock block, Func<LayoutBlock> arrange)
    {
        foreach (Rule rule in item.Instance.Rules)
        {
            if (block.AllFits)
            {
                break;
            }

            if (!IsUsable(rule) || rule.For is not (ConstraintRelationship.Child or ConstraintRelationship.Descendant))
            {
                continue;
            }

            IReadOnlyList<LayoutItem> targets = Select(pass, item, rule);
            double[] start = new double[targets.Count];
            double[] goals = new double[targets.Count];
            double from = 0;
            for (int i = 0; i < start.Length; i++)
            {
                start[i] = pass.Solver.Get(targets[i], rule.Type);
                from = Math.Max(from, start[i]);
                goals[i] = GetGoal(pass.Solver, targets[i], rule) is var goal && double.IsPositiveInfinity(goal) ? Math.Max(start[i], 1) * 1024 : goal;
            }

            if (targets.Count == 0 || goals.Any(double.IsNaN))
            {
                continue;
            }

            if (ConstraintSolver.IsFontSize(rule.Type))
            {
                int least = Math.Max(1, (int)Math.Ceiling(Math.Min(goals.Max(), 4000)));
                int most = (int)Math.Floor(from);
                if (least >= from)
                {
                    continue;
                }

                int size = FindGreatest(least, most, size => TrySize(size) is { AllFits: true });
                block = TrySize(size) ?? block;
                continue;

                LayoutBlock? TrySize(int size)
                {
                    return Try(i => Math.Min(start[i], size));
                }
            }

            // A length changes only as far as the content needs it. Text that does not fit is left to the rules for font sizes.
            if (block.Fits)
            {
                continue;
            }

            if (TryPart(1) is not { } last)
            {
                break;
            }

            block = last;
            if (!block.Fits)
            {
                continue;
            }

            (double low, double high) = (0, 1);
            for (int i = 0; i < LengthSteps; i++)
            {
                double middle = (low + high) / 2;
                if (TryPart(middle) is not { } tried)
                {
                    break;
                }

                (low, high) = tried.Fits ? (low, middle) : (middle, high);
                if (tried.Fits && tried.Slack <= EnoughSlack)
                {
                    break;
                }
            }

            block = TryPart(high) ?? block;

            LayoutBlock? TryPart(double part)
            {
                return Try(i => start[i] + ((goals[i] - start[i]) * part));
            }

            LayoutBlock? Try(Func<int, double> change)
            {
                if (!pass.CountRelayout())
                {
                    return null;
                }

                for (int i = 0; i < start.Length; i++)
                {
                    pass.Solver.Store.Replace(targets[i], rule.Type, change(i));
                }

                return arrange();
            }
        }

        return block;
    }

    /// <summary>Applies the rules of an item with text to itself.</summary>
    /// <returns>The size of the item, and how much too high the text still is in points.</returns>
    internal static (double Width, double Height, double Overflow) FitText(LayoutPass pass, LayoutItem item, LayoutSlot slot)
    {
        ConstraintSolver solver = pass.Solver;
        solver.Store.Fit(item, ConstraintType.PrimaryFontSize, null);
        solver.Store.Fit(item, ConstraintType.SecondaryFontSize, null);
        double width = slot.Width;
        double height = slot.Height;
        ConstraintType grown = ConstraintType.None;
        double overflow = Overflow(width, height);
        foreach (Rule rule in item.Instance.Rules)
        {
            if (overflow <= 0)
            {
                break;
            }

            if (!IsUsable(rule) || rule.For != ConstraintRelationship.Self)
            {
                continue;
            }

            double goal = GetGoal(solver, item, rule);
            if (double.IsNaN(goal))
            {
                continue;
            }

            switch (rule.Type)
            {
                case ConstraintType.PrimaryFontSize or ConstraintType.SecondaryFontSize when item.Custom?.CustomText != true:
                    double current = solver.Get(item, rule.Type);
                    int least = Math.Max(1, (int)Math.Ceiling(Math.Min(goal, 4000)));
                    if (least < current)
                    {
                        solver.Store.Fit(item, rule.Type, FindGreatest(least, (int)Math.Floor(current), size =>
                        {
                            solver.Store.Fit(item, rule.Type, size);
                            return Overflow(width, height) <= 0;
                        }));
                    }

                    break;
                case ConstraintType.Height when Math.Min(goal, slot.MaxHeight) > height:
                    height = GrowHeight(Math.Min(goal, slot.MaxHeight));
                    grown = ConstraintType.Height;
                    break;
                case ConstraintType.Width when Math.Min(goal, slot.MaxWidth) > width:
                    width = GrowWidth(Math.Min(goal, slot.MaxWidth));
                    grown = ConstraintType.Width;
                    break;
            }

            overflow = Overflow(width, height);
            if (overflow <= 0 && ConstraintSolver.IsFontSize(rule.Type))
            {
                // The smaller text needs less of what an earlier rule added.
                width = grown == ConstraintType.Width ? GrowWidth(width) : width;
                height = grown == ConstraintType.Height ? GrowHeight(height) : height;
            }
        }

        solver.Give(item, width, height);
        return (width, height, Math.Max(0, overflow));

        double GrowHeight(double to)
        {
            return Grow(slot.Height, to, tried => Overflow(width, tried) / LayoutUnits.PointsPerMillimeter);
        }

        double GrowWidth(double to)
        {
            return Grow(slot.Width, to, tried => Overflow(tried, height) / LayoutUnits.PointsPerMillimeter);
        }

        double Overflow(double width, double height)
        {
            solver.Give(item, width, height);
            return pass.Text.GetOverflow(item, width, height);
        }
    }

    /// <summary>Finds a length that fits with little to spare, or the greatest one when none does.</summary>
    /// <param name="from">The length that does not fit.</param>
    /// <param name="to">The greatest length.</param>
    /// <param name="overflow">How much too high the text is at a length: 0 or less when it fits, and infinity when a word is broken.</param>
    internal static double Grow(double from, double to, Func<double, double> overflow)
    {
        // Text rectangles of rounded shapes get narrower with the height, so a length can be too great for a word.
        bool isBroken = double.IsPositiveInfinity(overflow(from));
        double low = from;
        double high = Math.Min(to, from <= 0 ? 1 : from * 2);
        double rest = overflow(high);
        while (rest > 0 && high < to && (isBroken || !double.IsPositiveInfinity(rest)))
        {
            low = high;
            high = Math.Min(to, high * 2);
            rest = overflow(high);
        }

        bool found = rest <= 0;
        if (!found && (isBroken || !double.IsPositiveInfinity(rest)))
        {
            return to;
        }

        for (int i = 0; i < GrowthSteps && !(found && -rest <= high * EnoughGrowth); i++)
        {
            double middle = (low + high) / 2;
            double tried = overflow(middle);
            if (tried <= 0 || (!found && double.IsPositiveInfinity(tried)))
            {
                found |= tried <= 0;
                (high, rest) = (middle, tried);
            }
            else
            {
                low = middle;
            }
        }

        return found ? high : to;
    }
    /// <summary>Finds the greatest whole number for which a test holds, which holds for all smaller ones; the least number when it never does.</summary>
    internal static int FindGreatest(int least, int most, Func<int, bool> test)
    {
        while (least < most)
        {
            int middle = least + ((most - least + 1) / 2);
            if (test(middle))
            {
                least = middle;
            }
            else
            {
                most = middle - 1;
            }
        }

        return least;
    }

    private static IReadOnlyList<LayoutItem> Select(LayoutPass pass, LayoutItem item, Rule rule)
    {
        return ConstraintCollector.Select(item, rule.For, rule.ForName, rule.PointType, pass.Solver.Count);
    }

    // Where a rule leads: its value, or its factor in the place of that of the constraint. NaN stands for a rule without an effect.
    private static double GetGoal(ConstraintSolver solver, LayoutItem target, Rule rule)
    {
        double goal = double.IsNaN(rule.Value) ? solver.GetWithFactor(target, rule.Type, rule.Factor) : rule.Value;
        return double.IsNaN(rule.Max) ? goal : Math.Min(goal, rule.Max);
    }

    private static bool IsUsable(Rule rule)
    {
        return !(double.IsNaN(rule.Value) && double.IsNaN(rule.Factor)) && rule.Type is not (ConstraintType.None or ConstraintType.Unknown);
    }
}
