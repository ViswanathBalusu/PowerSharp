using System.Globalization;
using System.Text;
using PowerSharp.SpecTool;

namespace PowerSharp.Coverage;

/// <summary>Command-line front end of <c>powersharp-coverage</c>.</summary>
internal static class CoverageCli
{
    /// <summary>Exit code for success.</summary>
    public const int Success = 0;

    /// <summary>Exit code when the gate fails or a requested check of the requirement report fails.</summary>
    public const int GateFailed = 1;

    /// <summary>Exit code for bad arguments or unreadable inputs.</summary>
    public const int UsageError = 2;

    /// <summary>The default path of the targets, relative to the working directory.</summary>
    public const string DefaultTargets = "eng/coverage-targets.json";

    private const string Usage = """
        Usage: powersharp-coverage <command> [options]

        Commands:
          gate           Compare the per-assembly coverage of a test run with the targets and with the base branch (FR-TST-441, FR-TST-442).
          requirements   Report the tests of every requirement and the P0 requirements without tests (FR-TST-443, FR-TST-012).
          help           Show this text.

        gate options:
          --coverage <xml|dir>    Cobertura report of the run, or a directory searched for *.cobertura.xml (repeatable, at least one).
                                  Reports of several test projects are merged per assembly (dotnet test -p:PowerSharpCoverage=true
                                  writes <Project>.cobertura.xml for each test project).
          --targets <file>        The targets. Default: eng/coverage-targets.json.
          --milestone <Mn>        The milestone of the project, for example M3. Default: currentMilestone of the targets file.
                                  Missed targets are errors from enforcedFrom of the file (M7) on and warnings before.
          --base <xml|dir>        Cobertura reports of the base branch (repeatable). Turns on the comparison of FR-TST-442: an assembly
                                  that the pull request touches must not lose more than maxDropPoints (0.5) points of line coverage.
          --changed <file>        The changed files of the pull request (git diff --name-only or --name-status). Only the assemblies
                                  they touch are compared with the base: src/<Assembly>/ and tests/<Assembly>.Tests/ touch <Assembly>.
                                  Without it every assembly is compared.
          --pr-description <file> The pull-request description. A line 'Coverage-Justification: <reason>' justifies a drop.
          --markdown <file>       Write the Markdown job summary.
          --json <file>           Write the result as JSON (powersharp-coverage-gate/1).

        requirements options:
          --tests <dll|dir>       A compiled test assembly, or a directory searched for *.Tests.dll (repeatable, at least one).
          --pattern <glob>        The file pattern for directories. Default: *.Tests.dll.
          --root <dir>            The repository whose docs/spec is read. Default: found upwards from the working directory.
          --due-by <Mn>           List only the P0 requirements whose first milestone is Mn or earlier.
          --max-listed <n>        P0 requirements listed in the Markdown. Default: 500 (the JSON lists all).
          --detail                Also list the tests of every covered requirement in the Markdown.
          --title <text>          Heading of the Markdown. Default: Requirement coverage.
          --markdown <file>       Write the Markdown report.
          --json <file>           Write the report as JSON (powersharp-requirement-coverage/1).
          --fail-on-unknown       Exit with 1 when a test names an ID that the spec does not define.
          --fail-on-p0-gaps       Exit with 1 when a P0 requirement (due by --due-by) has no test.
          The requirement report is informational by default: FR-TST-443 asks for a report, the nightly job publishes it.

        Both reports are deterministic: the same inputs give byte-identical files.

        Run from source:
          dotnet run --project tools/coverage -c Release -- gate --coverage artifacts/coverage --base artifacts/coverage-base --changed changed.txt --markdown artifacts/coverage-gate.md
          dotnet run --project tools/coverage -c Release -- requirements --tests tests --markdown artifacts/requirements.md --json artifacts/requirements.json

        Exit codes: 0 success, 1 the gate failed (or a --fail-on option applies), 2 usage or input errors.
        """;

    /// <summary>Runs the tool.</summary>
    /// <param name="args">Arguments.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="workingDirectory">The directory that relative defaults are resolved against.</param>
    /// <returns>The exit code.</returns>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error, string workingDirectory)
    {
        if (args.Count == 0 || args[0] is "help" or "--help" or "-h")
        {
            (args.Count == 0 ? error : output).Write(Usage + "\n");
            return args.Count == 0 ? UsageError : Success;
        }

        try
        {
            return args[0] switch
            {
                "gate" => RunGate(args, output, error, workingDirectory),
                "requirements" => RunRequirements(args, output, error, workingDirectory),
                _ => Fail(error, $"unknown command '{args[0]}'. Run 'powersharp-coverage help'"),
            };
        }
        catch (Exception ex) when (ex is CoverageFormatException or CoverageTargetsException or AssemblyFormatException or UsageException or IOException or UnauthorizedAccessException)
        {
            return Fail(error, ex.Message);
        }
    }

    private static int RunGate(IReadOnlyList<string> args, TextWriter output, TextWriter error, string workingDirectory)
    {
        var options = Options.Parse(args, valueOptions: ["--coverage", "--targets", "--milestone", "--base", "--changed", "--pr-description", "--markdown", "--json"], flags: []);
        List<string> coverage = options.All("--coverage");
        if (coverage.Count == 0)
        {
            throw new UsageException("--coverage is required");
        }

        string targetsPath = Path.GetFullPath(options.Single("--targets") ?? DefaultTargets, workingDirectory);
        var targets = CoverageTargets.Load(targetsPath);
        int milestone = targets.CurrentMilestone;
        if (options.Single("--milestone") is { } milestoneText)
        {
            milestone = Milestones.Start(milestoneText) ?? throw new UsageException("--milestone needs a milestone such as M3");
        }

        IReadOnlyList<AssemblyCoverage> current = CoberturaReport.Read(coverage.Select(p => Path.GetFullPath(p, workingDirectory)));
        List<string> baselinePaths = options.All("--base");
        IReadOnlyList<AssemblyCoverage>? baseline = baselinePaths.Count == 0 ? null : CoberturaReport.Read(baselinePaths.Select(p => Path.GetFullPath(p, workingDirectory)));

        IReadOnlySet<string>? touched = null;
        if (options.Single("--changed") is { } changedPath)
        {
            touched = CoverageGate.ReadTouchedAssemblies(ReadAllLines(Path.GetFullPath(changedPath, workingDirectory), "--changed"));
        }

        string? justification = null;
        if (options.Single("--pr-description") is { } descriptionPath)
        {
            justification = CoverageGate.ReadJustification(string.Join('\n', ReadAllLines(Path.GetFullPath(descriptionPath, workingDirectory), "--pr-description")));
        }

        GateResult result = CoverageGate.Evaluate(current, targets, new GateOptions(milestone, baseline, touched, justification));
        if (options.Single("--markdown") is { } markdown)
        {
            WriteFile(Path.GetFullPath(markdown, workingDirectory), CoverageGate.RenderMarkdown(result, targets));
            output.Write($"coverage gate: wrote {markdown}\n");
        }

        if (options.Single("--json") is { } json)
        {
            WriteFile(Path.GetFullPath(json, workingDirectory), CoverageGate.RenderJson(result, targets));
            output.Write($"coverage gate: wrote {json}\n");
        }

        foreach (GateFinding finding in result.Findings.Where(f => f.Severity != FindingSeverity.Info))
        {
            output.Write($"{finding.Severity.ToString().ToLowerInvariant()}: {finding.Message}\n");
        }

        output.Write($"coverage gate: {result.Assemblies.Count.ToString(CultureInfo.InvariantCulture)} assemblies, "
            + $"{result.Count(FindingSeverity.Error).ToString(CultureInfo.InvariantCulture)} errors, {result.Count(FindingSeverity.Warning).ToString(CultureInfo.InvariantCulture)} warnings; "
            + $"targets {(result.Enforced ? "enforced" : "reported only")} at M{result.Milestone.ToString(CultureInfo.InvariantCulture)}\n");
        return result.Passed ? Success : GateFailed;
    }

    private static int RunRequirements(IReadOnlyList<string> args, TextWriter output, TextWriter error, string workingDirectory)
    {
        var options = Options.Parse(
            args,
            valueOptions: ["--tests", "--pattern", "--root", "--due-by", "--max-listed", "--title", "--markdown", "--json"],
            flags: ["--detail", "--fail-on-unknown", "--fail-on-p0-gaps"]);
        List<string> tests = options.All("--tests");
        if (tests.Count == 0)
        {
            throw new UsageException("--tests is required");
        }

        int? dueBy = null;
        if (options.Single("--due-by") is { } dueText)
        {
            dueBy = Milestones.Start(dueText) ?? throw new UsageException("--due-by needs a milestone such as M3");
        }

        int maxListed = RequirementCoverage.DefaultMaxListed;
        if (options.Single("--max-listed") is { } maxText && !int.TryParse(maxText, NumberStyles.None, CultureInfo.InvariantCulture, out maxListed))
        {
            throw new UsageException("--max-listed needs a number");
        }

        RepositoryLayout? layout = options.Single("--root") is { } rootText
            ? new RepositoryLayout(Path.GetFullPath(rootText, workingDirectory))
            : RepositoryLayout.Discover(workingDirectory);
        if (layout is null || !layout.IsValid)
        {
            throw new UsageException("no repository with docs/spec/README.md and docs/backlog was found; give --root");
        }

        SpecDocument spec = SpecParser.Load(layout);
        if (spec.Requirements.Count == 0)
        {
            throw new UsageException($"{layout.Relative(layout.SpecDirectory)} has no requirement rows");
        }

        IReadOnlyList<string> assemblyPaths = RequirementScanner.FindAssemblies(tests.Select(p => Path.GetFullPath(p, workingDirectory)), options.Single("--pattern") ?? "*.Tests.dll");
        if (assemblyPaths.Count == 0)
        {
            throw new UsageException("no test assembly was found in the --tests paths");
        }

        List<ScannedTest> scanned = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        int testCount = 0;
        foreach (string path in assemblyPaths)
        {
            AssemblyScan scan = RequirementScanner.Scan(path);
            if (!seen.Add(scan.Assembly))
            {
                continue; // another build of the same assembly, for example the culture-matrix copy
            }

            scanned.AddRange(scan.Tests);
            testCount += scan.TestCount;
        }

        RequirementCoverageReport report = RequirementCoverage.Build(spec.Requirements, scanned, seen.Count, testCount);
        string title = options.Single("--title") ?? "Requirement coverage";
        if (options.Single("--markdown") is { } markdown)
        {
            WriteFile(Path.GetFullPath(markdown, workingDirectory), RequirementCoverage.RenderMarkdown(report, title, dueBy, maxListed, options.Has("--detail")));
            output.Write($"requirements: wrote {markdown}\n");
        }

        if (options.Single("--json") is { } json)
        {
            WriteFile(Path.GetFullPath(json, workingDirectory), RequirementCoverage.RenderJson(report, dueBy));
            output.Write($"requirements: wrote {json}\n");
        }

        IReadOnlyList<RequirementEntry> gaps = report.P0WithoutTests(dueBy);
        output.Write($"requirements: {report.Covered.ToString(CultureInfo.InvariantCulture)} of {report.Entries.Count.ToString(CultureInfo.InvariantCulture)} have tests, "
            + $"{gaps.Count.ToString(CultureInfo.InvariantCulture)} P0 without tests, {report.Unknown.Count.ToString(CultureInfo.InvariantCulture)} unknown IDs "
            + $"({report.TestsWithRequirements.ToString(CultureInfo.InvariantCulture)} of {report.TestsScanned.ToString(CultureInfo.InvariantCulture)} tests in {report.AssembliesScanned.ToString(CultureInfo.InvariantCulture)} assemblies name a requirement)\n");

        bool failed = false;
        if (options.Has("--fail-on-unknown") && report.Unknown.Count > 0)
        {
            foreach (UnknownRequirement unknown in report.Unknown)
            {
                error.Write($"powersharp-coverage: {unknown.Id} is not defined in the spec (named by {unknown.Tests[0].Name})\n");
            }

            failed = true;
        }

        if (options.Has("--fail-on-p0-gaps") && gaps.Count > 0)
        {
            error.Write($"powersharp-coverage: {gaps.Count.ToString(CultureInfo.InvariantCulture)} P0 requirements have no test, the first is {gaps[0].Requirement.Id}\n");
            failed = true;
        }

        return failed ? GateFailed : Success;
    }

    private static string[] ReadAllLines(string path, string option)
    {
        return File.Exists(path) ? File.ReadAllLines(path) : throw new UsageException($"the {option} file '{path}' does not exist");
    }

    private static void WriteFile(string path, string text)
    {
        string? directory = Path.GetDirectoryName(path);
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static int Fail(TextWriter error, string message)
    {
        error.Write($"powersharp-coverage: {message}\n");
        return UsageError;
    }

    /// <summary>A mistake in the arguments.</summary>
    private sealed class UsageException : Exception
    {
        public UsageException(string message)
            : base(message)
        {
        }

        public UsageException()
        {
        }

        public UsageException(string message, Exception inner)
            : base(message, inner)
        {
        }
    }

    /// <summary>The parsed options of a command.</summary>
    private sealed class Options
    {
        private readonly Dictionary<string, List<string>> _values = new(StringComparer.Ordinal);
        private readonly HashSet<string> _flags = new(StringComparer.Ordinal);

        public static Options Parse(IReadOnlyList<string> args, string[] valueOptions, string[] flags)
        {
            Options options = new();
            for (int i = 1; i < args.Count; i++)
            {
                string option = args[i];
                if (Array.IndexOf(flags, option) >= 0)
                {
                    options._flags.Add(option);
                    continue;
                }

                if (Array.IndexOf(valueOptions, option) < 0)
                {
                    throw new UsageException($"unknown option '{option}'");
                }

                if (i + 1 >= args.Count)
                {
                    throw new UsageException($"{option} needs a value");
                }

                if (!options._values.TryGetValue(option, out List<string>? list))
                {
                    list = [];
                    options._values.Add(option, list);
                }

                list.Add(args[++i]);
            }

            return options;
        }

        public List<string> All(string option)
        {
            return _values.TryGetValue(option, out List<string>? list) ? list : [];
        }

        public string? Single(string option)
        {
            return _values.TryGetValue(option, out List<string>? list) ? list[^1] : null;
        }

        public bool Has(string flag)
        {
            return _flags.Contains(flag);
        }
    }
}
