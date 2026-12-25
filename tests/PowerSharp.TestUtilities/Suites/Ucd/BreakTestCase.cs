// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Suites.Ucd;

/// <summary>
/// A line of <c>LineBreakTest.txt</c>, <c>GraphemeBreakTest.txt</c>, <c>WordBreakTest.txt</c> or <c>SentenceBreakTest.txt</c>: a text and where it can be divided. In the
/// files U+00F7 stands at a boundary and U+00D7 where there is none.
/// </summary>
/// <param name="Line">The line number in the file, from 1.</param>
/// <param name="Text">The text.</param>
/// <param name="Boundaries">The UTF-16 indexes of the boundaries, with the start (0) and the end of the text where the file marks them as such.</param>
/// <param name="Comment">The comment of the line, which names the characters and the rules.</param>
public sealed record BreakTestCase(int Line, string Text, IReadOnlyList<int> Boundaries, string Comment);
