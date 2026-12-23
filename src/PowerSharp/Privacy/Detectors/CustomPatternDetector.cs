// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace PowerSharp.Privacy.Detectors;

/// <summary>Finds the matches of the patterns of the caller, with the engine that does not backtrack, whose time is linear in the length of the text.</summary>
internal sealed class CustomPatternDetector : IPiiDetector
{
    // The engine is linear, so this is reached by texts and patterns of a size that no presentation has.
    private static readonly TimeSpan s_timeLimit = TimeSpan.FromSeconds(10);

    private readonly (string Name, Regex Regex)[] _patterns;

    public CustomPatternDetector(IEnumerable<PiiPattern> patterns)
    {
        _patterns = [.. patterns.Select(static pattern => (pattern.Name, Create(pattern)))];
    }

    /// <summary>Makes the regular expression of a pattern.</summary>
    /// <exception cref="ArgumentException">The pattern is no regular expression.</exception>
    /// <exception cref="NotSupportedException">The pattern needs backtracking.</exception>
    public static Regex Create(PiiPattern pattern)
    {
        return new Regex(pattern.Pattern, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant, s_timeLimit);
    }

    public IReadOnlyList<PiiMatch> Detect(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<PiiMatch>? found = null;
        foreach ((string name, Regex regex) in _patterns)
        {
            try
            {
                foreach (ValueMatch match in regex.EnumerateMatches(text))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (match.Length > 0)
                    {
                        (found ??= []).Add(new PiiMatch(name, match.Index, match.Length));
                    }
                }
            }
            catch (RegexMatchTimeoutException)
            {
                // That exception carries the searched text, so it does not go on.
                throw new TimeoutException("The pattern '" + name + "' took longer than 10 seconds for one text.");
            }
        }

        return found ?? (IReadOnlyList<PiiMatch>)[];
    }
}
