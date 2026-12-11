using System.Globalization;

namespace PowerSharp.CorpusTool;

/// <summary>Command-line front end of <c>powersharp-corpus</c>.</summary>
internal static class Cli
{
    /// <summary>Exit code for success.</summary>
    public const int Success = 0;

    /// <summary>Exit code when a rule reports an error.</summary>
    public const int ValidationFailed = 1;

    /// <summary>Exit code for bad arguments or unreadable inputs.</summary>
    public const int UsageError = 2;

    private const string Usage = """
        Usage: powersharp-corpus [--root <dir>] <command>

        Commands:
          validate    Check every corpus/manifest/<group>.json against corpus/manifest.schema.json, then
                      that entries are sorted by id, ids and sha256 values are unique across all manifests,
                      each id starts with its group, and tags are in ordinal order (SR-TST-001, SR-TST-002).
          fetch       Download the files of the manifests by SHA-256 from the store into corpus/.cache/, in
                      parallel; continue interrupted downloads; verify every hash (a mismatch deletes the
                      file and fails). Retired entries are skipped (FR-TST-040, FR-TST-041).
          verify      Re-hash corpus/.cache/ against the manifests; deletes nothing.
          scan <file|dir>  Print the feature tags of a file, or of every file below a directory (needs no
                      corpus directory): format, conformance class, content types, relationship types,
                      namespaces, elements, encryption, macros, embedded objects (FR-TST-044). Unreadable
                      files are reported as SCN001.
          help        Show this text.

        Options:
          --root <dir>   Repository root. Default: the nearest ancestor of the current directory that holds
                         a corpus directory.
          --store <dir|url>  fetch: the store, a directory or an https URL. Default: POWERSHARP_CORPUS_STORE.
                         POWERSHARP_CORPUS_STORE_QUERY holds the signed query string of reads (CI),
                         POWERSHARP_CORPUS_STORE_WRITE_QUERY the one of writes.
          --jobs <n>     fetch, verify: files processed at the same time, 1 to 64. Default:
                         POWERSHARP_CORPUS_JOBS, else 8.
          --present-only verify: accept files that are not in the cache (a partial cache).

        Findings are written as 'file(line): error CODE: message'. Codes: MAN001 malformed JSON, MAN002 schema
        violation, MAN003 group is not the file name, MAN004 id outside its group, MAN005 entries not sorted,
        MAN006 duplicate id, MAN007 duplicate sha256, MAN008 tags not sorted, MAN009 schema unusable.
        fetch and verify: CAC001 not in the cache, CAC002 cached file has the wrong hash, CAC004 manifest unreadable,
        CAC005 entry without a valid sha256, CAC010 not in the store, CAC011 download has the wrong hash (deleted),
        CAC012 download interrupted (partial file kept), CAC013 store refused or size exceeded.

        Run from source:
          dotnet run --project tools/corpus -c Release -- validate

        Exit codes: 0 clean, 1 findings, 2 usage or input errors.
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
        StoreOptions storeOptions = new();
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
                case "--store" or "--jobs" or "--present-only":
                    string? problem = storeOptions.Take(args, ref i);
                    if (problem is not null)
                    {
                        return Fail(error, problem);
                    }

                    break;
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
            (positional.Count == 0 ? error : output).WriteLine(Usage);
            return positional.Count == 0 ? UsageError : Success;
        }

        if (positional is ["scan", var scanTarget])
        {
            return ScanCommand.Run(scanTarget, currentDirectory, output, error);
        }

        if (positional is not ["validate"] and not ["fetch"] and not ["verify"])
        {
            return Fail(error, FormattableString.Invariant($"unknown command or arguments: '{string.Join(' ', positional)}'"));
        }

        CorpusLayout? layout = root is null ? CorpusLayout.Discover(currentDirectory) : new CorpusLayout(Path.GetFullPath(root, currentDirectory));
        if (layout is null || !Directory.Exists(Path.Combine(layout.Root, "corpus")))
        {
            return Fail(error, "repository root not found: no corpus directory (use --root)");
        }

        if (positional[0] is "fetch" or "verify")
        {
            return StoreCommands.Run(positional[0], layout, storeOptions, output, error);
        }

        ManifestReport report = ManifestValidator.Validate(layout);
        foreach (Finding finding in report.Findings)
        {
            output.WriteLine(finding.ToString());
        }

        output.WriteLine(FormattableString.Invariant($"corpus validate: {report.ManifestCount} manifests, {report.EntryCount} entries, {report.Findings.Count} errors."));
        return report.Findings.Count == 0 ? Success : ValidationFailed;
    }

    private static int Fail(TextWriter error, string message)
    {
        error.WriteLine(message);
        error.WriteLine("Run 'powersharp-corpus help' for usage.");
        return UsageError;
    }
}
