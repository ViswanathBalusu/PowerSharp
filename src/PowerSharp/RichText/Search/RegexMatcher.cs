// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.RegularExpressions;

namespace PowerSharp.RichText;

/// <summary>Builds the regular expression of a search (spec 11 FR-TXT-293): culture-invariant, with a time limit and never compiled.</summary>
internal static class RegexMatcher
{
    /// <summary>
    /// Returns the expression of a pattern. It runs without backtracking, in time linear in the text, whenever the pattern allows it; a pattern
    /// with a back reference, a lookaround or another construct that needs backtracking runs with it, under the same time limit.
    /// </summary>
    /// <param name="pattern">The pattern.</param>
    /// <param name="matchCase">Whether case counts.</param>
    /// <param name="timeout">The time limit of one match attempt; the caller has validated it.</param>
    /// <returns>The expression.</returns>
    /// <exception cref="ArgumentException">The pattern is no regular expression (<see cref="RegexParseException"/>).</exception>
    internal static Regex Create(string pattern, bool matchCase, TimeSpan timeout)
    {
        RegexOptions options = RegexOptions.CultureInvariant | (matchCase ? RegexOptions.None : RegexOptions.IgnoreCase);
        try
        {
            return new Regex(pattern, options | RegexOptions.NonBacktracking, timeout);
        }
        catch (NotSupportedException)
        {
            return new Regex(pattern, options, timeout);
        }
    }
}
