// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Campaign;
using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the <c>gate</c> command of T36.23.04 (FR-TST-243): it reads the statistics of the nightly campaigns and the lists of open
/// reports that the workflow fetched, takes the registered targets from the registry, and refuses the release when evidence is missing.
/// The rules of the gate itself are tested in FuzzGateTests of PowerSharp.Tools.Tests.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FuzzGateCommandTests
{
    private const string NoReports = "[]";

    private static readonly DateTimeOffset s_night = new(2026, 12, 10, 6, 0, 0, TimeSpan.Zero);

    private static TargetRegistry Registry()
    {
        return new TargetRegistry().Register(new RecordingTarget("alpha")).Register(new RecordingTarget("beta"));
    }

    // The statistics folder: one night in which every named target ran for the given seconds.
    private static string WriteStatistics(TestTempDirectory temp, double alphaSeconds, double betaSeconds, int betaFindings = 0)
    {
        string folder = temp.GetPath("statistics");
        var statistics = new FuzzStatistics();
        FuzzTargetSample[] samples =
        [
            new("alpha", alphaSeconds, 1000, 10, 3, 5, 0, 0, null),
            new("beta", betaSeconds, 1000, 10, 3, 5, betaFindings, betaFindings, null),
        ];
        _ = statistics.Add(new FuzzRunStatistics(s_night.AddHours(-4), s_night, 1, "engine", "1.0", false, samples));
        statistics.Save(folder);
        return folder;
    }

    private static (int ExitCode, string Output, string Error) Invoke(params string[] args)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        int exitCode = Program.Run(args, output, error, Registry());
        return (exitCode, output.ToString(), error.ToString());
    }

    private static string[] Gate(string version, string statistics, string publicReports, string securityReports, params string[] extra)
    {
        return ["gate", "--version", version, "--statistics", statistics, "--open-public", publicReports, "--open-security", securityReports, .. extra];
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Gate_EveryTargetHas24HoursAndNothingIsOpen_Passes()
    {
        using var temp = new TestTempDirectory();
        string folder = WriteStatistics(temp, 86_400, 90_000);
        string issues = temp.WriteAllText("public.json", NoReports);
        string advisories = temp.WriteAllText("security.json", NoReports);

        (int exitCode, string output, string error) = Invoke(Gate("v1.0.0", folder, issues, advisories));

        Assert.AreEqual(Program.Success, exitCode, error + output);
        Assert.Contains("Result: passed.", output);
        Assert.Contains("| beta | 25.00 | 1 | 0 | 0 | ok |", output);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Gate_ATargetWithTooFewHours_Refuses()
    {
        using var temp = new TestTempDirectory();
        string folder = WriteStatistics(temp, 86_400, 3600);
        string issues = temp.WriteAllText("public.json", NoReports);
        string advisories = temp.WriteAllText("security.json", NoReports);

        (int exitCode, string output, _) = Invoke(Gate("1.0.0", folder, issues, advisories));

        Assert.AreEqual(FuzzGateCommand.Refused, exitCode);
        Assert.Contains("| beta | 1.00 | 1 | 0 | 0 | needs 23.00 more hours |", output);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    [Requirement("FR-TST-241")]
    public void Gate_OpenIssueAndOpenDraftAdvisory_Refuse_AndClosedOnesDoNot()
    {
        using var temp = new TestTempDirectory();
        string folder = WriteStatistics(temp, 86_400, 86_400);
        string issues = temp.WriteAllText("public.json", """[{"title":"[fuzz] alpha: DeterminismDifference (0123456789abcdef)"}]""");
        string advisories = temp.WriteAllText(
            "security.json",
            """
            [{"summary":"[fuzz] beta: WorkerCrash (fedcba9876543210)","state":"draft"},
             {"summary":"[fuzz] beta: StackOverflow (1111111111111111)","state":"published"},
             {"summary":"[fuzz] beta: WorkerCrash (2222222222222222)","state":"closed"}]
            """);

        (int exitCode, string output, _) = Invoke(Gate("1.0.0", folder, issues, advisories));

        Assert.AreEqual(FuzzGateCommand.Refused, exitCode);
        Assert.Contains("| alpha | 24.00 | 1 | 1 | 0 | 1 open finding(s) |", output);
        Assert.Contains("| beta | 24.00 | 1 | 1 | 0 | 1 open finding(s) |", output);
        Assert.DoesNotContain("fedcba9876543210", output, StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Gate_PreviewVersion_PassesWithoutLookingAtTheFiles_UnlessEnforced()
    {
        using var temp = new TestTempDirectory();
        string folder = temp.GetPath("missing");
        string reports = temp.GetPath("missing.json");

        (int skipped, string output, _) = Invoke(Gate("v1.0.0-rc.1", folder, reports, reports));
        (int enforced, _, string error) = Invoke(Gate("v1.0.0-rc.1", folder, reports, reports, "--enforce"));

        Assert.AreEqual(Program.Success, skipped);
        Assert.Contains("does not apply", output);
        Assert.AreEqual(Program.UsageError, enforced, "enforced, the missing statistics are an error");
        Assert.Contains("campaign-statistics.json", error);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Gate_EnforcedPreview_IsRefusedForMissingHours()
    {
        using var temp = new TestTempDirectory();
        string folder = WriteStatistics(temp, 3600, 3600);
        string reports = temp.WriteAllText("reports.json", NoReports);

        (int exitCode, _, _) = Invoke(Gate("v0.0.1-preview.1", folder, reports, reports, "--enforce"));

        Assert.AreEqual(FuzzGateCommand.Refused, exitCode);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Gate_FindingInTheLastNight_Refuses()
    {
        using var temp = new TestTempDirectory();
        string folder = WriteStatistics(temp, 86_400, 86_400, betaFindings: 1);
        string reports = temp.WriteAllText("reports.json", NoReports);

        (int exitCode, string output, _) = Invoke(Gate("1.2.0", folder, reports, reports));

        Assert.AreEqual(FuzzGateCommand.Refused, exitCode);
        Assert.Contains("1 finding(s) in the last run", output);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    [DataRow("")]
    [DataRow("  \n")]
    [DataRow("<html>rate limited</html>")]
    public void Gate_ReportListThatIsEmptyOrNotJson_IsAnErrorNotAPass(string content)
    {
        using var temp = new TestTempDirectory();
        string folder = WriteStatistics(temp, 86_400, 86_400);
        string good = temp.WriteAllText("good.json", NoReports);
        string bad = temp.WriteAllText("bad.json", content);

        (int exitCode, string output, string error) = Invoke(Gate("1.0.0", folder, good, bad));

        Assert.AreEqual(Program.UsageError, exitCode, output);
        Assert.Contains("bad.json", error);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Gate_MissingListOfReports_IsAnError()
    {
        using var temp = new TestTempDirectory();
        string folder = WriteStatistics(temp, 86_400, 86_400);
        string good = temp.WriteAllText("good.json", NoReports);

        (int exitCode, _, string error) = Invoke(Gate("1.0.0", folder, good, temp.GetPath("absent.json")));

        Assert.AreEqual(Program.UsageError, exitCode);
        Assert.Contains("absent.json", error);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Gate_DamagedStatistics_AreRefused()
    {
        using var temp = new TestTempDirectory();
        string folder = temp.GetPath("statistics");
        _ = Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, FuzzStatistics.FileName), "{ broken");
        string reports = temp.WriteAllText("reports.json", NoReports);

        (int exitCode, string output, _) = Invoke(Gate("1.0.0", folder, reports, reports));

        Assert.AreEqual(FuzzGateCommand.Refused, exitCode);
        Assert.Contains("could not be read", output);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    [DataRow("gate")]
    [DataRow("gate", "--version", "1.0.0")]
    [DataRow("gate", "--bogus", "1")]
    [DataRow("gate", "extra")]
    [DataRow("gate", "--version")]
    public void Gate_BadArguments_AreUsageErrors(params string[] args)
    {
        (int exitCode, _, string error) = Invoke(args);

        Assert.AreEqual(Program.UsageError, exitCode);
        Assert.Contains("PowerSharp.Fuzz:", error);
    }

    [TestMethod]
    [Requirement("FR-TST-243")]
    public void Gate_NotAVersion_IsAUsageError()
    {
        using var temp = new TestTempDirectory();
        string reports = temp.WriteAllText("reports.json", NoReports);

        (int exitCode, _, string error) = Invoke(Gate("latest", temp.Path, reports, reports));

        Assert.AreEqual(Program.UsageError, exitCode);
        Assert.Contains("semantic version", error);
    }

    [TestMethod]
    public void Help_DescribesTheGateCommand()
    {
        (int exitCode, string output, _) = Invoke("help");

        Assert.AreEqual(Program.Success, exitCode);
        Assert.Contains("gate ", output);
        Assert.Contains("--open-security <file>", output);
    }
}
