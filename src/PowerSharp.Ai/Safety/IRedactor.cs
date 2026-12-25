// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Ai;

/// <summary>Finds what must not leave the program (spec 39 section 6 rule SAF4, FR-AIS-203). <see cref="PatternRedactor"/> is the built-in one.</summary>
/// <remarks>
/// The library puts a placeholder such as <c>[EMAIL_1]</c> in the place of each match before a text goes to a client, and puts the match back where the placeholder is in the answer. Images are
/// not searched. An implementation has to be safe for several threads.
/// </remarks>
public interface IRedactor
{
    /// <summary>Finds what to replace in a text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The matches, in any order. Where two overlap, the one that begins first counts, and of two with the same begin the longer one.</returns>
    IReadOnlyList<RedactionMatch> Find(string text);
}

/// <summary>A part of a text that must not leave the program.</summary>
/// <param name="Start">Where it begins.</param>
/// <param name="Length">How many characters it has, at least one.</param>
/// <param name="Kind">What it is, in capital letters, digits and underscores, such as <c>EMAIL</c>. The model sees it.</param>
public readonly record struct RedactionMatch(int Start, int Length, string Kind);
