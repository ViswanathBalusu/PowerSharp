// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Reporting;
using PowerSharp.Testing.Visual;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.RoundTrip;

/// <summary>
/// The outputs of the PPTX round trip in PowerPoint (T36.15.05, FR-TST-097). The nightly job of the reference runner names the tool in
/// <see cref="PowerPointOpenCheck.CommandVariable"/>; without it the test is inconclusive, because nothing but PowerPoint can say whether PowerPoint repairs a file.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-TST-097")]
public sealed class PowerPointOpenCheckTests
{
    private const string Harness = "powerpoint-open";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DoNotParallelize]
    public void Outputs_OpenInPowerPointWithoutRepair()
    {
        if (Environment.GetEnvironmentVariable(PowerPointOpenCheck.CommandVariable) is not { Length: > 0 } tool)
        {
            Assert.Inconclusive($"Set {PowerPointOpenCheck.CommandVariable} to powersharp-reference-render.dll on a computer with PowerPoint (the nightly workflow does on the reference runner).");
            return;
        }

        // The round-trip subset has no members yet, so the query of PptxRoundTripTests selects the files.
        CorpusFile[] files = [.. CorpusApi.Query("format:pptx and not hostile and not malformed").Where(static file => file.IsCached && file.OpensWithoutRepair)];
        List<RoundTripOutput> outputs = [];
        List<string> notSaved = [];
        foreach (CorpusFile file in files)
        {
            try
            {
                using var presentation = Presentation.Load(new MemoryStream(file.ReadAllBytes(), writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
                using MemoryStream output = new();
                presentation.Save(output, DocumentFormat.Pptx);
                outputs.Add(new RoundTripOutput(file.Id, file.Format, output.ToArray(), presentation.Slides.Count));
            }
            catch (PowerSharpException exception)
            {
                // PptxRoundTripTests fails for it.
                notSaved.Add(file.Id + ": " + exception.Message);
            }
        }

        string folder = Path.Combine(TestContext.TestRunResultsDirectory ?? Path.GetTempPath(), "powerpoint-open-check");
        _ = PowerPointOpenCheck.Write(outputs, folder);

        RoundTripReport report = PowerPointOpenCheck.Judge(PowerPointOpenCheck.Run(tool, CorpusApi.Default.RepositoryRoot, folder));

        TestContext.WriteLine(report.ToString());
        SarifRunBuilder sarif = HarnessRules.Create(HarnessRules.RoundTripHarness);
        foreach (RoundTripFileResult result in report.Results)
        {
            foreach (RoundTripFinding finding in result.Failures)
            {
                _ = sarif.AddFinding(new HarnessFinding(finding.RuleId, result.Id + ": " + finding.Actual, result.Id.Split('/')[0], result.Id.Split('/')[^1]));
            }
        }

        File.WriteAllText(Path.Combine(folder, "powerpoint-open.sarif"), SarifLog.Create(sarif.WithInvocation(new HarnessInvocation(Harness, new Dictionary<string, string>())).Build()).ToJson());
        var known = KnownIssueList.Load(CorpusApi.Default.RepositoryRoot);
        RoundTripFileResult[] unknown = [.. report.Results.Where(result => result.Outcome == RoundTripOutcome.Failed && !known.Suppresses(Harness, result))];
        Assert.IsEmpty(unknown, report.ToString());
        Assert.IsEmpty(known.Expired(Harness), "Expired known issues.");
        if (notSaved.Count > 0 || !report.Results.Any(static result => result.Outcome == RoundTripOutcome.Passed) || report.Results.Any(static result => result.Outcome == RoundTripOutcome.Skipped))
        {
            Assert.Inconclusive("Not every output was opened. " + report + "\n" + string.Join('\n', notSaved));
        }
    }
}
