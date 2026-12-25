// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing.Visual;

namespace PowerSharp.VisualTool;

/// <summary>Command-line front end of <c>powersharp-visual</c>.</summary>
internal static class Cli
{
    /// <summary>Exit code for success.</summary>
    public const int Success = 0;

    /// <summary>Exit code when pages fail, an approval is refused or a manifest is not valid.</summary>
    public const int Failed = 1;

    /// <summary>Exit code for bad arguments or unreadable inputs.</summary>
    public const int UsageError = 2;

    private const string Usage = """
        Usage: powersharp-visual <command> [options]

        Commands:
          triage --results <dir>
              List the failing pages of a run of the visual harness, grouped by their probable cause, with their
              metrics, pictures and the changes of their display lists; the pages that could not be compared; and
              the pages that have no approved image yet. Exit code 1 when a page or the subset fails.
          approve --results <dir> --page <page> [--page <page> ...] --approver <name> --reason <text>
                  --justification <FR-…, T…, D-… or #issue>
              Make the rendered image of each page its regression baseline: store the image and the display list and
              write the entry with the approval into corpus/baselines/<group>.json (FR-TST-147). Masks of the old
              baseline stay. Truth baselines cannot be approved; only the reference tool changes them (FR-TST-173).
          validate
              Check every manifest in corpus/baselines: complete entries, masks with reasons, an approval with a
              justification for every regression baseline and none for a truth baseline. CI runs this.

        Options:
          --root <dir>     Repository root. Default: the nearest ancestor of the current directory with a corpus directory.
          --store <dir>    The corpus store that approve also copies the image to. Default: POWERSHARP_CORPUS_STORE when it
                           is a directory; without one the image is only in corpus/.cache and approve says so.

        A page is written <corpus id>#<kind>-<number>, for example team/shapes#slide-3.
        """;

    /// <summary>Runs the tool.</summary>
    public static int Run(string[] args, TextWriter output, TextWriter error, string currentDirectory, TimeProvider time, Func<string, string?>? environment = null)
    {
        environment ??= Environment.GetEnvironmentVariable;
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
        {
            output.WriteLine(Usage);
            return args.Length == 0 ? UsageError : Success;
        }

        Dictionary<string, List<string>> options = new(StringComparer.Ordinal);
        string[] known = args[0] switch
        {
            "triage" => ["--root", "--results"],
            "approve" => ["--root", "--results", "--store", "--page", "--approver", "--reason", "--justification"],
            "validate" => ["--root"],
            _ => [],
        };
        if (known.Length == 0)
        {
            return Fail(error, $"unknown command '{args[0]}'; run 'help'");
        }

        for (int i = 1; i < args.Length; i += 2)
        {
            if (!known.Contains(args[i]) || i + 1 == args.Length)
            {
                return Fail(error, known.Contains(args[i]) ? $"{args[i]} needs a value" : $"unknown option '{args[i]}' of {args[0]}");
            }

            if (options.TryGetValue(args[i], out List<string>? values) && args[i] != "--page")
            {
                return Fail(error, args[i] + " is given twice");
            }

            (values ?? (options[args[i]] = [])).Add(args[i + 1]);
        }

        string? Option(string name)
        {
            return options.TryGetValue(name, out List<string>? values) ? values[0] : null;
        }

        string? root = Option("--root") is { } given ? Path.GetFullPath(given, currentDirectory) : FindRoot(currentDirectory);
        if (root is null || !Directory.Exists(Path.Combine(root, "corpus")))
        {
            return Fail(error, "no repository root with a corpus directory; give --root");
        }

        try
        {
            if (args[0] == "validate")
            {
                return Validate(BaselineStore.Open(root), output);
            }

            if (Option("--results") is not { } folder)
            {
                return Fail(error, "--results is missing");
            }

            string results = Path.GetFullPath(folder, currentDirectory);
            var run = VisualResults.Parse(File.ReadAllText(Path.Combine(results, VisualResults.FileName)));
            if (args[0] == "triage")
            {
                return Triage.Run(run, results, output);
            }

            string? store = Option("--store") ?? environment("POWERSHARP_CORPUS_STORE");
            bool isFolder = store is not null && !store.Contains("://", StringComparison.Ordinal);
            var baselines = BaselineStore.Open(root, isFolder ? Path.GetFullPath(store!, currentDirectory) : null);
            ApprovalRequest request = new(options.GetValueOrDefault("--page", []), Option("--approver"), Option("--reason"), Option("--justification"));
            int code = Approve.Run(run, results, baselines, request, time, output, error);
            if (code == Success && !isFolder)
            {
                output.WriteLine("The images are only in corpus/.cache. Upload them to the corpus store before the manifest is merged.");
            }

            return code;
        }
        catch (Exception exception) when (exception is IOException or JsonException or InvalidDataException or UnauthorizedAccessException)
        {
            return Fail(error, exception.Message);
        }
    }

    /// <summary>Writes an error and gives the exit code for it.</summary>
    public static int Fail(TextWriter error, string message)
    {
        error.WriteLine("powersharp-visual: " + message);
        return UsageError;
    }

    private static int Validate(BaselineStore store, TextWriter output)
    {
        int count = 0;
        foreach ((string group, BaselineManifest manifest) in store.Manifests)
        {
            foreach (string problem in manifest.Validate(group, committed: true))
            {
                output.WriteLine($"corpus/baselines/{group}.json: {problem}");
                count++;
            }
        }

        output.WriteLine(count == 0 ? $"{store.Manifests.Count} baseline manifests are valid." : $"{count} errors in the baseline manifests.");
        return count == 0 ? Success : Failed;
    }

    private static string? FindRoot(string start)
    {
        for (DirectoryInfo? directory = new(start); directory is not null; directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "corpus")))
            {
                return directory.FullName;
            }
        }

        return null;
    }
}
