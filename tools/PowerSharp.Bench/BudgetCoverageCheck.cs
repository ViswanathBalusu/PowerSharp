// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;

namespace PowerSharp.Bench;

/// <summary>
/// Fails when a budget of spec 35 section 9 has no benchmark (FR-NFR-027). A budget is a row of the section whose verification column is
/// <c>B</c>.
/// </summary>
public static partial class BudgetCoverageCheck
{
    public static IReadOnlyList<string> BudgetIds(string specification)
    {
        ArgumentNullException.ThrowIfNull(specification);
        List<string> ids = [];
        bool inside = false;
        foreach (string line in specification.Split('\n'))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                inside = line.StartsWith("## 9.", StringComparison.Ordinal);
            }
            else if (inside && BudgetRow().Match(line.TrimEnd()) is { Success: true } row)
            {
                ids.Add(row.Groups[1].Value);
            }
        }

        return ids;
    }

    /// <summary>The budgets that no benchmark declares, in the order of the specification.</summary>
    public static IReadOnlyList<string> Unmeasured(string specification, IEnumerable<BenchmarkDescriptor> benchmarks)
    {
        ArgumentNullException.ThrowIfNull(benchmarks);
        HashSet<string> measured = new(benchmarks.SelectMany(descriptor => descriptor.Budgets), StringComparer.Ordinal);
        return [.. BudgetIds(specification).Where(id => !measured.Contains(id))];
    }

    [GeneratedRegex(@"^\|\s*(NFR-[A-Z]+-\d+)\s*\|.*\|\s*B\s*\|$")]
    private static partial Regex BudgetRow();
}
