using System.Globalization;

namespace PowerSharp.OutOfScope;

/// <summary>Command-line front end of <c>powersharp-out-of-scope</c>.</summary>
internal static class Cli
{
    /// <summary>Exit code for success.</summary>
    public const int Success = 0;

    /// <summary>Exit code when the run has findings: an invalid register, a rule violation or drift.</summary>
    public const int FindingsReported = 1;

    /// <summary>Exit code for a usage error.</summary>
    public const int UsageError = 2;

    private const string Usage = """
        powersharp-out-of-scope: generates the out-of-scope register page and the runtime alternatives table (spec 37, S37.01).

        Usage:
          powersharp-out-of-scope generate [options]   validate the register and write docs/out-of-scope.md and the runtime table
          powersharp-out-of-scope check [options]      validate and generate in memory; fail on findings or when the page or the table on disk differs
          powersharp-out-of-scope help

        Options (defaults are relative to the repository root):
          --root <dir>       repository root (default: the nearest ancestor of the working directory with docs/spec)
          --register <file>  register data (docs/out-of-scope/register.json)
          --schema <file>    register schema (schemas/compat/out-of-scope-register.schema.json)
          --spec <dir>       spec chapters, used to link alternatives (docs/spec)
          --page <file>      generated page (docs/out-of-scope.md)
          --table <file>     generated runtime table (src/PowerSharp/OutOfScope/OutOfScopeRegister.g.cs)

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

        if (!TryParseOptions(args, workingDirectory, out RegisterGenOptions? options, out string? problem))
        {
            error.WriteLine(problem);
            return UsageError;
        }

        GenerationResult result = RegisterGen.Generate(options);
        if (result.Findings.Count > 0)
        {
            return Report(result.Findings, error);
        }

        if (command == "check")
        {
            IReadOnlyList<Finding> drift = RegisterGen.CheckDrift(options, result.Files);
            if (drift.Count > 0)
            {
                return Report(drift, error);
            }
        }
        else
        {
            RegisterGen.Write(options, result.Files);
        }

        string verb = command == "check" ? "up to date" : "written";
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"out-of-scope register {verb}: {result.Register!.Items.Count} items; {result.Files.Count} files"));
        return Success;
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

    private static bool TryParseOptions(string[] args, string workingDirectory, out RegisterGenOptions options, out string problem)
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal);
        for (int i = 1; i < args.Length; i++)
        {
            string name = args[i];
            if (name is not ("--root" or "--register" or "--schema" or "--spec" or "--page" or "--table"))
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

        var defaults = RegisterGenOptions.ForRoot(root);
        options = defaults with
        {
            RegisterPath = values.GetValueOrDefault("--register", defaults.RegisterPath),
            SchemaPath = values.GetValueOrDefault("--schema", defaults.SchemaPath),
            SpecDirectory = values.GetValueOrDefault("--spec", defaults.SpecDirectory),
            PagePath = values.GetValueOrDefault("--page", defaults.PagePath),
            TablePath = values.GetValueOrDefault("--table", defaults.TablePath),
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
