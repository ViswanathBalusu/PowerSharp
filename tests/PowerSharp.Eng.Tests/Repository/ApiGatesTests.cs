// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Repository;

/// <summary>
/// T01.02.02, T01.02.03, T01.03.01: the build gates of library projects. Banned APIs (RS0030), trim and AOT
/// analysis (IL2xxx, IL3xxx) and the public API baseline (RS0016, RS0017) fail the build of a library, and
/// every entry of eng/BannedSymbols.txt resolves to a real symbol (FR-ARC-080, NFR-ARC-001, IR-ARC-004).
/// </summary>
[TestClass]
[DoNotParallelize] // The builds of the fixtures share the output of the repository analyzers.
public sealed partial class ApiGatesTests
{
    // Libraries under src/ whose kind is "analyzer" (src/Directory.Build.props): Roslyn components without a public API baseline.
    private static readonly string[] s_analyzerProjects = ["PowerSharp.Generators", "PowerSharp.Migration.Analyzers"];

    [GeneratedRegex(@"(?<file>[^\\/\r\n(]+\.cs)\((?<line>\d+),\d+\): (?<severity>warning|error) (?<id>[A-Z]+\d+): (?<message>[^\r\n]*)", RegexOptions.CultureInvariant)]
    private static partial Regex DiagnosticPattern();

    [GeneratedRegex(@"// E:(?<id>\S+)", RegexOptions.CultureInvariant)]
    private static partial Regex ProbeTagPattern();

    private static ProcessResult Build(string fixture, params string[] extraArguments)
    {
        string project = Path.Combine(RepoPaths.Fixtures, fixture, fixture + ".csproj");
        List<string> arguments = ["build", project, "-c", "Release", "-nologo", "-v:minimal", "-nodeReuse:false", "--no-incremental"];
        arguments.AddRange(extraArguments);
        return ProcessRunner.Dotnet(arguments, RepoPaths.Fixtures);
    }

    [TestMethod]
    [Timeout(PackableRepository.SlowTimeout)] // It runs the SDK, which takes most of the default limit on a busy machine.
    public void BannedSymbols_EveryEntryIsReportedAsRs0030OnItsProbeLine()
    {
        ProcessResult result = Build("BannedApiProbe");
        Assert.AreEqual(0, result.ExitCode, "the probe only produces warnings" + Environment.NewLine + result.AllOutput);

        Dictionary<int, List<string>> byLine = [];
        foreach (Match match in DiagnosticPattern().Matches(result.AllOutput))
        {
            if (match.Groups["file"].Value != "Probe.cs" || match.Groups["id"].Value != "RS0030")
            {
                continue;
            }

            int line = int.Parse(match.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture);
            if (!byLine.TryGetValue(line, out List<string>? messages))
            {
                messages = [];
                byLine[line] = messages;
            }

            messages.Add(match.Groups["message"].Value);
        }

        string[] probe = File.ReadAllLines(Path.Combine(RepoPaths.Fixtures, "BannedApiProbe", "Probe.cs"));
        Dictionary<string, List<int>> linesById = [];
        for (int i = 0; i < probe.Length; i++)
        {
            Match tag = ProbeTagPattern().Match(probe[i]);
            if (tag.Success)
            {
                string id = tag.Groups["id"].Value;
                int hash = id.LastIndexOf('#');
                if (hash > 0 && char.IsDigit(id[hash + 1]))
                {
                    id = id[..hash];
                }

                if (!linesById.TryGetValue(id, out List<int>? lines))
                {
                    lines = [];
                    linesById[id] = lines;
                }

                lines.Add(i + 1);
            }
        }

        List<string> problems = [];
        HashSet<string> entryIds = [];
        foreach (string entry in ReadEntries())
        {
            int separator = entry.IndexOf(';', StringComparison.Ordinal);
            string id = separator < 0 ? entry : entry[..separator];
            string reason = separator < 0 ? string.Empty : entry[(separator + 1)..];
            if (!entryIds.Add(id))
            {
                problems.Add("duplicate entry " + id);
            }

            if (!linesById.TryGetValue(id, out List<int>? lines))
            {
                problems.Add("no probe line for " + id + " (add one use tagged '// E:" + id + "' to Fixtures/BannedApiProbe/Probe.cs)");
                continue;
            }

            foreach (int line in lines)
            {
                if (!byLine.TryGetValue(line, out List<string>? messages) || !messages.Any(message => message.Contains(reason, StringComparison.Ordinal)))
                {
                    problems.Add("no RS0030 with the reason of " + id + " on Probe.cs line " + line.ToString(System.Globalization.CultureInfo.InvariantCulture) + " (does the ID resolve?)");
                }
            }
        }

        foreach (string id in linesById.Keys)
        {
            if (!entryIds.Contains(id))
            {
                problems.Add("probe line tagged " + id + " has no entry in eng/BannedSymbols.txt");
            }
        }

        for (int i = 0; i < probe.Length; i++)
        {
            if (probe[i].Contains("NOT-BANNED", StringComparison.Ordinal) && byLine.ContainsKey(i + 1))
            {
                problems.Add("Probe.cs line " + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " is tagged NOT-BANNED but RS0030 was reported: " + byLine[i + 1][0]);
            }
        }

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
        StringAssert.DoesNotMatch(result.AllOutput, new Regex("RS0031", RegexOptions.CultureInvariant), "RS0031 means a symbol is listed twice");
    }

    [TestMethod]
    public void BannedSymbols_EveryEntryHasAKnownPrefixAndAReason()
    {
        List<string> problems = [];
        foreach (string entry in ReadEntries())
        {
            int separator = entry.IndexOf(';', StringComparison.Ordinal);
            if (separator < 0 || separator == entry.Length - 1)
            {
                problems.Add("no reason: " + entry);
            }

            if (entry.Length < 3 || !"TMPFN".Contains(entry[0], StringComparison.Ordinal) || entry[1] != ':')
            {
                problems.Add("not a documentation comment ID: " + entry);
            }
        }

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    [TestMethod]
    [Timeout(PackableRepository.SlowTimeout)] // It runs the SDK, which takes most of the default limit on a busy machine.
    public void BannedApi_InALibrary_FailsTheBuildWithRs0030_AndIsNotCheckedInATestProject()
    {
        ProcessResult library = Build("GateBannedApi");
        Assert.AreNotEqual(0, library.ExitCode, "a banned API in a library must fail the build");
        StringAssert.Contains(library.AllOutput, "error RS0030", StringComparison.Ordinal);
        StringAssert.Contains(library.AllOutput, "DateTime.UtcNow", StringComparison.Ordinal);

        ProcessResult test = Build("GateBannedApi", "-p:PowerSharpProjectKind=test");
        Assert.AreEqual(0, test.ExitCode, "test projects may use the APIs: " + test.AllOutput);
    }

    [TestMethod]
    [Timeout(PackableRepository.SlowTimeout)] // It runs the SDK, which takes most of the default limit on a busy machine.
    public void TrimUnsafeCall_InALibrary_FailsTheBuildWithIl2026AndIl3050()
    {
        ProcessResult result = Build("GateTrimAnalysis");
        Assert.AreNotEqual(0, result.ExitCode, "a trim-unsafe call in a library must fail the build");
        StringAssert.Contains(result.AllOutput, "error IL2026", StringComparison.Ordinal);
        StringAssert.Contains(result.AllOutput, "error IL3050", StringComparison.Ordinal);
    }

    [TestMethod]
    [Timeout(PackableRepository.SlowTimeout)] // It runs the SDK, which takes most of the default limit on a busy machine.
    public void CultureSensitiveCall_InALibrary_FailsTheBuildWithEveryCultureRule()
    {
        ProcessResult result = Build("GateCulture");

        Assert.AreNotEqual(0, result.ExitCode, result.AllOutput);
        foreach (string id in new[] { "CA1304", "CA1305", "CA1307", "CA1309", "CA1310" })
        {
            StringAssert.Contains(result.AllOutput, "error " + id, StringComparison.Ordinal);
        }
    }

    [TestMethod]
    [Timeout(PackableRepository.SlowTimeout)] // It runs the SDK, which takes most of the default limit on a busy machine.
    public void PublicApiBaseline_FailsTheBuildForAnUndeclaredMemberAndForARemovedOne()
    {
        ProcessResult result = Build("GatePublicApi");
        Assert.AreNotEqual(0, result.ExitCode, "an undeclared public member must fail the build");
        StringAssert.Contains(result.AllOutput, "error RS0016", StringComparison.Ordinal);
        StringAssert.Contains(result.AllOutput, "GatePublicApi.Undeclared", StringComparison.Ordinal);
        StringAssert.Contains(result.AllOutput, "error RS0017", StringComparison.Ordinal);
        StringAssert.Contains(result.AllOutput, "GatePublicApi.Removed.Run() -> void", StringComparison.Ordinal);
    }

    [TestMethod]
    [Timeout(PackableRepository.SlowTimeout)] // It runs the SDK, which takes most of the default limit on a busy machine.
    public void XmlDocGate_PublicMemberWithoutDocumentation_FailsTheBuildOfALibrary()
    {
        const string Severity = "dotnet_diagnostic.CS1591.severity = warning";
        CollectionAssert.Contains(File.ReadAllLines(RepoPaths.Combine("src", ".editorconfig")), Severity);
        CollectionAssert.Contains(File.ReadAllLines(Path.Combine(RepoPaths.Fixtures, "GateXmlDoc", ".editorconfig")), Severity);

        ProcessResult result = Build("GateXmlDoc");

        Assert.AreNotEqual(0, result.ExitCode, "a public member without documentation must fail the build");
        StringAssert.Contains(result.AllOutput, "error CS1591", StringComparison.Ordinal);
        StringAssert.Contains(result.AllOutput, "'Undocumented.Run()'", StringComparison.Ordinal);
    }

    [TestMethod]
    public void LibraryUnderSrc_WithoutPublicApiFiles_FailsThePolicyCheck()
    {
        using var repository = new SyntheticRepository();
        string project = repository.AddProject("src", "PowerSharp.NoApiFiles");
        string directory = Path.GetDirectoryName(project)!;
        File.Delete(Path.Combine(directory, "PublicAPI.Unshipped.txt"));

        ProcessResult missing = MSBuildRunner.Run(project, ["-t:PowerSharpCheckProjectPolicy"]);
        Assert.AreNotEqual(0, missing.ExitCode, missing.AllOutput);
        StringAssert.Contains(missing.AllOutput, "error PSBLD006", StringComparison.Ordinal);
        StringAssert.Contains(missing.AllOutput, "Project 'PowerSharp.NoApiFiles'", StringComparison.Ordinal);

        SyntheticRepository.AddPublicApiFiles(directory);
        ProcessResult present = MSBuildRunner.Run(project, ["-t:PowerSharpCheckProjectPolicy"]);
        Assert.AreEqual(0, present.ExitCode, present.AllOutput);
    }

    [TestMethod]
    public void EveryLibraryUnderSrc_HasBothPublicApiFilesStartingWithNullableEnable()
    {
        List<string> problems = [];
        foreach (string directory in Directory.EnumerateDirectories(RepoPaths.Combine("src")))
        {
            string name = Path.GetFileName(directory);
            if (!File.Exists(Path.Combine(directory, name + ".csproj")) || s_analyzerProjects.Contains(name))
            {
                continue;
            }

            foreach (string file in new[] { "PublicAPI.Shipped.txt", "PublicAPI.Unshipped.txt" })
            {
                string path = Path.Combine(directory, file);
                if (!File.Exists(path))
                {
                    problems.Add("missing: src/" + name + "/" + file);
                }
                else if (File.ReadLines(path).FirstOrDefault() != "#nullable enable")
                {
                    problems.Add("first line is not '#nullable enable': src/" + name + "/" + file);
                }
            }
        }

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    private static List<string> ReadEntries()
    {
        return [.. File.ReadAllLines(RepoPaths.Combine("eng", "BannedSymbols.txt"))
            .Select(static line => line.Trim())
            .Where(static line => line.Length > 0 && !line.StartsWith("//", StringComparison.Ordinal))];
    }
}
