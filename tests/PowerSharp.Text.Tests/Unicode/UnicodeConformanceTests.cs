// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Tests.Unicode;

/// <summary>Every case of the Unicode conformance files passes (T12.22.02, TR-LYT-003).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-LYT-003")]
public sealed class UnicodeConformanceTests
{
    public TestContext TestContext { get; set; } = null!;

    // The numbers of cases keep a file that was cut off or is no longer understood from passing.
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-LYT-104")]
    [Requirement("FR-LYT-106")]
    [Requirement("FR-LYT-109")]
    [Requirement("FR-LYT-111")]
    [Requirement("FR-LYT-112")]
    [DataRow("BidiTest.txt", 700_000)]
    [DataRow("BidiCharacterTest.txt", 90_000)]
    [DataRow("LineBreakTest.txt", 19_000)]
    [DataRow("GraphemeBreakTest.txt", 766)]
    [DataRow("WordBreakTest.txt", 1944)]
    [DataRow("NormalizationTest.txt", 20_034)]
    [DataRow("emoji-test.txt", 4_500)]
    public void ConformanceFile_PassesCompletely(string fileName, int leastCases)
    {
        ConformanceReport report = ConformanceRunner.Run(fileName);

        TestContext.WriteLine(report.ToString());
        Assert.IsGreaterThanOrEqualTo(leastCases, report.Cases);
        Assert.AreEqual(report.Cases, report.Passed, report + Environment.NewLine + string.Join(Environment.NewLine, report.Failures));
    }

    [TestMethod]
    public void Files_AreThoseOfTheVersionOfTheLibrary()
    {
        Assert.HasCount(7, ConformanceRunner.FileNames);
        foreach (string name in ConformanceRunner.FileNames)
        {
            // The emoji file has the version without the last number in a line of its own.
            string stem = Path.GetFileNameWithoutExtension(name);
            string expected = name == "emoji-test.txt" ? "# Version: " + UnicodeData.UnicodeVersion.ToString(2) : "# " + stem + "-" + UnicodeData.UnicodeVersion + ".txt";
            Assert.IsTrue(File.ReadLines(ConformanceRunner.GetPath(name)).Take(20).Contains(expected), name);
        }
    }

    [TestMethod]
    [DataRow("BidiTest.txt", "@Levels: 1\n@Reorder: 0\nL; 7", 3, 0)]
    [DataRow("BidiCharacterTest.txt", "0061;0;0;1;0\n0061;0;0;0;0", 2, 1)]
    [DataRow("LineBreakTest.txt", "\u00D7 0061 \u00F7 0062 \u00F7 # wrong", 1, 0)]
    [DataRow("GraphemeBreakTest.txt", "\u00F7 000D \u00F7 000A \u00F7", 1, 0)]
    [DataRow("WordBreakTest.txt", "\u00F7 0061 \u00F7 0062 \u00F7\n\u00F7 0061 \u00D7 0062 \u00F7", 2, 1)]
    [DataRow("NormalizationTest.txt", "@Part0\n00E9;0065;0065 0301;00E9;0065 0301;", 1, 0)]
    [DataRow("emoji-test.txt", "0061 ; fully-qualified # a", 1, 0)]
    public void WrongCases_AreCountedAsFailures(string fileName, string lines, int cases, int passed)
    {
        ConformanceReport report = ConformanceRunner.Run(fileName, lines.Split('\n'));

        Assert.AreEqual((cases, passed, cases - passed), (report.Cases, report.Passed, report.Failures.Count));
    }
}
