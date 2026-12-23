// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.TextFit;

/// <summary>
/// Makes the text of an item fit its shape with the rules of the item (FR-SMA-192, spec 18 section 6.7): smaller text, or a higher or wider shape. Text that
/// has no rule keeps its size. Sizes are whole points, as measured in PowerPoint 16.0 build 20625 (docs/smartart/engine-notes.md).
/// </summary>
internal static class TextFitter
{
    // Growth for text ends when the rest is no more than this part of the length.
    private const double EnoughGrowth = 0.02;
    private const int GrowthSteps = 12;

    /// <summary>Applies the rules of an item with text to itself.</summary>
    /// <returns>The size of the item, and how much too high the text still is in points.</returns>
    internal static (double Width, double Height, double Overflow) Fit(LayoutPass pass, LayoutItem item, LayoutSlot slot)
    {
        ConstraintSolver solver = pass.Solver;
        solver.Store.Fit(item, ConstraintType.PrimaryFontSize, null);
        solver.Store.Fit(item, ConstraintType.SecondaryFontSize, null);
        double declared = pass.Trace is null ? 0 : solver.Get(item, ConstraintType.PrimaryFontSize);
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

            if (!RuleApplier.IsUsable(rule) || rule.For != ConstraintRelationship.Self)
            {
                continue;
            }

            double goal = RuleApplier.GetGoal(solver, item, rule);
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
                        pass.Trace?.Rule(item, rule, current, solver.Get(item, rule.Type));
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
        // A shape of a transition often has no text, and then no size to tell.
        if (pass.Trace is { } trace && pass.Text.HasText(item))
        {
            trace.FontFit(item, declared, solver.Get(item, ConstraintType.PrimaryFontSize), Math.Max(0, overflow));
        }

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
}
