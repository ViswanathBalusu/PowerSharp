// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Text.Tests.Shaping.Expectations;

/// <summary>
/// The shaping expectations (T12.22.03 to T12.22.05, TR-LYT-004): what an independent OpenType implementation makes of the texts in the .tsv files of this directory,
/// with the openly licensed fonts of the font corpus. README.md describes the files.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-LYT-004")]
public sealed class ShapingExpectationTests
{
    public static IEnumerable<object[]> FileNames => Directory.EnumerateFiles(ShapingExpectationRunner.Directory, "*.tsv").Select(static path => new object[] { Path.GetFileName(path) });

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(FileNames))]
    public void File_EveryExpectationHolds(string fileName)
    {
        ShapingExpectationReport report = ShapingExpectationRunner.Run(fileName);

        Assert.IsEmpty(report.Differences, report.ToString());
    }

    [TestMethod]
    public void Files_HoldTwoThousandExpectationsOfTheListedScripts()
    {
        ShapingExpectation[] all = [.. FileNames.Select(static file => (string)file[0]).SelectMany(static file =>
            ShapingExpectationRunner.Parse(file, File.ReadLines(Path.Combine(ShapingExpectationRunner.Directory, file))))];

        Assert.IsGreaterThanOrEqualTo(2000, all.Length);
        string[] scripts = ["Latn", "Grek", "Cyrl", "Arab", "Hebr", "Deva", "Beng", "Guru", "Gujr", "Taml", "Telu", "Knda", "Mlym", "Thai", "Laoo", "Khmr", "Mymr", "Tibt", "Hang", "Hani"];
        CollectionAssert.IsSubsetOf(scripts, all.Select(static row => row.Script).Distinct().ToArray());
        CollectionAssert.AllItemsAreUnique(all.Select(static row => row.Script + row.Direction + ShapingExpectationRunner.KeyOf(row)).ToArray());
    }

    // The runner finds a wrong expectation and says which glyph differs and how.
    [TestMethod]
    public void Run_WrongExpectation_IsReportedWithTheGlyph()
    {
        ShapingExpectationReport report = ShapingExpectationRunner.Run("x.tsv", ["# comment", Row("0061 0062", "1=0+1|2=1+2")], []);

        Assert.HasCount(1, report.Differences);
        StringAssert.Contains(report.ToString(), "x.tsv: 0 of 1 shaping expectations hold", StringComparison.Ordinal);
        StringAssert.Contains(report.ToString(), "line 2, a note: noto-sans-regular.ttf Latn en ltr - 0061 0062", StringComparison.Ordinal);
        StringAssert.Contains(report.ToString(), "! glyph 0: expected 1=0+1", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Run_KnownDifference_DoesNotFailUntilItHolds()
    {
        string actual = string.Join('|', ShapingExpectationRunner.Shape(ShapingExpectationRunner.Parse("x.tsv", [Row("0061", "1=0+1")]).Single()));
        string[] known = ["## a reason", "x.tsv\tnoto-sans-regular.ttf\ten\t-\t0061"];

        ShapingExpectationReport differs = ShapingExpectationRunner.Run("x.tsv", [Row("0061", "1=0+1")], known);
        ShapingExpectationReport holds = ShapingExpectationRunner.Run("x.tsv", [Row("0061", actual)], known);
        ShapingExpectationReport missing = ShapingExpectationRunner.Run("x.tsv", [Row("0062", "1=0+1")], known);

        Assert.AreEqual((1, 0), (differs.Known, differs.Differences.Count));
        StringAssert.Contains(holds.Differences.Single(), "remove the entry", StringComparison.Ordinal);
        StringAssert.Contains(missing.Differences[^1], "is no case of the file", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("noto-sans-regular.ttf\tLatn\ten\tltr\t-\t0061\t1=0+1", DisplayName = "a field is missing")]
    [DataRow("noto-sans-regular.ttf\tLatn\ten\tltr\t-\t0061 | 0062\t1=0+1\tnote", DisplayName = "context on one side only")]
    [DataRow("noto-sans-regular.ttf\tLatn\ten\tltr\t-\t0061\t\tnote", DisplayName = "no expectation")]
    public void Parse_RowWithoutTheFormat_NamesTheLine(string row)
    {
        FormatException exception = Assert.ThrowsExactly<FormatException>(() => ShapingExpectationRunner.Parse("x.tsv", ["# comment", row]).ToArray());

        StringAssert.StartsWith(exception.Message, "x.tsv(2)", StringComparison.Ordinal);
    }

    private static string Row(string codes, string expected)
    {
        return $"noto-sans-regular.ttf\tLatn\ten\tltr\t-\t{codes}\t{expected}\ta note";
    }
}
