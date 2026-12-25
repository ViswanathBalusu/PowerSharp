// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.Rendering.SmartArt.TextFit;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Tracing;

/// <summary>
/// Collects what the engine does, when a trace is asked for (spec 18 section 6.16). Without one there is no recorder, and the engine pays a null check.
/// A step that is taken again for the same item and element takes the place of the earlier one: only the last layout counts.
/// </summary>
internal sealed class LayoutTraceRecorder
{
    /// <summary>The largest number of entries of a trace.</summary>
    internal const int MaxEntries = 5_000;

    // The recorders that this thread made; a test reads it to see that a layout without a trace makes none.
    [ThreadStatic]
    private static int s_created;

    private readonly DefinitionPaths _paths;
    private readonly Dictionary<(LayoutItem? Item, TraceStep Step, object? Element), string> _steps = [];

    internal LayoutTraceRecorder(LayoutDefinition definition)
    {
        _paths = new DefinitionPaths(definition.Root);
        s_created++;
    }

    internal static int Created => s_created;

    internal void Rule(LayoutItem item, Rule rule, double from, double to)
    {
        _steps[(item, TraceStep.Rule, rule)] = Text($"{rule.Type} {from:0.##} -> {to:0.##}");
    }

    // A new layout takes back what a rule did in an earlier one.
    internal void Forget(LayoutItem item, Rule rule)
    {
        _ = _steps.Remove((item, TraceStep.Rule, rule));
    }

    internal void FontFit(LayoutItem item, double declaredPt, double fittedPt, double overflowPt)
    {
        _steps[(item, TraceStep.FontFit, null)] = overflowPt > 0
            ? Text($"font size {declaredPt:0.##} pt -> {fittedPt:0.##} pt; the text is still {overflowPt:0.##} pt too high")
            : Text($"font size {declaredPt:0.##} pt -> {fittedPt:0.##} pt");
    }

    internal void FrameFit(LayoutItem item, string detail)
    {
        _steps[(item, TraceStep.FrameFit, null)] = detail;
    }

    internal void FrameFit(LayoutItem item, double? scale)
    {
        if (scale is { } value)
        {
            FrameFit(item, Text($"the content is scaled to {value:0.###}"));
        }
        else
        {
            _ = _steps.Remove((item, TraceStep.FrameFit, null));
        }
    }

    /// <summary>Makes the entries, in the order of the presentation tree; the constraints, which are the most, are cut first.</summary>
    internal List<SmartArtTraceEntry> Entries(LayoutItem root, ConstraintSolver solver, int maxVisits)
    {
        var entries = new List<(int Order, SmartArtTraceEntry Entry)>();
        foreach (((LayoutItem? item, TraceStep step, object? element), string detail) in _steps.Take(MaxEntries))
        {
            entries.Add((item!.Index, Entry(item, step, element ?? item.Instance.LayoutNode, detail)));
        }

        int visits = 0;
        foreach (ConstraintBinding binding in ConstraintCollector.Collect(root, () => ++visits <= maxVisits))
        {
            Constraint constraint = binding.Constraint;
            foreach (LayoutItem target in binding.Targets)
            {
                if (entries.Count >= MaxEntries || ++visits > maxVisits)
                {
                    break;
                }

                double value = solver.Get(target, constraint.Type);
                entries.Add((target.Index, Entry(target, TraceStep.Constraint, constraint, Text($"{constraint.Type} = {value:0.##}"))));
            }
        }

        return [.. entries.OrderBy(static entry => entry.Order).ThenBy(static entry => entry.Entry.Step).Select(static entry => entry.Entry)];
    }

    private SmartArtTraceEntry Entry(LayoutItem item, TraceStep step, object element, string detail)
    {
        return new SmartArtTraceEntry(item.Name, FitReportBuilder.KeyOf(item), step, _paths.Of(element), detail);
    }

    private static string Text(FormattableString value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
