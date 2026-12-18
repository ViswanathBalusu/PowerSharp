using System.Globalization;

namespace PowerSharp.SchemaGen;

/// <summary>Command-line front end of <c>PowerSharp.SchemaGen</c>.</summary>
internal static class Cli
{
    /// <summary>Exit code for success.</summary>
    public const int Success = 0;

    /// <summary>Exit code when the contracts or tables do not produce schemas.</summary>
    public const int Failed = 1;

    /// <summary>Exit code for a usage error.</summary>
    public const int UsageError = 2;

    /// <summary>Exit code of <c>generate --check</c> when the schemas on disk differ from a fresh generation (FR-AIX-201).</summary>
    public const int Drift = 3;

    private const string Usage = """
        PowerSharp.SchemaGen: generates the JSON schemas of the agent interface (spec 38 section 11, S38.10).

        Usage:
          PowerSharp.SchemaGen generate [--out <dir>]            write the schema documents
          PowerSharp.SchemaGen generate --check [--out <dir>]    write nothing; fail when the directory differs from a fresh generation
          PowerSharp.SchemaGen help

        Options:
          --out <dir>   output directory (default: schemas/agent below the nearest ancestor of the working directory that holds PowerSharp.slnx)
          --check       compare instead of write (FR-AIX-201, CI): a generated schema that is missing or differs, a schema file that no contract
                        produces and no hand-written schema lists, and a missing hand-written schema are all drift

        Exit codes: 0 success, 1 the contracts or constraint tables do not produce schemas (nothing is written), 2 usage error,
        3 drift found by --check.
        """;

    /// <summary>Runs the tool.</summary>
    /// <param name="args">Command-line arguments.</param>
    /// <param name="input">What to generate.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="workingDirectory">The directory used to find the repository root.</param>
    /// <returns>The process exit code.</returns>
    public static int Run(string[] args, SchemaInput input, TextWriter output, TextWriter error, string workingDirectory)
    {
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
        {
            (args.Length == 0 ? error : output).WriteLine(Usage);
            return args.Length == 0 ? UsageError : Success;
        }

        if (args[0] != "generate")
        {
            error.WriteLine("unknown command '" + args[0] + "'");
            error.WriteLine(Usage);
            return UsageError;
        }

        string? directory = null;
        bool check = false;
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] == "--out" && i + 1 < args.Length)
            {
                directory = Path.GetFullPath(args[++i], workingDirectory);
            }
            else if (args[i] == "--check")
            {
                check = true;
            }
            else
            {
                error.WriteLine("unknown or incomplete option '" + args[i] + "'");
                return UsageError;
            }
        }

        directory ??= FindDefaultDirectory(workingDirectory);
        if (directory is null)
        {
            error.WriteLine("no PowerSharp.slnx above '" + workingDirectory + "'; pass --out <dir>");
            return UsageError;
        }

        IReadOnlyList<SchemaDocument> documents;
        try
        {
            documents = SchemaGenerator.Generate(input);
        }
        catch (SchemaGenException exception)
        {
            error.WriteLine("The schemas cannot be generated:");
            error.WriteLine(exception.Message);
            return Failed;
        }

        if (check)
        {
            IReadOnlyList<string> drift = SchemaChecker.Check(documents, input.HandWritten, directory);
            if (drift.Count > 0)
            {
                error.WriteLine("The schemas in " + directory + " are out of date (FR-AIX-201):");
                foreach (string problem in drift)
                {
                    error.WriteLine("  " + problem);
                }

                error.WriteLine("Regenerate them with: dotnet run --project tools/PowerSharp.SchemaGen -c Release -- generate");
                return Drift;
            }

            output.WriteLine(
                "The schemas in " + directory + " are up to date: " + documents.Count.ToString(CultureInfo.InvariantCulture) + " generated, "
                + input.HandWritten.Count.ToString(CultureInfo.InvariantCulture) + " hand-written.");
            return Success;
        }

        SchemaWriter.Write(documents, directory);
        foreach (SchemaDocument document in documents)
        {
            output.WriteLine(document.Path + "  " + document.Id);
        }

        return Success;
    }

    private static string? FindDefaultDirectory(string start)
    {
        DirectoryInfo? directory = new(Path.GetFullPath(start));
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return Path.Combine(directory.FullName, "schemas", "agent");
            }

            directory = directory.Parent;
        }

        return null;
    }
}
