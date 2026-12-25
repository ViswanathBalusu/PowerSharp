// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Accessibility;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Operations.Accessibility;

/// <summary>
/// Marks the first row of tables as the header where it already looks like one (<c>fixTableHeaders</c>, spec 40 FR-ENH-222): it differs from the rows below in fill, weight or font size. The result names
/// the other tables without a header row, whose first row may be data.
/// </summary>
public sealed record FixTableHeadersOperation() : DeckOperation("fixTableHeaders")
{
    /// <summary>Gets the refs of slides, groups or tables, or <see langword="null"/> for every table of the slides.</summary>
    public IReadOnlyList<string>? Targets { get; init; }
}

internal static class FixTableHeadersOperations
{
    public static void Validate(FixTableHeadersOperation operation, ValidationContext context)
    {
        AccessibilityTargets.Validate<ModelNode>(operation.Targets, context);
    }

    public static void Apply(FixTableHeadersOperation operation, ApplyContext context)
    {
        RefScopeSet? scope = AccessibilityTargets.Scope(operation.Targets, context);
        var changed = new JsonArray();
        var undecided = new JsonArray();
        int changedCount = 0;
        int undecidedCount = 0;
        foreach ((Slide slide, _) in AccessibilityTargets.Slides(scope, context))
        {
            foreach (Table table in ContentRules.Shapes(slide).OfType<Table>())
            {
                // The tables that PSL3812 reports: one row has nothing below a header.
                if (table.Rows.Count < 2 || table.Options.FirstRow || !ElementRef.TryOf(table, out ElementRef? reference) || !scope.Covers(reference))
                {
                    continue;
                }

                HeaderRowEvidence evidence = HeaderRowDetector.Examine(table, out IReadOnlyList<string> differences);
                if (evidence != HeaderRowEvidence.Distinct)
                {
                    undecidedCount++;
                    AccessibilityTargets.List(undecided, new JsonObject { ["ref"] = reference.ToString(), ["reason"] = JsonNamingPolicy.CamelCase.ConvertName(evidence.ToString()) });
                    continue;
                }

                context.ReportChanging(reference);
                object[] before = Look(table);
                table.Options = table.Options with { FirstRow = true };
                context.ReportChanged(reference);
                changedCount++;
                AccessibilityTargets.List(changed, new JsonObject
                {
                    ["ref"] = reference.ToString(),
                    ["distinctBy"] = FontEmbeddingOperations.Names(differences),
                    ["looksDifferent"] = !before.SequenceEqual(Look(table)),
                });
            }
        }

        context.ReportData(FontEmbeddingOperations.ToData(new JsonObject { ["changedCount"] = changedCount, ["undecidedCount"] = undecidedCount, ["changed"] = changed, ["undecided"] = undecided }));
    }

    // What the table style gives the cells: with a header row it can color the first row, which the caller should look at.
    private static object[] Look(Table table)
    {
        var values = new List<object>();
        for (int row = 0; row < table.Rows.Count; row++)
        {
            for (int column = 0; column < table.Columns.Count; column++)
            {
                EffectiveCellFormat format = table.GetEffectiveCellFormat(row, column);
                values.Add((format.Fill.Value, format.Text.Bold.Value, format.Text.Color.Value, format.BorderTop.Value, format.BorderBottom.Value));
            }
        }

        return [.. values];
    }
}
