using System.Text.Json;
using PowerSharp.Flaky;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.Flaky;

/// <summary>Tests of the command line of <c>powersharp-flaky</c> (T36.12.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FlakyCliTests
{
    private static string Fixture(params string[] parts)
    {
        return Path.Combine([AppContext.BaseDirectory, "Fixtures", "Trx", .. parts]);
    }

    private static (int Exit, string Output, string Error) Run(Func<IReadOnlyList<string>, int>? dotnet, params string[] args)
    {
        using StringWriter output = new();
        using StringWriter error = new();
        int exit = FlakyCli.Run(args, output, error, dotnet ?? (_ => throw new InvalidOperationException("dotnet must not run")));
        return (exit, output.ToString(), error.ToString());
    }

    [TestMethod]
    [Requirement("FR-TST-463")]
    public void Record_TestFailedOnBothAttempts_ExitsWithOneAndNamesIt()
    {
        using TestTempDirectory temp = new();

        (int exit, string output, string error) = Run(null, "record", "--attempt", Fixture("attempt1"), "--attempt", Fixture("attempt2"), "--out", temp.GetPath("o", "outcomes.json"), "--run-id", "9");

        Assert.AreEqual(FlakyCli.TestsFailed, exit, error);
        StringAssert.Contains(output, "failed: PowerSharp.Alpha.Tests PowerSharp.Alpha.Tests.Parsing.ReaderTests.AlwaysFails");
        StringAssert.Contains(output, "flaky: PowerSharp.Alpha.Tests PowerSharp.Alpha.Tests.Parsing.ReaderTests.Flaky_Timing");
        StringAssert.Contains(output, "outcomes: 11 tests, 7 passed, 2 failed, 1 flaky, 1 skipped");
        using var document = JsonDocument.Parse(File.ReadAllText(temp.GetPath("o", "outcomes.json")));
        Assert.AreEqual("9", document.RootElement.GetProperty("run").GetProperty("id").GetString());
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void Record_OnlyFlakyTests_ExitsWithZeroAndWritesTheSummary()
    {
        using TestTempDirectory temp = new();
        TrxFiles.Write(temp.GetPath("a1"), "S.Tests", FakeTest.Pass("Ok"), FakeTest.Fail("Wobbly"));
        TrxFiles.Write(temp.GetPath("a2"), "S.Tests", FakeTest.Pass("Wobbly"));

        (int exit, _, string error) = Run(null, "record", "--attempt", temp.GetPath("a1"), "--attempt", temp.GetPath("a2"), "--summary", temp.GetPath("flaky.md"));

        Assert.AreEqual(0, exit, error);
        StringAssert.Contains(File.ReadAllText(temp.GetPath("flaky.md")), "Tests.Sample.Wobbly");
    }

    [TestMethod]
    [Requirement("FR-TST-463")]
    public void Record_SingleAttemptWithFailure_Fails()
    {
        using TestTempDirectory temp = new();
        TrxFiles.Write(temp.Path, "S.Tests", FakeTest.Fail("Broken"));

        Assert.AreEqual(1, Run(null, "record", "--attempt", temp.Path).Exit);
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void Record_SameInputTwice_WritesTheSameFile()
    {
        using TestTempDirectory temp = new();

        Run(null, "record", "--attempt", Fixture("attempt1"), "--attempt", Fixture("attempt2"), "--out", temp.GetPath("a.json"));
        Run(null, "record", "--attempt", Fixture("attempt1"), "--attempt", Fixture("attempt2"), "--out", temp.GetPath("b.json"));

        Assert.AreEqual(File.ReadAllText(temp.GetPath("a.json")), File.ReadAllText(temp.GetPath("b.json")));
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void Run_ArgumentsAfterTheSeparatorGoToDotnetTest()
    {
        using TestTempDirectory temp = new();
        List<IReadOnlyList<string>> calls = [];

        (int exit, _, string error) = Run(
            arguments =>
            {
                calls.Add(arguments);
                TrxFiles.Write(arguments[arguments.ToList().IndexOf("--results-directory") + 1], "S.Tests", FakeTest.Pass("Ok"));
                return 0;
            },
            "run",
            "--results",
            temp.GetPath("r"),
            "--commit",
            "c0ffee",
            "--",
            "--solution",
            "PowerSharp.slnx",
            "-c",
            "Release");

        Assert.AreEqual(0, exit, error);
        Assert.HasCount(1, calls);
        CollectionAssert.AreEqual(new[] { "test", "--solution", "PowerSharp.slnx", "-c", "Release", "--results-directory", temp.GetPath("r", "attempt1") }, calls[0].ToArray());
        using var document = JsonDocument.Parse(File.ReadAllText(temp.GetPath("r", "outcomes.json")));
        Assert.AreEqual("c0ffee", document.RootElement.GetProperty("run").GetProperty("commit").GetString());
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void UsageErrors_ExitWithTwo()
    {
        using TestTempDirectory temp = new();
        string broken = temp.WriteAllText("broken/B_net10.0_x64.trx", "<nope");

        Assert.AreEqual(2, Run(null).Exit, "no command");
        Assert.AreEqual(2, Run(null, "nope").Exit, "unknown command");
        Assert.AreEqual(2, Run(null, "record").Exit, "record without --attempt");
        Assert.AreEqual(2, Run(null, "record", "--attempt", Fixture("attempt1"), "--results", "x").Exit, "--results belongs to run");
        Assert.AreEqual(2, Run(null, "run", "--attempt", "x").Exit, "--attempt belongs to record");
        Assert.AreEqual(2, Run(null, "record", "--attempt", Fixture("attempt1"), "--").Exit, "-- belongs to run");
        Assert.AreEqual(2, Run(null, "record", "--attempt").Exit, "option without a value");
        Assert.AreEqual(2, Run(null, "run", "--max-retry", "many").Exit, "bad number");
        Assert.AreEqual(2, Run(null, "record", "--attempt", Path.GetDirectoryName(broken)!).Exit, "malformed TRX");
        Assert.AreEqual(2, Run(null, "record", "--attempt", temp.GetPath("missing")).Exit, "missing path");
        Assert.AreEqual(2, Run(null, "record", "--attempt", temp.Path).Exit, "no results");
    }

    [TestMethod]
    [Requirement("FR-TST-460")]
    public void Help_PrintsTheUsageAndSucceeds()
    {
        (int exit, string output, _) = Run(null, "help");

        Assert.AreEqual(0, exit);
        StringAssert.Contains(output, "retry each failed test once");
    }
}
