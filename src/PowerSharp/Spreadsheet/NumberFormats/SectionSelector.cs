// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Spreadsheet;

/// <summary>The section that formats a number, and whether it leaves the minus sign to its own literals.</summary>
/// <param name="Section">The section, or <see langword="null"/> when no section applies (<c>Overflow</c>).</param>
/// <param name="SuppressSign">
/// <see langword="true"/> when the number selected the second section as the implicit negative section, whose literals show the
/// sign (<c>#,##0;(#,##0)</c>); every other section shows a minus sign in front of a negative number.
/// </param>
internal readonly record struct SectionSelection(NumberFormatSection? Section, bool SuppressSign);

/// <summary>Chooses the section of a code that formats a value (spec 16 section 6.13.3, FR-CHM-367, FR-CHM-371).</summary>
internal static class SectionSelector
{
    /// <summary>Chooses the section for a number. The value is compared before any rounding.</summary>
    /// <param name="code">The code.</param>
    /// <param name="value">The number, which is finite.</param>
    /// <returns>The section and the sign handling; the section is <see langword="null"/> when a conditional code has no section for the value.</returns>
    public static SectionSelection Select(NumberFormatCode code, double value)
    {
        IReadOnlyList<NumberFormatSection> sections = code.Sections;
        int count = sections.Count;
        if (!code.HasConditions)
        {
            if (count == 1)
            {
                return new SectionSelection(sections[0], false);
            }

            if (count == 2)
            {
                return value >= 0 ? new SectionSelection(sections[0], false) : new SectionSelection(sections[1], true);
            }

            if (value > 0)
            {
                return new SectionSelection(sections[0], false);
            }

            return value < 0 ? new SectionSelection(sections[1], true) : new SectionSelection(sections[2], false);
        }

        NumberFormatSection first = sections[0];
        if (first.Condition is { } firstCondition)
        {
            if (firstCondition.Matches(value))
            {
                return new SectionSelection(first, false);
            }

            if (count > 1)
            {
                NumberFormatSection second = sections[1];
                if (second.Condition is not { } secondCondition || secondCondition.Matches(value))
                {
                    return new SectionSelection(second, false);
                }

                // A condition of the third section is ignored (section 6.13.1): it takes every value the first two do not match.
                if (count > 2)
                {
                    return new SectionSelection(sections[2], false);
                }
            }

            return default;
        }

        // Only the second section has a condition.
        if (count > 1 && sections[1].Condition is { } onlyCondition && onlyCondition.Matches(value))
        {
            return new SectionSelection(sections[1], false);
        }

        return new SectionSelection(first, false);
    }
}
