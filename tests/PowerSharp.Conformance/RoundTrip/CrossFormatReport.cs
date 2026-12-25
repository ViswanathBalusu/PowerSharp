// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Testing.Reporting;

namespace PowerSharp.Conformance.RoundTrip;

/// <summary>The results of a chain of formats, in the order of the files (FR-TST-096).</summary>
public sealed class CrossFormatReport
{
    /// <summary>The name of the harness in SARIF logs and on the dashboard.</summary>
    public const string Harness = "powersharp-crossformat";

    /// <summary>The property of a SARIF result that has the number of differences that a rule of the profile accepted in a file.</summary>
    public const string AcceptedDifferences = "acceptedDifferences";

    private const string AcceptedLossName = "AcceptedLoss";

    private readonly IReadOnlyList<string> _formats;
    private readonly CrossFormatProfile _profile;

    internal CrossFormatReport(IReadOnlyList<string> formats, CrossFormatProfile profile, IReadOnlyList<CrossFormatFileResult> files)
    {
        _formats = formats;
        _profile = profile;
        Files = files;
        Results = new RoundTripReport("files through " + string.Join(" to ", formats), formats[0], [.. files.Select(static file => file.Result)]);
        LossesByRule = new SortedDictionary<string, int>(
            files.SelectMany(static file => file.Result.AcceptedCounts)
                .Where(count => profile.Rules.Any(rule => rule.Id == count.Key))
                .GroupBy(static count => count.Key, StringComparer.Ordinal)
                .ToDictionary(static group => group.Key, static group => group.Sum(static count => count.Value), StringComparer.Ordinal),
            StringComparer.Ordinal);
    }

    /// <summary>Gets the result of each file with the losses that were reported for it.</summary>
    public IReadOnlyList<CrossFormatFileResult> Files { get; }

    /// <summary>Gets the results as those of a round trip, for the reports of the harness.</summary>
    public RoundTripReport Results { get; }

    /// <summary>Gets the number of differences in all files that each rule of the profile accepted. A rule that accepted none is not there.</summary>
    public IReadOnlyDictionary<string, int> LossesByRule { get; }

    /// <summary>Ends the test as <see cref="RoundTripReport.AssertSucceeded"/> does.</summary>
    public void AssertSucceeded()
    {
        Results.AssertSucceeded();
    }

    /// <summary>
    /// Gives the results as a SARIF run (T36.25.03, FR-TST-481), which the dashboard of the night reads: a result for each difference that no rule accepts, and for each file and
    /// rule of the profile a note with the number of differences that the rule accepted there. The rules of the profile stand in the rule table next to those of the round trip.
    /// </summary>
    /// <param name="toolVersions">The versions of the tools of the run by name; <see langword="null"/> for none.</param>
    /// <returns>The run. Its subset is the chain, for example <c>pptx-ppt-pptx</c>, and its counts are those of the files that were compared, that a step refused and that were skipped.</returns>
    public SarifRun ToSarif(IReadOnlyDictionary<string, string>? toolVersions = null)
    {
        var sarif = new SarifRunBuilder(
            Harness,
            [.. HarnessRules.RoundTrip, .. _profile.Rules.Select(static rule => new HarnessRule(rule.Id, AcceptedLossName, rule.Description, SarifLevel.Note, "FR-TST-096"))]);
        foreach (CrossFormatFileResult file in Files)
        {
            foreach (RoundTripFinding finding in file.Result.Failures)
            {
                string part = finding.Part == PackageComparer.PackagePlace ? string.Empty : finding.Part.Trim('/');
                _ = sarif.AddFinding(Place(new HarnessFinding(finding.RuleId, DiffReportWriter.WithoutPaths(finding.ToString()), file.Result.Id, part)));
            }

            foreach (CrossFormatRule rule in _profile.Rules.Where(rule => file.Result.AcceptedCounts.ContainsKey(rule.Id)))
            {
                _ = sarif.AddFinding(Place(new HarnessFinding(
                    rule.Id,
                    rule.Description,
                    file.Result.Id,
                    Metrics: new Dictionary<string, double> { [AcceptedDifferences] = file.Result.AcceptedCounts[rule.Id] })));
            }
        }

        int refused = Files.Count(static file => file.Result.Outcome == RoundTripOutcome.NotSupported);
        int skipped = Files.Count(static file => file.Result.Outcome == RoundTripOutcome.Skipped);
        return sarif.WithInvocation(new HarnessInvocation(string.Join('-', _formats), toolVersions ?? new Dictionary<string, string>())
        {
            Counts = new Dictionary<string, double> { ["files"] = Files.Count - refused - skipped, ["notSupported"] = refused, ["skipped"] = skipped },
        }).Build();
    }

    /// <summary>Gives the counts, the findings of the files that did not pass, and what was lost by rule.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        StringBuilder text = new(Results.ToString());
        foreach (CrossFormatRule rule in _profile.Rules.Where(rule => LossesByRule.ContainsKey(rule.Id)))
        {
            int files = Files.Count(file => file.Result.AcceptedCounts.ContainsKey(rule.Id));
            text.Append(CultureInfo.InvariantCulture, $"\n{rule.Id}: {LossesByRule[rule.Id]} in {files} files: {rule.Description}");
        }

        return text.ToString();
    }

    // An ID of the manifest is a group and a name. The log has them as two segments, which the dashboard puts together again with the manifest.
    private static HarnessFinding Place(HarnessFinding finding)
    {
        string[] id = finding.CorpusId.Split('/', 2);
        string part = string.Join('/', id.Skip(1).Append(finding.Part).Where(static segment => !string.IsNullOrEmpty(segment)));
        return finding with { CorpusId = id[0], Part = part.Length == 0 ? null : part };
    }
}
