using System.Globalization;

namespace PowerSharp.MigrationMap;

/// <summary>Command-line front end of <c>powersharp-migration-map</c>.</summary>
internal static class Cli
{
    /// <summary>Exit code for success.</summary>
    public const int Success = 0;

    /// <summary>Exit code when the run has findings: a missing or extra coverage row, a schema violation or drift.</summary>
    public const int FindingsReported = 1;

    /// <summary>Exit code for a usage error.</summary>
    public const int UsageError = 2;

    private const string Usage = """
        powersharp-migration-map: generates the Aspose.Slides migration map (spec 37, S37.05).

        Usage:
          powersharp-migration-map generate [options]   write api-map.json and the Markdown pages
          powersharp-migration-map check [options]      generate in memory; fail on findings or when the files on disk differ
          powersharp-migration-map help

        Options (defaults are relative to the repository root):
          --root <dir>            repository root (default: the nearest ancestor of the working directory with docs/spec)
          --catalog <file>        research catalog (docs/research/aspose-slides-inspection/api-surface.json)
          --spec <dir>            spec chapters (docs/spec)
          --facade-scope <file>   facade scope (docs/migration/facade-scope.md; optional)
          --schema <file>         api-map schema (schemas/compat/api-map.schema.json)
          --out <dir>             output directory (docs/migration/aspose-slides)

        Exit codes: 0 success, 1 findings (generate then writes nothing), 2 usage error.
        """;

    /// <summary>Runs the tool.</summary>
    /// <param name="args">Command-line arguments.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="workingDirectory">The directory used to discover the repository root.</param>
    /// <returns>The process exit code.</returns>
    public static int Run(string[] args, TextWriter output, TextWriter error, string workingDirectory)
    {
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
        {
            (args.Length == 0 ? error : output).WriteLine(Usage);
            return args.Length == 0 ? UsageError : Success;
        }

        string command = args[0];
        if (command is not ("generate" or "check"))
        {
            error.WriteLine(FormattableString.Invariant($"unknown command '{command}'"));
            error.WriteLine(Usage);
            return UsageError;
        }

        if (!TryParseOptions(args, workingDirectory, out GeneratorOptions? options, out string? problem))
        {
            error.WriteLine(problem);
            return UsageError;
        }

        GenerationResult result = Generator.Generate(options);
        if (result.Findings.Count > 0)
        {
            return Report(result.Findings, error);
        }

        if (command == "check")
        {
            IReadOnlyList<Finding> drift = Generator.CheckDrift(options, result.Files);
            if (drift.Count > 0)
            {
                return Report(drift, error);
            }
        }
        else
        {
            Generator.Write(options, result.Files);
        }

        output.WriteLine(Summary(result, command));
        return Success;
    }

    private static string Summary(GenerationResult result, string command)
    {
        IReadOnlyList<MapEntry> entries = result.Map!.Entries;
        int Count(MappingStatus status)
        {
            return entries.Count(e => e.Status == status);
        }

        string verb = command == "check" ? "up to date" : "written";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"api-map {verb}: {entries.Count} types (mapped {Count(MappingStatus.Mapped)}, partial {Count(MappingStatus.Partial)}, outOfScope {Count(MappingStatus.OutOfScope)}, notApplicable {Count(MappingStatus.NotApplicable)}); {result.Files.Count} files");
    }

    private static int Report(IReadOnlyList<Finding> findings, TextWriter error)
    {
        foreach (Finding finding in findings)
        {
            error.WriteLine(finding.ToString());
        }

        error.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{findings.Count} finding(s)."));
        return FindingsReported;
    }

    private static bool TryParseOptions(string[] args, string workingDirectory, out GeneratorOptions options, out string problem)
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal);
        for (int i = 1; i < args.Length; i++)
        {
            string name = args[i];
            if (name is not ("--root" or "--catalog" or "--spec" or "--facade-scope" or "--schema" or "--out"))
            {
                options = null!;
                problem = FormattableString.Invariant($"unknown option '{name}'");
                return false;
            }

            if (i + 1 >= args.Length)
            {
                options = null!;
                problem = FormattableString.Invariant($"option '{name}' needs a value");
                return false;
            }

            values[name] = Path.GetFullPath(args[++i], workingDirectory);
        }

        string? root = values.TryGetValue("--root", out string? given) ? given : Discover(workingDirectory);
        if (root is null)
        {
            options = null!;
            problem = "no repository root found (a directory with docs/spec above the working directory); pass --root";
            return false;
        }

        var defaults = GeneratorOptions.ForRoot(root);
        options = defaults with
        {
            CatalogPath = values.GetValueOrDefault("--catalog", defaults.CatalogPath),
            SpecDirectory = values.GetValueOrDefault("--spec", defaults.SpecDirectory),
            FacadeScopePath = values.GetValueOrDefault("--facade-scope", defaults.FacadeScopePath),
            SchemaPath = values.GetValueOrDefault("--schema", defaults.SchemaPath),
            OutputDirectory = values.GetValueOrDefault("--out", defaults.OutputDirectory),
        };
        problem = string.Empty;
        return true;
    }

    private static string? Discover(string start)
    {
        DirectoryInfo? directory = new(Path.GetFullPath(start));
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "docs", "spec", "README.md")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return null;
    }
}
