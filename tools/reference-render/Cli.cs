// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Visual;

namespace PowerSharp.ReferenceRenderTool;

/// <summary>Command-line front end of <c>powersharp-reference-render</c>.</summary>
/// <param name="output">The standard output.</param>
/// <param name="error">The error output.</param>
/// <param name="currentDirectory">The current directory.</param>
/// <param name="time">The clock.</param>
/// <param name="createSession">Makes the session of this platform; <see langword="null"/> when PowerPoint does not exist on it. Nothing is started before a command needs it.</param>
/// <param name="readFonts">Lists the installed fonts.</param>
internal sealed class Cli(TextWriter output, TextWriter error, string currentDirectory, TimeProvider time, Func<IPowerPointSession?> createSession, Func<string, TestFontSet, FontInventory> readFonts)
{
    /// <summary>Exit code for success.</summary>
    public const int Success = 0;

    /// <summary>Exit code when a file failed.</summary>
    public const int Failed = 1;

    /// <summary>Exit code for bad arguments or unreadable inputs.</summary>
    public const int UsageError = 2;

    /// <summary>Exit code when PowerPoint did not start or the run ended before the last file: a person has to look at the computer.</summary>
    public const int NeedsPerson = 3;

    private const string Usage = """
        Usage: powersharp-reference-render <command> [options]

        Commands:
          render (--subset <name> | --query <tag query> | --id <corpus id> ...) [--notes] [--handouts] [--dry-run]
              Open the corpus files in PowerPoint, export their slides as PNG files and record them as truth baselines.
              --dry-run lists what would be opened and what is left out, and does not start PowerPoint.
          regenerate [--force]
              When the build of PowerPoint changed, render every file that has truth baselines of this platform again and
              write truth-changes.md and truth-changes.json: what PowerPoint changed, apart from the results of PowerSharp.
          open-check --folder <dir>
              Open the files of <dir>/open-check.json and write whether each opened without a repair to
              <dir>/open-check-results.json. Exit code 1 when one did not.

        Options:
          --root <dir>       Repository root. Default: the nearest ancestor of the current directory with PowerSharp.slnx.
          --out <dir>        Folder of the reports and the pictures. Default: artifacts/reference/<platform>.
          --record           Write the entries to corpus/baselines and the pictures to corpus/.cache of the repository, not to
                             the output folder.
          --store <dir>      Also copy the pictures to this corpus store. Without it nothing leaves the computer.
          --runner <text>    The version of the runner image. Default: manual.
          --timeout <s>      Seconds for one file, 1 to 600. Default: 120.

        Exit codes: 0 success, 1 a file failed, 2 usage error, 3 PowerPoint did not start or needs a person.

        The tool answers no dialog of PowerPoint or of the operating system, and stops when a presentation is open that it did
        not open. tools/reference-render/README.md says how to prepare a computer.
        """;

    /// <summary>Runs the tool.</summary>
    /// <param name="args">The arguments.</param>
    /// <returns>The exit code.</returns>
    public int Run(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
        {
            output.WriteLine(Usage);
            return args.Length == 0 ? UsageError : Success;
        }

        string[] common = ["--root", "--out", "--timeout"];
        string[] recording = [.. common, "--store", "--runner"];
        (string[] values, string[] flags) = args[0] switch
        {
            "render" => ((string[])[.. recording, "--subset", "--query", "--id"], (string[])["--record", "--notes", "--handouts", "--dry-run"]),
            "regenerate" => (recording, ["--record", "--force"]),
            "open-check" => ([.. common, "--folder"], []),
            _ => ([], []),
        };
        if (values.Length == 0)
        {
            return Fail($"unknown command '{args[0]}'; run 'help'");
        }

        Dictionary<string, List<string>> options = new(StringComparer.Ordinal);
        for (int i = 1; i < args.Length; i++)
        {
            bool isFlag = flags.Contains(args[i]);
            if (!isFlag && !values.Contains(args[i]))
            {
                return Fail($"unknown option '{args[i]}' of {args[0]}");
            }

            if (!isFlag && i + 1 == args.Length)
            {
                return Fail(args[i] + " needs a value");
            }

            if (options.TryGetValue(args[i], out List<string>? given) && args[i] != "--id")
            {
                return Fail(args[i] + " is given twice");
            }

            (given ?? (options[args[i]] = [])).Add(isFlag ? string.Empty : args[++i]);
        }

        string? root = Option(options, "--root") is { } folder ? Path.GetFullPath(folder, currentDirectory) : FindRoot(currentDirectory);
        if (root is null || !Directory.Exists(Path.Combine(root, "corpus", "manifest")))
        {
            return Fail("no repository root with a corpus; give --root");
        }

        string seconds = Option(options, "--timeout") ?? "120";
        if (!int.TryParse(seconds, NumberStyles.None, CultureInfo.InvariantCulture, out int timeout) || timeout is < 1 or > 600)
        {
            return Fail("--timeout is a number of seconds from 1 to 600");
        }

        using IPowerPointSession? session = createSession();
        if (session is null)
        {
            return Fail("PowerPoint exists for Windows and macOS only");
        }

        try
        {
            string reports = Path.GetFullPath(Option(options, "--out") ?? Path.Combine(root, "artifacts", "reference", session.Platform), currentDirectory);
            Context context = new(options, root, reports, TimeSpan.FromSeconds(timeout), CorpusCatalog.Open(root), session);
            return args[0] switch
            {
                "render" => Render(context),
                "regenerate" => Again(context),
                _ => Check(context),
            };
        }
        catch (Exception exception) when (exception is IOException or JsonException or InvalidDataException or UnauthorizedAccessException or CorpusException or TagQueryException)
        {
            return Fail(exception.Message);
        }
    }

    private static string? Option(Dictionary<string, List<string>> options, string name)
    {
        return options.TryGetValue(name, out List<string>? values) ? values[0] : null;
    }

    private static string? FindRoot(string start)
    {
        for (DirectoryInfo? directory = new(start); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        return null;
    }

    private int Render(Context context)
    {
        string?[] selections = [context["--subset"], context["--query"], context["--id"]];
        if (selections.Count(static selection => selection is not null) != 1)
        {
            return Fail("render needs one of --subset, --query and --id");
        }

        IReadOnlyList<CorpusFile> files = context["--subset"] is { } subset ? context.Catalog.Subset(subset)
            : context["--query"] is { } query ? context.Catalog.Query(query)
            : [.. context.Options["--id"].Select(context.Catalog.Get)];
        if (files.Count == 0)
        {
            return Fail("the selection has no files");
        }

        var licenses = LicenseFilter.Open(context.Catalog);
        if (context["--dry-run"] is not null)
        {
            int count = 0;
            foreach (CorpusFile file in files)
            {
                string? reason = ReferenceRender.Exclusion(file, licenses, context.Session);
                count += reason is null ? 1 : 0;
                output.WriteLine(reason is null ? "open  " + file.Id : $"skip  {file.Id}: {reason}");
            }

            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{count} of {files.Count} files would be opened. PowerPoint was not started."));
            return Success;
        }

        string[] kinds = ["slide", .. context["--notes"] is null ? Array.Empty<string>() : ["notes"], .. context["--handouts"] is null ? Array.Empty<string>() : ["handout"]];
        ReferenceRender render = new(context.Catalog, OpenBaselines(context), readFonts(context.Session.Platform, TestFontSet.Open(context.Root)), time);
        return Finish(context, render.Run(files, licenses, context.Session, Options(context) with { PageKinds = kinds }));
    }

    private int Again(Context context)
    {
        BaselineStore baselines = OpenBaselines(context);
        string platform = context.Session.Platform;
        CorpusFile[] files = [.. Regenerate.Files(baselines, platform).Select(context.Catalog.Get)];
        if (files.Length == 0)
        {
            output.WriteLine($"There are no truth baselines of PowerPoint on {platform}.");
            return Success;
        }

        bool needed = true;
        ReferenceRender render = new(context.Catalog, baselines, readFonts(platform, TestFontSet.Open(context.Root)), time);
        string[] kinds = [.. baselines.Manifests.Values.SelectMany(static manifest => manifest.Entries).Where(entry => entry.Platform == platform).Select(static entry => entry.PageKind).Distinct(StringComparer.Ordinal).OrderDescending(StringComparer.Ordinal)];
        ReferenceReport report = render.Run(files, LicenseFilter.Open(context.Catalog), context.Session, Options(context) with { PageKinds = kinds }, info =>
        {
            needed = context["--force"] is not null || Regenerate.IsNeeded(baselines, platform, info);
            return needed;
        });
        if (!needed)
        {
            output.WriteLine($"The truth baselines are of this PowerPoint, {report.Version} ({report.Build}).");
            return Success;
        }

        TruthChangeReport changes = Regenerate.Compare(baselines, render.Recorded, report, context.Output);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{changes.Unchanged} pages unchanged, {changes.Changed.Count} changed by PowerPoint, {changes.Added} new: {Path.Combine(context.Output, TruthChangeReport.MarkdownFileName)}"));
        return Finish(context, report);
    }

    private int Check(Context context)
    {
        if (context["--folder"] is not { } given)
        {
            return Fail("--folder is missing");
        }

        string folder = Path.GetFullPath(given, currentDirectory);
        var list = OpenCheckList.Parse(File.ReadAllText(Path.Combine(folder, OpenCheckList.FileName)));
        FileRunner runner = new(context.Session, Options(context).WorkFolder, context.Timeout, time);
        OpenCheckReport report = OpenChecker.Run(list, folder, context.Catalog, context.Session, runner);
        File.WriteAllText(Path.Combine(folder, OpenCheckReport.FileName), report.ToJson());
        foreach (OpenCheckResult result in report.Results.Where(static result => result.Problem is not null))
        {
            output.WriteLine($"{result.Item.Name}: {result.Problem}");
        }

        int problems = report.Results.Count(static result => result.Problem is not null);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"PowerPoint {report.Version} ({report.Build}) on {report.Platform}: {report.Results.Count(static result => result.WasChecked)} of {report.Results.Count} files checked, {problems} problems."));
        return Stopped(report.Stopped) ?? (problems == 0 ? Success : Failed);
    }

    private static ReferenceOptions Options(Context context)
    {
        return new ReferenceOptions { WorkFolder = Path.Combine(context.Output, "work"), Timeout = context.Timeout, Runner = context["--runner"] ?? "manual" };
    }

    // PowerPoint's pictures stay in the ignored output folder unless the call asks for more.
    private BaselineStore OpenBaselines(Context context)
    {
        string? store = context["--store"];
        return BaselineStore.Open(context["--record"] is null ? context.Output : context.Root, store is null ? null : Path.GetFullPath(store, currentDirectory));
    }

    private int Finish(Context context, ReferenceReport report)
    {
        _ = Directory.CreateDirectory(context.Output);
        File.WriteAllText(Path.Combine(context.Output, ReferenceReport.FileName), report.ToJson());
        foreach (ReferenceFileResult file in report.Files)
        {
            if (file.Message is not null)
            {
                output.WriteLine($"{(file.Failed ? "failed" : "left out")}  {file.Corpus}: {file.Message}");
            }

            foreach (string note in file.Notes)
            {
                output.WriteLine($"note  {file.Corpus}: {note}");
            }
        }

        if (report.MissingFonts.Count > 0 || report.AddedFonts > 0)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"The fonts are not those of FR-TST-172: {report.MissingFonts.Count} bundled fonts are missing, {report.AddedFonts} other font files are installed."));
        }

        int failed = report.Files.Count(static file => file.Failed);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"PowerPoint {report.Version} ({report.Build}) on {report.Platform}: {report.Files.Sum(static file => file.Pages.Count)} pages of {report.Files.Count(static file => file.Pages.Count > 0)} files, {failed} failed, {report.Files.Count(static file => file.Outcome is OpenOutcome.Skipped or OpenOutcome.NotRun)} not opened."));
        return Stopped(report.Stopped) ?? (failed == 0 ? Success : Failed);
    }

    private int? Stopped(string? reason)
    {
        if (reason is null)
        {
            return null;
        }

        error.WriteLine("powersharp-reference-render: the run ended early. " + reason);
        return NeedsPerson;
    }

    private int Fail(string message)
    {
        error.WriteLine("powersharp-reference-render: " + message);
        return UsageError;
    }

    private sealed record Context(Dictionary<string, List<string>> Options, string Root, string Output, TimeSpan Timeout, CorpusCatalog Catalog, IPowerPointSession Session)
    {
        public string? this[string name] => Option(Options, name);
    }
}
