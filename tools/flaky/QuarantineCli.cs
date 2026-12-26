using PowerSharp.Reports;

namespace PowerSharp.Flaky;

/// <summary>The commands <c>quarantine</c> and <c>run-quarantined</c> of <c>powersharp-flaky</c> (T36.12.02).</summary>
internal static class QuarantineCli
{
    /// <summary>The usage text of the two commands.</summary>
    public const string Usage = """
        run-quarantined --quarantine <file> [options] -- <dotnet test arguments>
          Runs each test of the quarantine file once, with `dotnet test --project` for each suite, and records the outcomes. A failed test does not
          fail the command, and a test without a result is recorded as failed (the run broke off) or as notrun (there is no such test any more).
          --root <dir>        The repository. Default: the current directory.
          --results <dir>     Default: artifacts/quarantined. Cleared first.
          --out, --summary, --run-id, --commit as above. Default for --out: <results>/outcomes.json.

        quarantine --quarantine <file> --history <file> --today <yyyy-MM-dd> --out <dir> [options]
          Applies spec 36 section 6.8 to a night. It writes into --out: history.json for the next night, quarantine.json (the list as proposed),
          report.md, pull-request.md (empty when the list does not change), and issues.json with the texts below issues/.
          --outcomes <dir>    outcomes.json files of the gating runs (repeatable, the oldest first). A run that is in the history is left out.
          --quarantined <dir> outcomes.json files of run-quarantined, one for each system.
          --run-url <url>     Address of the nightly run, for the texts.
          Exit code 1: a test is quarantined for more than 14 days (FR-TST-462), or a quarantined test did not run.
        """;

    /// <summary>Runs one of the two commands.</summary>
    /// <param name="args">Arguments; the first is the command.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="dotnet">Starts <c>dotnet</c>.</param>
    /// <returns>The exit code.</returns>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error, Func<IReadOnlyList<string>, int> dotnet)
    {
        bool runs = args[0] == "run-quarantined";
        string[] known = runs
            ? ["--quarantine", "--root", "--results", "--out", "--summary", "--run-id", "--commit"]
            : ["--quarantine", "--history", "--today", "--out", "--outcomes", "--quarantined", "--run-url"];
        Dictionary<string, string> options = [];
        List<string> outcomes = [];
        List<string> dotnetArguments = [];
        for (int i = 1; i < args.Count; i++)
        {
            if (runs && args[i] == "--")
            {
                dotnetArguments.AddRange(args.Skip(i + 1));
                break;
            }

            if (!known.Contains(args[i]))
            {
                return FlakyCli.Fail(error, $"unknown option '{args[i]}' for {args[0]}");
            }

            if (i + 1 >= args.Count)
            {
                return FlakyCli.Fail(error, $"{args[i]} needs a value");
            }

            string option = args[i++];
            if (option == "--outcomes")
            {
                outcomes.Add(args[i]);
            }
            else
            {
                options[option] = args[i];
            }
        }

        foreach (string required in runs ? new[] { "--quarantine" } : ["--quarantine", "--history", "--today", "--out"])
        {
            if (!options.ContainsKey(required))
            {
                return FlakyCli.Fail(error, $"{required} is required");
            }
        }

        try
        {
            IReadOnlyList<QuarantineEntry> list = QuarantineList.Read(options["--quarantine"]);
            return runs ? RunTests(list, options, dotnetArguments, output, dotnet) : Decide(list, options, outcomes, output);
        }
        catch (Exception ex) when (ex is QuarantineFormatException or TrxFormatException)
        {
            return FlakyCli.Fail(error, ex.Message);
        }
    }

    private static int RunTests(IReadOnlyList<QuarantineEntry> list, Dictionary<string, string> options, List<string> dotnetArguments, TextWriter output, Func<IReadOnlyList<string>, int> dotnet)
    {
        string results = options.GetValueOrDefault("--results") ?? Path.Combine("artifacts", "quarantined");
        IReadOnlyList<TestRecord> records = QuarantineRunner.Run(list, options.GetValueOrDefault("--root") ?? ".", results, dotnetArguments, dotnet, output);
        FlakyCli.Publish(
            records,
            1,
            options.GetValueOrDefault("--out") ?? Path.Combine(results, "outcomes.json"),
            null,
            new OutcomeMetadata(options.GetValueOrDefault("--run-id"), options.GetValueOrDefault("--commit"), OmitPassed: false),
            output);
        if (options.TryGetValue("--summary", out string? summary))
        {
            FlakyCli.WriteFile(summary, RecordOutcomes.ToQuarantinedMarkdown(records));
        }

        return FlakyCli.Success;
    }

    private static int Decide(IReadOnlyList<QuarantineEntry> list, Dictionary<string, string> options, List<string> outcomes, TextWriter output)
    {
        var history = TestHistory.Read(options["--history"]);
        QuarantineDecision decision = QuarantineRules.Apply(
            list,
            history,
            outcomes.SelectMany(OutcomeFile.ReadAll).ToList(),
            options.TryGetValue("--quarantined", out string? quarantined) ? OutcomeFile.ReadAll(quarantined) : [],
            QuarantineList.ParseDate(options["--today"]));

        string folder = options["--out"];
        string? runUrl = options.GetValueOrDefault("--run-url");
        string report = QuarantineReport.ToMarkdown(decision);
        FlakyCli.WriteFile(Path.Combine(folder, "history.json"), history.ToJson());
        FlakyCli.WriteFile(Path.Combine(folder, "quarantine.json"), QuarantineList.ToJson(decision.Proposal));
        FlakyCli.WriteFile(Path.Combine(folder, "report.md"), report);
        FlakyCli.WriteFile(Path.Combine(folder, "pull-request.md"), QuarantineReport.ToPullRequest(decision, runUrl));
        WriteIssues(folder, QuarantineReport.Issues(decision, runUrl));
        output.Write(report);
        return decision.Passes ? FlakyCli.Success : FlakyCli.TestsFailed;
    }

    // The same form as the issues of the dashboard (tools/reports): an index, and a file for each text.
    private static void WriteIssues(string folder, IReadOnlyList<QuarantineIssue> issues)
    {
        List<string> files = [];
        foreach (QuarantineIssue issue in issues)
        {
            files.Add($"issues/{files.Count + 1}.md");
            FlakyCli.WriteFile(Path.Combine(folder, files[^1]), issue.Body);
        }

        FlakyCli.WriteFile(Path.Combine(folder, "issues.json"), QuarantineJson.Write(json =>
        {
            json.WriteString("label", QuarantineReport.Label);
            json.WriteStartArray("issues");
            for (int i = 0; i < issues.Count; i++)
            {
                json.WriteStartObject();
                json.WriteString("title", issues[i].Title);
                json.WriteString("bodyFile", files[i]);
                json.WriteEndObject();
            }

            json.WriteEndArray();
        }));
    }
}
