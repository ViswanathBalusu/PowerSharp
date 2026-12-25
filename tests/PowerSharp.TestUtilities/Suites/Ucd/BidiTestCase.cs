// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Suites.Ucd;

/// <summary>A line of <c>BidiTest.txt</c>: bidi classes, and the levels and the order that UAX #9 gives them for each paragraph direction of the line.</summary>
/// <param name="Line">The line number in the file, from 1.</param>
/// <param name="Classes">The short names of the values of Bidi_Class, for example <c>AL</c>.</param>
/// <param name="ParagraphDirections">The paragraph directions that the case is for: 1 automatic, 2 left to right, 4 right to left.</param>
/// <param name="Levels">The level of each class after rule L1; <see langword="null"/> for one that rule X9 removes.</param>
/// <param name="VisualOrder">The indexes of the classes from left to right, without those that rule X9 removes.</param>
public sealed record BidiTestCase(int Line, IReadOnlyList<string> Classes, int ParagraphDirections, IReadOnlyList<int?> Levels, IReadOnlyList<int> VisualOrder);

/// <summary>A line of <c>BidiCharacterTest.txt</c>: a text and what UAX #9 makes of it.</summary>
/// <param name="Line">The line number in the file, from 1.</param>
/// <param name="CodePoints">The code points of the text.</param>
/// <param name="ParagraphDirection">The paragraph direction: 0 left to right, 1 right to left, 2 automatic (rules P2 and P3).</param>
/// <param name="ParagraphLevel">The resolved paragraph level.</param>
/// <param name="Levels">The level of each code point; <see langword="null"/> for one that rule X9 removes.</param>
/// <param name="VisualOrder">The indexes of the code points from left to right, without those that rule X9 removes.</param>
public sealed record BidiCharacterTestCase(int Line, IReadOnlyList<int> CodePoints, int ParagraphDirection, int ParagraphLevel, IReadOnlyList<int?> Levels, IReadOnlyList<int> VisualOrder)
{
    /// <summary>Gets the text.</summary>
    public string Text => string.Concat(CodePoints.Select(char.ConvertFromUtf32));
}
