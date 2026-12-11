// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Fuzz.Campaign;

/// <summary>The command line that plans the reports of a night's findings, <c>report-findings</c> (T36.23.02, FR-TST-241, FR-TST-503).</summary>
internal static class ReportFindingsCommand
{
    /// <summary>The name of the command.</summary>
    public const string Name = "report-findings";

    /// <summary>The usage text of the command, for the help of the tool.</summary>
    public const string Usage = """
        Options of report-findings:
          --findings <dir>     The finding store of the campaign (<dir>/<target>/<signature-hash>/). Required; it must exist.
          --out <dir>          Where to write the plan. Required. It receives plan.tsv (one line per report: public or security, the file,
                               the title), summary.md (counts only), public/<target>-<hash>.md (the text of a public issue) and
                               security/<target>-<hash>.json (the request that creates a draft security advisory).
          --known-public <file>   JSON that gh printed for the open issues (an array of objects with a title); repeatable.
          --known-security <file> JSON that gh printed for the security advisories (objects with a summary and a state); repeatable.
          --run-url <url>      The address of the workflow run, shown in each report (https, plain characters only).
          --max-issues <n>     Most reports per route and night. Default: 10; the rest are left for the next night.
        A finding becomes a draft security advisory unless it is a determinism difference, which becomes a public issue (FR-TST-503). A
        finding whose signature has an open report is left out. The reports hold the target, the kind, the signature, the minimized-input
        reference (path, size and SHA-256), the engine and the seed, and never the input or the message of the failure (FR-TST-241).
        The command makes no network call; the workflow opens the reports with gh. Exit codes: 0 plan written, 2 usage errors.
        """;

    /// <summary>Runs <c>report-findings</c>.</summary>
    /// <param name="args">The arguments, command first.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <returns>The exit code.</returns>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        string? findings = null;
        string? outDirectory = null;
        string? runUrl = null;
        int maxIssues = ReportFindingsOptions.DefaultMaxPerRoute;
        List<string> knownPublic = [];
        List<string> knownSecurity = [];

        for (int i = 1; i < args.Count; i++)
        {
            string arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                return Fail(error, $"unexpected argument '{arg}'.");
            }

            if (i + 1 >= args.Count)
            {
                return Fail(error, $"{arg} needs a value.");
            }

            string value = args[++i];
            switch (arg)
            {
                case "--findings":
                    findings = value;
                    break;
                case "--out":
                    outDirectory = value;
                    break;
                case "--known-public":
                    knownPublic.Add(value);
                    break;
                case "--known-security":
                    knownSecurity.Add(value);
                    break;
                case "--run-url":
                    if (!FindingReporter.IsPlainHttpsUrl(value))
                    {
                        return Fail(error, $"--run-url has the invalid value '{value}'; use an https address of plain characters.");
                    }

                    runUrl = value;
                    break;
                case "--max-issues":
                    if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out maxIssues) || maxIssues < 1)
                    {
                        return Fail(error, $"--max-issues has the invalid value '{value}'.");
                    }

                    break;
                default:
                    return Fail(error, $"unknown option '{arg}'.");
            }
        }

        if (findings is null || outDirectory is null)
        {
            return Fail(error, "report-findings needs --findings <dir> and --out <dir>.");
        }

        if (!Directory.Exists(findings))
        {
            return Fail(error, $"the finding store '{findings}' does not exist.");
        }

        HashSet<string> securityKeys;
        HashSet<string> publicKeys;
        try
        {
            securityKeys = ReadKnown(knownSecurity);
            publicKeys = ReadKnown(knownPublic);
        }
        catch (Exception exception) when (exception is FormatException or IOException or UnauthorizedAccessException)
        {
            return Fail(error, exception.Message);
        }

        var options = new ReportFindingsOptions
        {
            KnownSecurity = securityKeys,
            KnownPublic = publicKeys,
            MaxPerRoute = maxIssues,
            RunUrl = runUrl,
        };
        FindingReportPlan plan = FindingReporter.Plan(new FindingStore(findings).Load(), options);
        try
        {
            plan.Write(outDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Fail(error, $"cannot write the plan to '{outDirectory}': {exception.Message}");
        }

        output.WriteLine(plan.ToSummary());
        return Program.Success;
    }

    private static HashSet<string> ReadKnown(List<string> files)
    {
        HashSet<string> keys = new(StringComparer.Ordinal);
        foreach (string file in files)
        {
            try
            {
                keys.UnionWith(FindingReporter.ReadKnown(File.ReadAllText(file)));
            }
            catch (FormatException exception)
            {
                throw new FormatException($"'{file}': {exception.Message}", exception);
            }
        }

        return keys;
    }

    private static int Fail(TextWriter error, string message)
    {
        error.WriteLine("PowerSharp.Fuzz: " + message);
        return Program.UsageError;
    }
}
