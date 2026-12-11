// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Release;

namespace PowerSharp.Fuzz.Campaign;

/// <summary>The command line of the release fuzzing gate, <c>gate</c> (T36.23.04, FR-TST-243).</summary>
internal static class FuzzGateCommand
{
    /// <summary>The name of the command.</summary>
    public const string Name = "gate";

    /// <summary>Exit code when the gate refuses the release.</summary>
    public const int Refused = 1;

    /// <summary>The usage text of the command, for the help of the tool.</summary>
    public const string Usage = """
        Options of gate:
          --version <v>        The version or tag that is about to be published, such as v1.0.0. Required.
          --statistics <dir>   The folder with campaign-statistics.json of the nightly campaigns (the downloaded artifact fuzz-campaign-report). Required.
          --open-public <file>   JSON that gh printed for the open issues (an array of objects with a title). Required, repeatable.
          --open-security <file> JSON that gh printed for the security advisories (objects with a summary and a state). Required, repeatable.
          --enforce            Apply the gate to a version that it does not apply to (a preview, a release candidate, 0.x), for a dry run.
        The gate applies to a stable version of 1.0.0 or later. Then every registered target needs at least 24 cumulative campaign hours,
        no open report of a finding, and no finding in its last recorded night; a report of a target that is not registered also refuses
        the release (FR-TST-243). Both lists of reports are required, empty or not, and an empty file is not a list, so a listing that
        failed or was skipped cannot let a release through. The output names no signature or input, only counts.
        Exit codes: 0 the gate passes or does not apply, 1 the release is refused, 2 usage errors or unreadable input.
        """;

    /// <summary>Runs <c>gate</c>.</summary>
    /// <param name="args">The arguments, command first.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="registry">The registered targets.</param>
    /// <returns>The exit code.</returns>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error, TargetRegistry registry)
    {
        string? version = null;
        string? statisticsFolder = null;
        bool enforce = false;
        List<string> openPublic = [];
        List<string> openSecurity = [];

        for (int i = 1; i < args.Count; i++)
        {
            string arg = args[i];
            if (arg == "--enforce")
            {
                enforce = true;
                continue;
            }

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
                case "--version":
                    version = value;
                    break;
                case "--statistics":
                    statisticsFolder = value;
                    break;
                case "--open-public":
                    openPublic.Add(value);
                    break;
                case "--open-security":
                    openSecurity.Add(value);
                    break;
                default:
                    return Fail(error, $"unknown option '{arg}'.");
            }
        }

        if (version is null || statisticsFolder is null || openPublic.Count == 0 || openSecurity.Count == 0)
        {
            return Fail(error, "gate needs --version, --statistics, --open-public and --open-security.");
        }

        try
        {
            if (!FuzzGate.Applies(version) && !enforce)
            {
                output.Write(FuzzGate.Evaluate(version, [], new FuzzStatistics(), new HashSet<string>(StringComparer.Ordinal)).ToMarkdown());
                return Program.Success;
            }

            if (!File.Exists(Path.Combine(statisticsFolder, FuzzStatistics.FileName)))
            {
                return Fail(error, $"the folder '{statisticsFolder}' has no {FuzzStatistics.FileName}.");
            }

            HashSet<string> open = new(StringComparer.Ordinal);
            foreach (string file in openPublic.Concat(openSecurity))
            {
                open.UnionWith(ReadOpenReports(file));
            }

            var statistics = FuzzStatistics.Load(statisticsFolder);
            FuzzGateReport report = FuzzGate.Evaluate(version, [.. registry.Targets.Select(static target => target.Name)], statistics, open, enforce);
            output.Write(report.ToMarkdown());
            return report.Passed ? Program.Success : Refused;
        }
        catch (Exception exception) when (exception is FormatException or IOException or UnauthorizedAccessException)
        {
            return Fail(error, exception.Message);
        }
    }

    private static HashSet<string> ReadOpenReports(string file)
    {
        string json;
        try
        {
            json = File.ReadAllText(file, Encoding.UTF8);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new FormatException($"the list of reports '{file}' does not exist.", exception);
        }

        if (string.IsNullOrWhiteSpace(json))
        {
            throw new FormatException($"the list of reports '{file}' is empty; a listing that failed gives no evidence that nothing is open.");
        }

        try
        {
            return FindingReporter.ReadKnown(json);
        }
        catch (FormatException exception)
        {
            throw new FormatException($"'{file}': {exception.Message}", exception);
        }
    }

    private static int Fail(TextWriter error, string message)
    {
        error.WriteLine("PowerSharp.Fuzz: " + message);
        return Program.UsageError;
    }
}
