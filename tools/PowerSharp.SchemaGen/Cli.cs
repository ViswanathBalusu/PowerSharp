using System.Globalization;
using System.Text;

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

    /// <summary>Exit code of <c>generate --check</c> when the schemas or agent documents on disk differ from a fresh generation (FR-AIX-201).</summary>
    public const int Drift = 3;

    /// <summary>Exit code of <c>compat</c> when the schemas break the compatibility policy against the baseline (FR-AIX-202).</summary>
    public const int Incompatible = 4;

    private const string Usage = """
        PowerSharp.SchemaGen: generates the JSON schemas and the agent documents of the agent interface (spec 38 section 11, S38.10).

        Usage:
          PowerSharp.SchemaGen generate [--out <dir>] [--docs <dir>]            write the schema documents and the agent documents
          PowerSharp.SchemaGen generate --check [--out <dir>] [--docs <dir>]    write nothing; fail when the directories differ from a fresh generation
          PowerSharp.SchemaGen compat [--schemas <dir>] [--baseline <dir>]      fail when the schemas break the version policy against the previous release
          PowerSharp.SchemaGen help

        Options:
          --out <dir>        schema directory (default: schemas/agent below the nearest ancestor of the working directory that holds PowerSharp.slnx)
          --docs <dir>       docs directory for llms.txt, llms-full.txt, ai/export-requests.md and agents/schemas/README.md (default: docs below that ancestor; without
                             --docs the agent documents are skipped when --out is given). The references of the agent skill go to
                             agents/skills/powersharp/references next to it
          --check            compare instead of write (FR-AIX-201, CI): a generated file that is missing or differs, a schema file that no contract
                             produces and no hand-written schema lists, and a missing hand-written schema are all drift
          --schemas <dir>    the current schemas for compat (default: as --out)
          --baseline <dir>   the schemas of the previous release for compat (default: schemas/baseline/agent below that ancestor); without
                             the directory there is nothing to compare and compat succeeds (FR-AIX-202)

        Exit codes: 0 success, 1 the contracts, constraint tables or documents do not produce output (nothing is written), 2 usage error,
        3 drift found by --check, 4 compat found a schema change without the version increase that the policy requires.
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

        if (args[0] is not ("generate" or "compat"))
        {
            error.WriteLine("unknown command '" + args[0] + "'");
            error.WriteLine(Usage);
            return UsageError;
        }

        bool compat = args[0] == "compat";
        string? directory = null;
        string? docs = null;
        string? baseline = null;
        bool check = false;
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] == (compat ? "--schemas" : "--out") && i + 1 < args.Length)
            {
                directory = Path.GetFullPath(args[++i], workingDirectory);
            }
            else if (!compat && args[i] == "--docs" && i + 1 < args.Length)
            {
                docs = Path.GetFullPath(args[++i], workingDirectory);
            }
            else if (compat && args[i] == "--baseline" && i + 1 < args.Length)
            {
                baseline = Path.GetFullPath(args[++i], workingDirectory);
            }
            else if (!compat && args[i] == "--check")
            {
                check = true;
            }
            else
            {
                error.WriteLine("unknown or incomplete option '" + args[i] + "'");
                return UsageError;
            }
        }

        string? root = FindRoot(workingDirectory);
        bool defaultDirectory = directory is null;
        directory ??= root is null ? null : Path.Combine(root, "schemas", "agent");
        if (directory is null)
        {
            error.WriteLine("no PowerSharp.slnx above '" + workingDirectory + "'; pass " + (compat ? "--schemas" : "--out") + " <dir>");
            return UsageError;
        }

        if (compat)
        {
            baseline ??= root is null ? null : Path.Combine(root, "schemas", "baseline", "agent");
            if (baseline is null)
            {
                error.WriteLine("no PowerSharp.slnx above '" + workingDirectory + "'; pass --baseline <dir>");
                return UsageError;
            }

            return RunCompat(directory, baseline, output, error);
        }

        // The agent documents are read from the repository (the public API files and the code catalog), so they need its root.
        if (docs is null && defaultDirectory && root is not null)
        {
            docs = Path.Combine(root, "docs");
        }

        if (docs is not null && root is null)
        {
            error.WriteLine("no PowerSharp.slnx above '" + workingDirectory + "'; the agent documents are generated from the repository");
            return UsageError;
        }

        IReadOnlyList<SchemaDocument> documents;
        IReadOnlyList<(string Path, string Text)> agentDocuments = [];
        try
        {
            documents = SchemaGenerator.Generate(input);
            if (docs is not null)
            {
                AgentDocsContent content = AgentDocsLoader.Load(root!, documents, input.HandWritten, directory);
                agentDocuments =
                [
                    (LlmsTxtWriter.SummaryPath, LlmsTxtWriter.WriteSummary(content)),
                    (LlmsTxtWriter.FullPath, LlmsTxtWriter.WriteFull(content)),
                    (PublishedSchemasWriter.PagePath, PublishedSchemasWriter.Write(content)),
                    (SkillReferencesWriter.OperationsPath, SkillReferencesWriter.WriteOperations(content)),
                    (SkillReferencesWriter.CodesPath, SkillReferencesWriter.WriteCodes(content)),
                ];
                if (ExportRequestsWriter.Applies(content))
                {
                    agentDocuments = [.. agentDocuments, (ExportRequestsWriter.PagePath, ExportRequestsWriter.Write(content))];
                }
            }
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
            IReadOnlyList<string> docsDrift = docs is null ? [] : SchemaChecker.CheckFiles(agentDocuments, docs);
            if (drift.Count > 0 || docsDrift.Count > 0)
            {
                if (drift.Count > 0)
                {
                    error.WriteLine("The schemas in " + directory + " are out of date (FR-AIX-201):");
                    foreach (string problem in drift)
                    {
                        error.WriteLine("  " + problem);
                    }
                }

                if (docsDrift.Count > 0)
                {
                    error.WriteLine("The agent documents in " + docs + " are out of date (FR-AIX-092):");
                    foreach (string problem in docsDrift)
                    {
                        error.WriteLine("  " + problem);
                    }
                }

                error.WriteLine("Regenerate them with: dotnet run --project tools/PowerSharp.SchemaGen -c Release -- generate");
                return Drift;
            }

            output.WriteLine(
                "The schemas in " + directory + " are up to date: " + documents.Count.ToString(CultureInfo.InvariantCulture) + " generated, "
                + input.HandWritten.Count.ToString(CultureInfo.InvariantCulture) + " hand-written.");
            if (docs is not null)
            {
                output.WriteLine("The agent documents in " + docs + " are up to date: " + agentDocuments.Count.ToString(CultureInfo.InvariantCulture) + " files.");
            }

            return Success;
        }

        SchemaWriter.Write(documents, directory);
        foreach (SchemaDocument document in documents)
        {
            output.WriteLine(document.Path + "  " + document.Id);
        }

        if (docs is not null)
        {
            SchemaWriter.WriteFiles(agentDocuments, docs);
            foreach ((string path, _) in agentDocuments)
            {
                output.WriteLine(path);
            }
        }

        return Success;
    }

    private static int RunCompat(string schemas, string baseline, TextWriter output, TextWriter error)
    {
        CompatibilityReport report = CompatibilityCheck.Check(baseline, schemas);
        if (!report.BaselineFound)
        {
            output.WriteLine("There is no baseline in " + baseline + ", so there is no previous release to compare the schemas in " + schemas + " with (FR-AIX-202).");
            return Success;
        }

        if (!report.IsCompatible)
        {
            error.WriteLine("The schemas in " + schemas + " break the version policy against the baseline in " + baseline + " (FR-AIX-202):");
            foreach (DocumentCompatibility document in report.Documents.Where(static document => document.Problem is not null))
            {
                error.WriteLine("  " + document.Path + ": " + document.Problem);
                foreach (SchemaChange change in document.Changes)
                {
                    error.WriteLine("    " + (change.Pointer.Length == 0 ? "/" : change.Pointer) + ": " + change.Description + " (" + KindText(change.Kind) + ")");
                }
            }

            error.WriteLine("Raise the version of the document in SchemaSources.Default.Versions (or the $id of a hand-written schema), then regenerate with: dotnet run --project tools/PowerSharp.SchemaGen -c Release -- generate");
            return Incompatible;
        }

        output.WriteLine(
            "The schemas in " + schemas + " follow the version policy against the baseline in " + baseline + ": "
            + report.Documents.Count.ToString(CultureInfo.InvariantCulture) + " documents compared.");
        foreach (DocumentCompatibility document in report.Documents.Where(static document => document.Changes.Count > 0))
        {
            int breaking = document.Changes.Count(static change => change.Kind == SchemaChangeKind.Breaking);
            output.WriteLine(
                "  " + document.Path + ": " + (document.Baseline?.ToString() ?? "new") + " -> " + (document.Current?.ToString() ?? "removed") + ", "
                + document.Changes.Count.ToString(CultureInfo.InvariantCulture) + " change(s), " + breaking.ToString(CultureInfo.InvariantCulture) + " breaking.");
        }

        return Success;
    }

    private static string KindText(SchemaChangeKind kind)
    {
        return kind == SchemaChangeKind.Breaking ? "breaking" : "compatible";
    }

    private static string? FindRoot(string start)
    {
        DirectoryInfo? directory = new(Path.GetFullPath(start));
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return null;
    }
}
