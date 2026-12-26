// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Text.Layout;

/// <summary>How the places are chosen where the lines of a paragraph end (chapter 12 section 6.11, FR-LYT-194, FR-LYT-196).</summary>
[Experimental("PSEXP002")]
public enum LineBreakingMode
{
    /// <summary>Every line takes as much text as fits, as PowerPoint does.</summary>
    Greedy = 0,

    /// <summary>
    /// The lines of a paragraph are chosen together, so that their lengths, or the word spaces of justified text, differ as little as possible (the
    /// total-fit method of Knuth and Plass). No word is hyphenated, and a paragraph never gets more lines than with <see cref="Greedy"/>. The lines
    /// are not those of PowerPoint: use it for output that is not opened there again, such as PDF.
    /// </summary>
    Optimal = 1,
}
