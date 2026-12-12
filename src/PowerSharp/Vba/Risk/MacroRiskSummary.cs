// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Vba.Risk;

/// <summary>
/// How many findings one category holds in a <see cref="MacroRiskSummary"/>.
/// </summary>
public sealed class MacroCategoryCount
{
    internal MacroCategoryCount(MacroCategory category, int count)
    {
        Category = category;
        Count = count;
    }

    /// <summary>Gets the category.</summary>
    public MacroCategory Category { get; }

    /// <summary>Gets the number of findings of the category; zero when the scan reported none.</summary>
    public int Count { get; }
}

/// <summary>
/// The summary of a <see cref="MacroRiskReport"/> as structured data for the security scanner of chapter 40 and for agents (FR-VBA-168):
/// the number of findings per category, the highest severity, and whether an auto-execution entry point combines with a flagged
/// capability.
/// </summary>
/// <remarks>
/// <para>
/// The summary counts what the scan reported and nothing else. Like the findings it is a heuristic (FR-VBA-167, FR-VBA-169): a summary
/// without findings is not proof that a macro is safe, and a summary with the flag set is not proof that a macro is malicious.
/// </para>
/// <para>
/// <b>The flag.</b> <see cref="AutoExecWithCapability"/> is <see langword="true"/> when the report holds at least one finding of category
/// <see cref="MacroCategory.AutoExec"/> (an entry point that runs on its own) and at least one <em>capability finding</em>: a finding of
/// another category whose severity is <see cref="MacroSeverity.Medium"/> or higher. The two findings need not be in the same module or
/// procedure: the scan does not follow calls, so the flag asks whether the project as a whole pairs an entry point with a capability.
/// Findings of severity <see cref="MacroSeverity.Info"/> or <see cref="MacroSeverity.Low"/> (such as <c>.Run</c> or <c>Kill</c>, which
/// ordinary macros use) do not count as capabilities, so an ordinary handler next to them does not set the flag.
/// </para>
/// </remarks>
public sealed class MacroRiskSummary
{
    /// <summary>The lowest severity at which a finding outside <see cref="MacroCategory.AutoExec"/> counts as a capability.</summary>
    internal const MacroSeverity CapabilityMinimumSeverity = MacroSeverity.Medium;

    private readonly MacroCategoryCount[] _categoryCounts;

    private MacroRiskSummary(int findingCount, MacroCategoryCount[] categoryCounts, MacroSeverity? highestSeverity, bool autoExecWithCapability)
    {
        FindingCount = findingCount;
        _categoryCounts = categoryCounts;
        HighestSeverity = highestSeverity;
        AutoExecWithCapability = autoExecWithCapability;
    }

    /// <summary>Gets the number of findings in the report.</summary>
    public int FindingCount { get; }

    /// <summary>
    /// Gets the number of findings per category: one entry for every <see cref="MacroCategory"/>, in the order of the enumeration, with
    /// a count of zero for a category without findings.
    /// </summary>
    public IReadOnlyList<MacroCategoryCount> CategoryCounts => _categoryCounts;

    /// <summary>Gets the highest severity of any finding, or <see langword="null"/> when the report has no findings.</summary>
    public MacroSeverity? HighestSeverity { get; }

    /// <summary>
    /// Gets a value indicating whether an auto-execution entry point combines with a flagged capability: the report holds a finding of
    /// category <see cref="MacroCategory.AutoExec"/> and a finding of another category with severity
    /// <see cref="MacroSeverity.Medium"/> or higher (see the remarks of <see cref="MacroRiskSummary"/>).
    /// </summary>
    public bool AutoExecWithCapability { get; }

    /// <summary>Gets the number of findings of <paramref name="category"/>.</summary>
    /// <param name="category">The category.</param>
    /// <returns>The count, zero when the report has no finding of the category.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="category"/> is not a defined category.</exception>
    public int GetCount(MacroCategory category)
    {
        if (!Enum.IsDefined(category))
        {
            throw new ArgumentOutOfRangeException(nameof(category), category, "The category is not defined.");
        }

        return _categoryCounts[(int)category].Count;
    }

    /// <summary>Builds the summary of <paramref name="findings"/>.</summary>
    /// <param name="findings">The findings of a report.</param>
    /// <returns>The summary.</returns>
    internal static MacroRiskSummary Create(IReadOnlyList<MacroFinding> findings)
    {
        ArgumentNullException.ThrowIfNull(findings);
        MacroCategory[] categories = Enum.GetValues<MacroCategory>();
        int[] counts = new int[categories.Length];
        MacroSeverity? highest = null;
        bool hasEntryPoint = false;
        bool hasCapability = false;
        foreach (MacroFinding finding in findings)
        {
            counts[(int)finding.Category]++;
            if (highest is null || finding.Severity > highest.Value)
            {
                highest = finding.Severity;
            }

            if (finding.Category == MacroCategory.AutoExec)
            {
                hasEntryPoint = true;
            }
            else if (finding.Severity >= CapabilityMinimumSeverity)
            {
                hasCapability = true;
            }
        }

        var categoryCounts = new MacroCategoryCount[categories.Length];
        for (int i = 0; i < categories.Length; i++)
        {
            categoryCounts[i] = new MacroCategoryCount(categories[i], counts[(int)categories[i]]);
        }

        return new MacroRiskSummary(findings.Count, categoryCounts, highest, hasEntryPoint && hasCapability);
    }
}
