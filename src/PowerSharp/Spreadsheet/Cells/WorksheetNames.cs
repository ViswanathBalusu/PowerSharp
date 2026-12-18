// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The rules of worksheet names (spec 16 FR-CHM-277): 1 to 31 UTF-16 code units, none of <c>:</c> <c>\</c> <c>/</c> <c>?</c> <c>*</c> <c>[</c>
/// <c>]</c>, no apostrophe at the start or at the end, and unique in the workbook under ordinal case-insensitive comparison.
/// </summary>
internal static class WorksheetNames
{
    /// <summary>The longest worksheet name, in UTF-16 code units.</summary>
    internal const int MaxLength = 31;

    private static readonly SearchValues<char> s_forbidden = SearchValues.Create(":\\/?*[]");

    /// <summary>Checks the syntax of a worksheet name, which is everything but the uniqueness.</summary>
    /// <param name="name">The name.</param>
    /// <param name="reason">Why the name is not valid, in one phrase, or <see langword="null"/> when it is.</param>
    /// <returns><see langword="true"/> when the name is valid.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    internal static bool IsValidSyntax(string name, [NotNullWhen(false)] out string? reason)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Length == 0)
        {
            reason = "a worksheet name has at least 1 character";
            return false;
        }

        if (name.Length > MaxLength)
        {
            reason = "a worksheet name has at most 31 characters";
            return false;
        }

        if (name.AsSpan().IndexOfAny(s_forbidden) >= 0)
        {
            reason = "a worksheet name holds none of : \\ / ? * [ ]";
            return false;
        }

        if (name[0] == '\'' || name[^1] == '\'')
        {
            reason = "a worksheet name neither starts nor ends with an apostrophe";
            return false;
        }

        reason = null;
        return true;
    }

    /// <summary>Checks a worksheet name against the rules, and against the other worksheets of the workbook.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="name">The name.</param>
    /// <param name="renaming">The worksheet that is being renamed, which does not clash with itself, or <see langword="null"/> for a new worksheet.</param>
    /// <param name="parameterName">The name of the parameter that holds the name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The name breaks a rule, or another worksheet has it.</exception>
    internal static void Validate(ChartWorkbook workbook, string name, Worksheet? renaming, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(name, parameterName);
        if (!IsValidSyntax(name, out string? reason))
        {
            throw new ArgumentException("The worksheet name '" + MessageText.Sanitize(name) + "' is not valid: " + reason + ".", parameterName);
        }

        foreach (Worksheet other in workbook.Worksheets)
        {
            if (!ReferenceEquals(other, renaming) && string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    "The worksheet name '" + MessageText.Sanitize(name) + "' is not valid: another worksheet has this name, compared without regard to case.",
                    parameterName);
            }
        }
    }
}
