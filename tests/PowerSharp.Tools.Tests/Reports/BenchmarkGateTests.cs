using PowerSharp.Reports;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.Reports;

/// <summary>Tests of <c>powersharp-reports benchmark-gate</c>, the 10% gate of the nightly SVG and EMF benchmarks (T29.17.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SVG-013")]
public sealed class BenchmarkGateTests
{
    private const string Night = "ChartLoadResult { Load = 00:00:01 }\n\nSvg PageExportResult { Slide = 00:00:00.0200000, SlideBytes = 1000, DeckAllocated = 5000 }\n";

    private static (int Exit, string Output, string Error, string Markdown) Run(string? previous, string current, params string[] more)
    {
        using TestTempDirectory temp = new();
        using StringWriter output = new() { NewLine = "\n" };
        using StringWriter error = new() { NewLine = "\n" };
        string previousPath = previous is null ? temp.GetPath("none.txt") : temp.WriteAllText("previous.txt", previous);
        string markdown = temp.GetPath("out", "gate.md");
        int exit = ReportsCli.Run(
            ["benchmark-gate", "--current", temp.WriteAllText("current.txt", current), "--previous", previousPath, "--benchmark", "Svg", "--markdown", markdown, .. more],
            output,
            error);
        return (exit, output.ToString(), error.ToString(), File.Exists(markdown) ? File.ReadAllText(markdown) : string.Empty);
    }

    [TestMethod]
    [DataRow("SlideBytes = 1000", "SlideBytes = 1101", "Svg.SlideBytes")]
    [DataRow("DeckAllocated = 5000", "DeckAllocated = 5501", "Svg.DeckAllocated")]
    public void SizeOrAllocation_AboveTheLimit_FailsTheNight(string before, string now, string name)
    {
        (int exit, string output, string error, string markdown) = Run(Night, Night.Replace(before, now, StringComparison.Ordinal));

        Assert.AreEqual(1, exit, error);
        StringAssert.Contains(output, "benchmark-gate: regression: " + name + "\n");
        StringAssert.Contains(markdown, "| " + name + " |");
        StringAssert.Contains(markdown, "**regression**");
    }

    [TestMethod]
    public void Growth_OfExactlyTheLimit_AndSmallerValues_Pass()
    {
        (int exit, string output, _, string markdown) = Run(
            Night,
            Night.Replace("SlideBytes = 1000", "SlideBytes = 1100", StringComparison.Ordinal).Replace("DeckAllocated = 5000", "DeckAllocated = 10", StringComparison.Ordinal));

        Assert.AreEqual(0, exit);
        StringAssert.Contains(output, "3 values, 0 regressions");
        StringAssert.Contains(markdown, "| Svg.SlideBytes | 1000 B | 1100 B | +10.0% | ok |");
    }

    [TestMethod]
    public void Time_AboveTheLimit_OnlyWarns()
    {
        (int exit, string output, _, string markdown) = Run(Night, Night.Replace("00:00:00.0200000", "00:00:00.0600000", StringComparison.Ordinal));

        Assert.AreEqual(0, exit);
        StringAssert.Contains(output, "benchmark-gate: warning: Svg.Slide\n");
        StringAssert.Contains(markdown, "| Svg.Slide | 20.0 ms | 60.0 ms | +200.0% | warning: slower |");
    }

    [TestMethod]
    public void Value_ThatIsNoLongerMeasured_FailsTheNight_AndANewOneDoesNot()
    {
        (int exit, _, _, string markdown) = Run(Night, Night.Replace("SlideBytes", "PageBytes", StringComparison.Ordinal));

        Assert.AreEqual(1, exit);
        StringAssert.Contains(markdown, "| Svg.SlideBytes | 1000 B | - | - | **missing** |");
        StringAssert.Contains(markdown, "| Svg.PageBytes | - | 1000 B | - | new |");
    }

    [TestMethod]
    public void NoPreviousNight_Passes_AndSaysSo()
    {
        (int exit, string output, _, string markdown) = Run(null, Night);

        Assert.AreEqual(0, exit);
        StringAssert.Contains(output, "no previous night");
        StringAssert.Contains(markdown, "nothing was compared");
    }

    [TestMethod]
    public void Limit_CanBeSet()
    {
        Assert.AreEqual(1, Run(Night, Night.Replace("SlideBytes = 1000", "SlideBytes = 1021", StringComparison.Ordinal), "--limit", "2").Exit);
    }

    [TestMethod]
    [DataRow("ChartLoadResult { Load = 00:00:01 }\n", "no benchmark 'Svg'")]
    [DataRow("Svg PageExportResult\n", "no values in braces")]
    [DataRow("Svg PageExportResult { SlideBytes = many }\n", "neither a time nor a number of bytes")]
    public void Results_ThatCannotBeRead_AreAnError(string current, string message)
    {
        (int exit, _, string error, _) = Run(Night, current);

        Assert.AreEqual(2, exit);
        StringAssert.Contains(error, message);
    }
}
