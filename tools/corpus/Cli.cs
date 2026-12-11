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
          add <file>  Add a file to the corpus (FR-TST-049): hash it, reject content that is already in any
                      manifest (retired entries included), scan it for tags, write a manifest entry with the
                      privacy review pending, keep the entries sorted, validate the manifests, and upload the
                      file to the store. Nothing is written when any step fails. Requires --group, --license
                      and --source; the id is <group>/<name>, the name from --name or the file name.
          tag <id> +tag -tag ...
                      Add (+) and remove (-) manual tags of an entry; scanner tags are never changed.
          retire <id> --reason <text>
                      Set the status to retired and record the reason in notes (FR-TST-050). The entry stays
                      in its manifest, so its id and hash are never reused by add.
          report      Counts per format, source group, tag and subset, and the features (el: and feature:
                      tags) that fewer than three files have (FR-TST-051).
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
          --store <dir|url>  add also uploads to it (same default as fetch).
          add: --group <g> --license <spdx> --source <team|url> (required); --name <name>,
               --attribution <text> (default none), --producer <application>, --producer-version <v>,
               --producer-build <b> (default unknown), --manual-tag <tag> and --known-issue <id> (repeatable),
               --opens-without-repair <true|false>, --schema-valid <true|false> (default: true unless the scanner
               reports a problem), --redistributable, --notes <text>, --added <yyyy-MM-dd> (default: today, UTC).
          retire: --reason <text> (required).
          report: --format <markdown|text>. Default markdown. Subsets are corpus/subsets/<name>.txt, one id
               per line, '#' starts a comment.

        Findings are written as 'file(line): error CODE: message'. Codes: MAN001 malformed JSON, MAN002 schema
        violation, MAN003 group is not the file name, MAN004 id outside its group, MAN005 entries not sorted,
        MAN006 duplicate id, MAN007 duplicate sha256, MAN008 tags not sorted, MAN009 schema unusable.
        fetch and verify: CAC001 not in the cache, CAC002 cached file has the wrong hash, CAC004 manifest unreadable,
        CAC005 entry without a valid sha256, CAC010 not in the store, CAC011 download has the wrong hash (deleted),
        CAC012 download interrupted (partial file kept), CAC013 store refused or size exceeded.
        add: ADD002 content already in the corpus, ADD003 id taken, ADD004 id of a retired entry (never reused),
        ADD005 file below Aspose.Slides (never read), ADD006 upload failed (manifest put back). tag: TAG001 unknown
        id, TAG002 retired entry, TAG003 not a manual tag of the entry. retire: RET001 unknown id, RET002 already
        retired, RET010 (warning) a subset still lists the id. add, tag and retire refuse to run when the manifests
        are not valid and take their change back when it would make them invalid.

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
        CommandOptions commandOptions = new();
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
                case var _ when CommandOptions.Handles(arg):
                    string? commandProblem = commandOptions.Take(args, ref i);
                    if (commandProblem is not null)
                    {
                        return Fail(error, commandProblem);
                    }

                    break;
                case "-h" or "--help" when positional is not ["tag", ..]:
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

        if (positional is not ["validate"] and not ["fetch"] and not ["verify"] and not ["add", _] and not ["tag", _, _, ..] and not ["retire", _] and not ["report"])
        {
            return Fail(error, FormattableString.Invariant($"unknown command or arguments: '{string.Join(' ', positional)}'"));
        }

        CorpusLayout? layout = root is null ? CorpusLayout.Discover(currentDirectory) : new CorpusLayout(Path.GetFullPath(root, currentDirectory));
        if (layout is null || !Directory.Exists(Path.Combine(layout.Root, "corpus")))
        {
            return Fail(error, "repository root not found: no corpus directory (use --root)");
        }

        switch (positional)
        {
            case ["add", var file]:
                return AddCommand.Run(file, layout, currentDirectory, commandOptions, storeOptions, output, error);
            case ["tag", var tagId, .. var changes]:
                return TagCommand.Run(tagId, changes, layout, output, error);
            case ["retire", var retireId]:
                return RetireCommand.Run(retireId, commandOptions.Reason, layout, output, error);
            case ["report"]:
                return ReportCommand.Run(commandOptions.Format, layout, output, error);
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

    /// <summary>Writes a usage error and the hint to the help.</summary>
    /// <param name="error">Standard error.</param>
    /// <param name="message">The message.</param>
    /// <returns><see cref="UsageError"/>.</returns>
    internal static int Fail(TextWriter error, string message)
    {
        error.WriteLine(message);
        error.WriteLine("Run 'powersharp-corpus help' for usage.");
        return UsageError;
    }
}
