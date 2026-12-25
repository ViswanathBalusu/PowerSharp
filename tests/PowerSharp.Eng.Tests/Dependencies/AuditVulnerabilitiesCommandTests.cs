// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Dependencies;

/// <summary>T35.11.06, NFR-NFR-182: <c>powersharp-eng audit-vulnerabilities</c> fails on a planted high or critical vulnerability.</summary>
[TestClass]
public sealed partial class AuditVulnerabilitiesCommandTests
{
    private const string Advisory = "https://github.com/advisories/GHSA-test-test-test";

    [GeneratedRegex(@"<NuGetAuditSuppress\s+Include=""(?<url>[^""]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex SuppressPattern();

    private static string Report(string severity, string kind = "transitivePackages")
    {
        return $$"""
            { "version": 1, "projects": [
              { "path": "a.csproj" },
              { "path": "b.csproj", "frameworks": [ { "framework": "net10.0", "{{kind}}": [
                { "id": "Planted.Package", "resolvedVersion": "1.0.0", "vulnerabilities": [ { "severity": "{{severity}}", "advisoryurl": "{{Advisory}}" } ] } ] } ] } ] }
            """;
    }

    private static string AllowList(string expires, string package = "Planted.Package")
    {
        return $$"""{ "entries": [ { "package": "{{package}}", "advisory": "{{Advisory}}", "reason": "Test only.", "expires": "{{expires}}" } ] }""";
    }

    private static (int ExitCode, string Output, string Error) Run(string report, string allowList = """{ "entries": [] }""")
    {
        using TempFolder folder = new();
        folder.Write("report.json", report);
        folder.Write("allow.json", allowList);
        using StringWriter output = new();
        using StringWriter error = new();
        int exitCode = CommandDispatcher.CreateDefault().Run(
            ["audit-vulnerabilities", folder.Combine("report.json"), "--allowlist", folder.Combine("allow.json"), "--today", "2027-01-01"], output, error);
        return (exitCode, output.ToString(), error.ToString());
    }

    [TestMethod]
    [DataRow("High", "topLevelPackages")]
    [DataRow("Critical", "transitivePackages")]
    [DataRow("Unheard-of", "transitivePackages")]
    public void Run_PlantedSevereVulnerability_Fails(string severity, string kind)
    {
        (int exitCode, _, string error) = Run(Report(severity, kind));

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(error, $"Planted.Package 1.0.0: {severity} {Advisory}", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("Low")]
    [DataRow("Moderate")]
    public void Run_MinorVulnerability_IsANote(string severity)
    {
        (int exitCode, string output, _) = Run(Report(severity));

        Assert.AreEqual(0, exitCode);
        StringAssert.Contains(output, "note: Planted.Package 1.0.0: " + severity, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Run_AcceptedVulnerability_PassesUntilTheEntryExpires()
    {
        Assert.AreEqual(0, Run(Report("High"), AllowList("2027-01-01")).ExitCode);

        (int exitCode, _, string error) = Run(Report("High"), AllowList("2026-12-31"));
        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(error, "expired on 2026-12-31", StringComparison.Ordinal);

        Assert.AreEqual(1, Run(Report("High"), AllowList("2027-06-30", "Other.Package")).ExitCode, "an entry accepts one package only");
    }

    [TestMethod]
    [DataRow("""{ "version": 1, "projects": [] }""", 1)]
    [DataRow("""{ "version": 1, "problems": [ { "level": "error", "text": "not restored" } ], "projects": [ { "path": "a.csproj" } ] }""", 1)]
    [DataRow("""{ "version": 1 }""", 2)]
    [DataRow("error: something went wrong", 2)]
    public void Run_IncompleteOrUnreadableReport_DoesNotPass(string report, int expected)
    {
        Assert.AreEqual(expected, Run(report).ExitCode);
    }

    [TestMethod]
    public void Repository_TheAllowListAndTheSuppressedAdvisoriesOfTheRestoreAreTheSame()
    {
        string[] accepted = [.. AuditVulnerabilitiesCommand.ParseAllowList(File.ReadAllText(RepoPaths.Combine("eng", "vulnerability-allowlist.json")))
            .Select(static entry => entry.Advisory).Distinct().Order(StringComparer.Ordinal)];
        string props = File.ReadAllText(RepoPaths.Combine("Directory.Build.props"));
        string[] suppressed = [.. SuppressPattern().Matches(props).Select(static match => match.Groups["url"].Value).Order(StringComparer.Ordinal)];

        Assert.AreSequenceEqual(accepted, suppressed);
        StringAssert.Contains(props, "<NuGetAuditMode>all</NuGetAuditMode>", StringComparison.Ordinal);
        StringAssert.Contains(props, "<TreatWarningsAsErrors>true</TreatWarningsAsErrors>", StringComparison.Ordinal);
    }
}
