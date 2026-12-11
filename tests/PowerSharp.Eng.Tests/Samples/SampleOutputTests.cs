// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Samples;

namespace PowerSharp.Eng.Tests.Samples;

/// <summary>The comparison of the standard output of a sample with its <c>*.expected.txt</c> transcript.</summary>
[TestClass]
public sealed class SampleOutputTests
{
    private static string? Compare(string expected, string actual)
    {
        return SampleOutput.FirstDifference(expected, actual, "Demo.expected.txt", "standard output of Demo.csproj");
    }

    [TestMethod]
    [DataRow("a\r\nb\r\n", "a\nb\n")]
    [DataRow("a\rb\r", "a\nb")]
    [DataRow("a\nb", "a\nb\n\n\n")]
    [DataRow("a\nb\n", "a\r\nb   \t\r\n\r\n")]
    [DataRow("", "\r\n")]
    [DataRow("", "")]
    public void Compare_IgnoresLineEndingsAndWhitespaceAtTheEndOfTheText(string expected, string actual)
    {
        Assert.IsNull(Compare(expected, actual));
        Assert.IsNull(Compare(actual, expected));
    }

    [TestMethod]
    public void Normalize_ConvertsLineEndingsAndTrimsTheEndOnly()
    {
        Assert.AreEqual("  a \nb", SampleOutput.Normalize("  a \r\nb\r\n \t\r\n"));
    }

    [TestMethod]
    [DataRow("a\nb", "a\nb x")]
    [DataRow("a\nb", "a \nb")]
    [DataRow("a\nb", " a\nb")]
    [DataRow("a\n\nb", "a\nb")]
    [DataRow("a\tb", "a b")]
    public void Compare_TreatsWhitespaceInsideTheTextAsSignificant(string expected, string actual)
    {
        Assert.IsNotNull(Compare(expected, actual));
    }

    [TestMethod]
    public void FirstDifference_IsAUnifiedStyleHunkWithContext()
    {
        string? difference = Compare("one\ntwo\nthree\nfour\nfive\nsix\n", "one\ntwo\nthree\nfour\nFIVE\nsix\n");

        const string Expected =
            "--- Demo.expected.txt\n"
            + "+++ standard output of Demo.csproj\n"
            + "@@ line 5: expected 6 lines, actual 6 lines @@\n"
            + " two\n"
            + " three\n"
            + " four\n"
            + "-five\n"
            + "+FIVE";
        Assert.AreEqual(Expected, difference);
    }

    [TestMethod]
    public void FirstDifference_ReportsOnlyTheFirstOfSeveralDifferences()
    {
        string? difference = Compare("a\nb\nc\n", "a\nX\nY\n");

        Assert.IsNotNull(difference);
        StringAssert.Contains(difference, "@@ line 2:", StringComparison.Ordinal);
        StringAssert.Contains(difference, "-b", StringComparison.Ordinal);
        StringAssert.Contains(difference, "+X", StringComparison.Ordinal);
        Assert.DoesNotContain("+Y", difference, StringComparison.Ordinal);
    }

    [TestMethod]
    public void FirstDifference_WhenTheActualOutputEndsEarly_ShowsTheMissingExpectedLine()
    {
        string? difference = Compare("a\nb\nc", "a\nb");

        Assert.AreEqual(
            "--- Demo.expected.txt\n+++ standard output of Demo.csproj\n@@ line 3: expected 3 lines, actual 2 lines @@\n a\n b\n-c",
            difference);
    }

    [TestMethod]
    public void FirstDifference_WhenTheActualOutputHasExtraLines_ShowsTheFirstExtraLine()
    {
        string? difference = Compare("a", "a\nb\nc");

        Assert.AreEqual(
            "--- Demo.expected.txt\n+++ standard output of Demo.csproj\n@@ line 2: expected 1 lines, actual 3 lines @@\n a\n+b",
            difference);
    }

    [TestMethod]
    public void FirstDifference_WhenTheActualOutputIsEmpty_ShowsTheFirstExpectedLine()
    {
        string? difference = Compare("hello\n", string.Empty);

        Assert.AreEqual(
            "--- Demo.expected.txt\n+++ standard output of Demo.csproj\n@@ line 1: expected 1 lines, actual 0 lines @@\n-hello",
            difference);
    }

    [TestMethod]
    public void FirstDifference_ExplainsALineThatDiffersOnlyInTrailingWhitespace()
    {
        string? difference = Compare("a\nb\nc", "a\nb \nc");

        Assert.IsNotNull(difference);
        StringAssert.Contains(difference, "whitespace at the end of the line", StringComparison.Ordinal);
    }

    [TestMethod]
    public void FirstDifference_ShowsTabsAndControlCharactersAsEscapes()
    {
        string? difference = Compare("a\tb", "a\u0001b");

        Assert.IsNotNull(difference);
        StringAssert.Contains(difference, "-a\\tb", StringComparison.Ordinal);
        StringAssert.Contains(difference, "+a\\x01b", StringComparison.Ordinal);
    }
}
