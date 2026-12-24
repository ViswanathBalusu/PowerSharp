using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace PowerSharp.SpecTool;

/// <summary>Command-line front end of <c>powersharp-spec</c>.</summary>
internal static class Cli
{
    /// <summary>Exit code for success.</summary>
    public const int Success = 0;

    /// <summary>Exit code when a rule reports an error.</summary>
    public const int ValidationFailed = 1;

    /// <summary>Exit code for bad arguments or unreadable inputs.</summary>
    public const int UsageError = 2;

    private const string Usage = """
        Usage: powersharp-spec [--root <dir>] <command>

        Commands:
          spec validate               Check requirement rows in docs/spec (ID pattern, area code, uniqueness,
                                      five columns, priority, milestone, verify letters, RFC 2119 keyword) and
                                      that every ECMA-, ISO, ISO/IEC, ISO/CIE and [MS- citation in docs/spec
                                      (chapters and ADRs) matches a key of docs/standards/README.md; warns (OQ001)
                                      when an open question of a chapter has no D- link and is not marked decided
                                      or resolved, and fails (OQ002) on a D- number that docs/decisions.md lacks.
          spec coverage [--missing]   Check that every inventoried Aspose.Slides type is named in a chapter
                                      coverage matrix; --missing lists the uncovered types.
          backlog validate [files]    Check the epic files in docs/backlog (format, fields, IDs, dependencies,
                                      citations, overrides, cycles, readiness deadlocks, milestone inversions).
                                      With files, only findings in those files are reported.
          backlog ready [--top N]     List ready tasks ordered by milestone, priority and ID.
          backlog status              Regenerate docs/backlog/STATUS.md and docs/backlog/index.json.
          help                        Show this text.
          --version                   Show the version.

        Options:
          --root <dir>   Repository root. Default: the nearest ancestor of the current directory that holds
                         docs/spec/README.md and docs/backlog.

        Running it as the local tool of .config/dotnet-tools.json:
          dotnet pack tools/PowerSharp.SpecTool -c Release -o artifacts/tools -p:Version=0.1.0
          dotnet tool restore --configfile tools/PowerSharp.SpecTool/tool-restore.nuget.config
          dotnet tool run powersharp-spec backlog ready --top 10
        NuGet caches version 0.1.0 after the first restore; after changing the tool, delete
        ~/.nuget/packages/powersharp.spectool before packing and restoring again, or run it from source
        (always current):
          dotnet run --project tools/PowerSharp.SpecTool -c Release -- backlog ready --top 10

        Exit codes: 0 clean, 1 rule errors, 2 usage or input errors.
        """;

    /// <summary>Runs the tool.</summary>
    /// <param name="args">Arguments.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="currentDirectory">Directory used to discover the repository root.</param>
    /// <returns>The exit code.</returns>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error, string currentDirectory)
    {
        List<string> positional = [];
        string? root = null;
        bool missing = false;
        int? top = null;
        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--root":
                    if (i + 1 >= args.Count)
                    {
                        return Fail(error, "--root needs a directory");
                    }

                    root = args[++i];
                    break;
                case "--missing":
                    missing = true;
                    break;
                case "--top":
                    if (i + 1 >= args.Count || !int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int count) || count < 1)
                    {
                        return Fail(error, "--top needs a positive number");
                    }

                    top = count;
                    i++;
                    break;
                case "--version":
                    output.WriteLine("powersharp-spec " + typeof(Cli).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);
                    return Success;
                case "-h" or "--help":
                    positional.Insert(0, "help");
                    break;
                default:
                    if (arg.StartsWith("--", StringComparison.Ordinal))
                    {
                        return Fail(error, FormattableString.Invariant($"unknown option '{arg}'"));
                    }

                    positional.Add(arg);
                    break;
            }
        }

        if (positional.Count == 0 || positional[0] == "help")
        {
            output.WriteLine(Usage);
            return positional.Count == 0 ? UsageError : Success;
        }

        string command = positional.Count >= 2 ? positional[0] + " " + positional[1] : positional[0];
        List<string> operands = [.. positional.Skip(2)];
        bool optionsValid = command switch
        {
            "spec coverage" => top is null && operands.Count == 0,
            "backlog ready" => !missing && operands.Count == 0,
            "backlog validate" => !missing && top is null,
            "spec validate" or "backlog status" => !missing && top is null && operands.Count == 0,
            _ => false,
        };
        if (!optionsValid)
        {
            return Fail(error, FormattableString.Invariant($"unknown command or arguments: '{string.Join(' ', positional)}'"));
        }

        RepositoryLayout? layout = root is null ? RepositoryLayout.Discover(currentDirectory) : new RepositoryLayout(Path.GetFullPath(root, currentDirectory));
        if (layout is null || !layout.IsValid)
        {
            return Fail(error, "repository root not found: no docs/spec/README.md and docs/backlog (use --root)");
        }

        try
        {
            return command switch
            {
                "spec validate" => SpecValidate(layout, output),
                "spec coverage" => SpecCoverage(layout, missing, output, error),
                "backlog validate" => BacklogValidate(layout, operands, currentDirectory, output, error),
                "backlog ready" => BacklogReady(layout, top, output),
                _ => BacklogStatus(layout, output),
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            return Fail(error, ex.Message);
        }
    }

    private static int SpecValidate(RepositoryLayout layout, TextWriter output)
    {
        SpecDocument spec = SpecParser.Load(layout);
        Citations.Check(layout, spec.Diagnostics);
        OpenQuestions.Check(layout, spec, spec.Diagnostics);
        int errors = Report(spec.Diagnostics.Sorted(), output);
        int warnings = spec.Diagnostics.WarningCount;
        string warningText = warnings == 0 ? string.Empty : FormattableString.Invariant($", {warnings} warnings");
        output.WriteLine(FormattableString.Invariant(
            $"spec validate: {spec.Chapters.Count} chapters, {spec.RequirementRowCount} requirement rows, {errors} errors{warningText}."));
        return errors == 0 ? Success : ValidationFailed;
    }

    private static int SpecCoverage(RepositoryLayout layout, bool listMissing, TextWriter output, TextWriter error)
    {
        if (!File.Exists(layout.InventoryPath))
        {
            return Fail(error, FormattableString.Invariant($"inventory not found: {layout.Relative(layout.InventoryPath)}"));
        }

        SpecDocument spec = SpecParser.Load(layout);
        CoverageResult result = Coverage.Analyze(spec, Coverage.LoadInventory(layout.InventoryPath));
        int errors = Report(result.Diagnostics.Sorted(), output);
        if (listMissing)
        {
            foreach (string name in result.Missing)
            {
                output.WriteLine("missing: " + name);
            }
        }

        string percent = result.InventoriedCount == 0
            ? "100"
            : (Math.Floor(result.CoveredCount * 1000m / result.InventoriedCount) / 10m).ToString("0.0", CultureInfo.InvariantCulture);
        output.WriteLine(FormattableString.Invariant(
            $"spec coverage: {result.InventoriedCount} inventoried types, {result.CoveredCount} covered ({percent}%), {result.Missing.Count} missing; {result.RowCount} coverage rows ({result.PowerSharpOnlyCount} PowerSharp-only), {errors} names not in the inventory."));
        if (result.Missing.Count > 0 && !listMissing)
        {
            output.WriteLine("Run with --missing to list the uncovered types.");
        }

        return errors == 0 && result.Missing.Count == 0 ? Success : ValidationFailed;
    }

    private static int BacklogValidate(RepositoryLayout layout, IReadOnlyList<string> files, string currentDirectory, TextWriter output, TextWriter error)
    {
        List<string> full = [];
        foreach (string file in files)
        {
            string path = Path.GetFullPath(file, currentDirectory);
            if (!File.Exists(path))
            {
                return Fail(error, FormattableString.Invariant($"file not found: {file}"));
            }

            full.Add(path);
        }

        string backlogDirectory = Path.TrimEndingDirectorySeparator(layout.BacklogDirectory);
        IEnumerable<string> extra = full.Where(p => !string.Equals(Path.GetDirectoryName(p), backlogDirectory, StringComparison.OrdinalIgnoreCase));
        Backlog backlog = BacklogParser.Load(layout, extra);
        SpecDocument spec = SpecParser.Load(layout);
        DiagnosticBag diagnostics = BacklogValidator.Validate(layout, backlog, spec);
        IReadOnlyList<Diagnostic> findings = diagnostics.Sorted();
        if (full.Count > 0)
        {
            HashSet<string> selected = new(full.Select(layout.Relative), StringComparer.OrdinalIgnoreCase);
            findings = [.. findings.Where(d => selected.Contains(d.File))];
        }

        int errors = Report(findings, output);
        output.WriteLine(FormattableString.Invariant(
            $"backlog validate: {backlog.Epics.Count} epics, {backlog.Stories.Count} stories, {backlog.Tasks.Count} tasks, {errors} errors."));
        return errors == 0 ? Success : ValidationFailed;
    }

    private static int BacklogReady(RepositoryLayout layout, int? top, TextWriter output)
    {
        Backlog backlog = BacklogParser.Load(layout);
        IReadOnlyList<BacklogItem> ready = DependencyAnalysis.ReadyTasks(backlog);
        foreach (BacklogItem task in top is null ? ready : ready.Take(top.Value))
        {
            output.WriteLine(StatusReport.FormatReadyTask(task));
        }

        if (ready.Count == 0)
        {
            output.WriteLine("No task is ready.");
        }

        return Success;
    }

    private static int BacklogStatus(RepositoryLayout layout, TextWriter output)
    {
        Backlog backlog = BacklogParser.Load(layout);
        SpecDocument spec = SpecParser.Load(layout);
        StatusReport.Write(layout, backlog, spec);
        output.WriteLine(FormattableString.Invariant(
            $"backlog status: wrote {layout.Relative(layout.StatusPath)} and {layout.Relative(layout.IndexPath)} ({backlog.Epics.Count} epics, {backlog.Stories.Count} stories, {backlog.Tasks.Count} tasks)."));
        return Success;
    }

    private static int Report(IReadOnlyList<Diagnostic> findings, TextWriter output)
    {
        foreach (Diagnostic finding in findings)
        {
            output.WriteLine(finding.ToString());
        }

        return findings.Count(d => d.Severity == Severity.Error);
    }

    private static int Fail(TextWriter error, string message)
    {
        error.WriteLine("powersharp-spec: " + message);
        return UsageError;
    }
}
