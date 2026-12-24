// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Spreadsheet.Calculation;

/// <summary>
/// The circular-reference policy of the recalculation (spec 16 sections 6.12.4, step 4, and 6.12.5, FR-CHM-321): which strongly connected
/// components are cycles, the one cycle reported for each, and what happens to it: thrown as <see cref="FormulaCircularReferenceException"/> before
/// anything is evaluated, or reported with PS1611 while the cells of the component keep their cached values.
/// </summary>
/// <remarks>
/// <para>
/// A component of more than one node, or a node with an edge to itself, is a cycle. Its reported cycle starts at the node of the component that
/// sorts first (<see cref="DependencyGraph.Order"/>: cells in (worksheet index, row, column) order, then names in ordinal order), steps to the first
/// precedent inside the component until a node is reached a second time, keeps the loop from the first visit of that node and rotates it to start
/// at its node that sorts first. Cells are written as worksheet-qualified A1 references without <c>$</c>, names as their names; each entry's formula
/// refers to the next one and the last entry's formula to the first.
/// </para>
/// <para>
/// A workbook that requests iterative calculation (<c>x:calcPr@iterate</c>, reported once with PS1623 when it is read) is treated the same way:
/// iteration is never performed, so its cycles follow this policy too.
/// </para>
/// </remarks>
internal sealed class CycleReporter
{
    private readonly DiagnosticsReporter _diagnostics;

    /// <summary>Initializes the policy of one workbook's recalculator.</summary>
    /// <param name="diagnostics">Receives PS1611, and the error that goes with a thrown cycle.</param>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostics"/> is <see langword="null"/>.</exception>
    internal CycleReporter(DiagnosticsReporter diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        _diagnostics = diagnostics;
    }

    /// <summary>Tells whether a strongly connected component is a cycle: it has more than one node, or its node has an edge to itself.</summary>
    /// <param name="members">The nodes of the component.</param>
    /// <param name="precedents">The precedents of the component's single node, inside the evaluated set.</param>
    /// <returns><see langword="true"/> for a cycle.</returns>
    internal static bool IsCycle(IReadOnlyList<DependencyNode> members, DependencyNode[] precedents)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(precedents);
        return members.Count > 1 || (members.Count == 1 && Array.IndexOf(precedents, members[0]) >= 0);
    }

    /// <summary>Gives the value that a cell of a cycle is fixed at: its cached value, or 0 when it has none, as Excel shows (FR-CHM-321).</summary>
    /// <param name="cached">The value the cell holds before the recalculation.</param>
    /// <returns>The value to keep.</returns>
    internal static CellValue FixedValue(CellValue cached)
    {
        return cached.IsEmpty ? CellValue.FromNumber(0d) : cached;
    }

    /// <summary>Extracts the reported cycle of a component by spec 16 section 6.12.5.</summary>
    /// <param name="members">The nodes of the component, in the order of <see cref="DependencyGraph.Order"/>.</param>
    /// <param name="precedentsOf">The precedents of every node of the component, in the order of <see cref="DependencyGraph.Order"/>.</param>
    /// <returns>The cycle.</returns>
    /// <exception cref="ArgumentException">The component is empty, or a node has no precedent inside it.</exception>
    internal static FormulaCycle Extract(IReadOnlyList<DependencyNode> members, IReadOnlyDictionary<DependencyNode, DependencyNode[]> precedentsOf)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(precedentsOf);
        if (members.Count == 0)
        {
            throw new ArgumentException("A cycle has at least one node.", nameof(members));
        }

        var inside = new HashSet<DependencyNode>(members, ReferenceEqualityComparer.Instance);
        var path = new List<DependencyNode>();
        var seen = new Dictionary<DependencyNode, int>(ReferenceEqualityComparer.Instance);

        // Step 1: the node that sorts first. Step 2: the first precedent inside the component, until a node repeats.
        DependencyNode current = members[0];
        while (!seen.ContainsKey(current))
        {
            seen[current] = path.Count;
            path.Add(current);
            current = FirstInside(current, precedentsOf, inside)
                ?? throw new ArgumentException("A node of a strongly connected component has no precedent inside it.", nameof(precedentsOf));
        }

        // Step 3: the loop from the first visit of the repeated node, rotated to start at its node that sorts first.
        int first = seen[current];
        int length = path.Count - first;
        int start = first;
        for (int i = first + 1; i < path.Count; i++)
        {
            if (DependencyGraph.Compare(path[i], path[start]) < 0)
            {
                start = i;
            }
        }

        // Step 4: worksheet-qualified A1 references without $, and names.
        string[] cells = new string[length];
        for (int i = 0; i < length; i++)
        {
            cells[i] = path[first + ((start - first + i) % length)].ToString();
        }

        return new FormulaCycle(Array.AsReadOnly(cells));
    }

    /// <summary>
    /// Applies the policy to a cycle that was found before anything was evaluated: throws it, or reports it with PS1611 and adds it to
    /// <paramref name="found"/>.
    /// </summary>
    /// <param name="cycle">The cycle.</param>
    /// <param name="throwOnCycle">Whether the policy throws (<c>ThrowOnCircularReference</c>).</param>
    /// <param name="found">The cycles of the recalculation, in the order they were found.</param>
    /// <param name="location">The place of the first cell of the component, or <see langword="null"/>.</param>
    /// <exception cref="FormulaCircularReferenceException"><paramref name="throwOnCycle"/> is <see langword="true"/>.</exception>
    internal void Handle(FormulaCycle cycle, bool throwOnCycle, List<FormulaCycle> found, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(cycle);
        ArgumentNullException.ThrowIfNull(found);
        if (throwOnCycle)
        {
            Throw(cycle, location);
        }

        found.Add(cycle);
        Report(cycle, location);
    }

    private static DependencyNode? FirstInside(DependencyNode node, IReadOnlyDictionary<DependencyNode, DependencyNode[]> precedentsOf, HashSet<DependencyNode> inside)
    {
        if (precedentsOf.TryGetValue(node, out DependencyNode[]? precedents))
        {
            foreach (DependencyNode precedent in precedents)
            {
                if (inside.Contains(precedent))
                {
                    return precedent;
                }
            }
        }

        return null;
    }

    [DoesNotReturn]
    private void Throw(FormulaCycle cycle, DiagnosticLocation? location)
    {
        var exception = new FormulaCircularReferenceException(cycle.Cells);
        var diagnostic = new Diagnostic
        {
            Code = exception.Code,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.UnexpectedContent,
            Message = exception.Message,
            Location = location,
        };
        _diagnostics.ReportAndThrow(diagnostic, exception);
    }

    // PS1611 once per cycle: the cycle's text is the de-duplication key.
    private void Report(FormulaCycle cycle, DiagnosticLocation? location)
    {
        string text = string.Join(" -> ", cycle.Cells);
        _diagnostics.Report(
            SpreadsheetDiagnostics.CircularReference,
            location,
            [new KeyValuePair<string, string>("cycle", MessageText.Sanitize(text))],
            deduplicationKey: "cycle:" + text);
    }
}
