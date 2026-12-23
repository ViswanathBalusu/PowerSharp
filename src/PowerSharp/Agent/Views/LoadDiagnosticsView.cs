// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The <c>loadDiagnostics</c> field of the deck node at <see cref="DetailLevel.Full"/> (spec 05 section 7.1, FR-DIA-311): the summary of the load, one entry per
/// code, the most severe first and equal severities in code order. A load that reported nothing has no field.
/// </summary>
internal sealed class LoadDiagnosticsView : DeckViewContributor<Presentation>
{
    private static readonly DeckViewField s_field = new("loadDiagnostics", DetailLevel.Full, DeckViewFieldKind.DocumentText);

    public override IReadOnlyList<DeckViewField> Fields { get; } = [s_field];

    protected override void ContributeCore(Presentation node, DeckViewNodeBuilder builder)
    {
        if (node.LoadDiagnostics.Entries.Count == 0)
        {
            return;
        }

        var values = new List<DeckViewValue>(node.LoadDiagnostics.Entries.Count);
        foreach (DiagnosticSummaryEntry entry in node.LoadDiagnostics.Entries
            .OrderByDescending(static entry => entry.Severity)
            .ThenBy(static entry => entry.Code.ToString(), System.StringComparer.Ordinal))
        {
            values.Add(DeckViewValue.FromObject(new DeckViewObject(
            [
                new("code", DeckViewValue.FromToken(entry.Code.ToString())),
                new("severity", DeckViewValue.FromToken(entry.Severity.ToString().ToLowerInvariant())),
                new("count", DeckViewValue.FromInteger(entry.Count)),
                new("message", DeckViewValue.FromText(entry.First.Message)),
                new("ref", entry.First.ElementRef is { } reference ? DeckViewValue.FromText(reference) : DeckViewValue.Null),
            ])));
        }

        _ = builder.Set(s_field, DeckViewValue.FromArray(values));
    }
}
