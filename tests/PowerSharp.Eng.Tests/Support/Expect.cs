// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.Tests.Support;

/// <summary>Assertions on sequences of text that print the actual lines when they differ.</summary>
internal static class Expect
{
    /// <summary>Asserts that <paramref name="actual"/> equals <paramref name="expected"/> in order (no expected items: it is empty).</summary>
    public static void Sequence(IEnumerable<string> actual, params string[] expected)
    {
        string[] actualArray = [.. actual];
        CollectionAssert.AreEqual(expected, actualArray, "actual:" + Environment.NewLine + string.Join(Environment.NewLine, actualArray));
    }
}
