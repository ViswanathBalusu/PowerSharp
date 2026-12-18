// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Fuzz;
using PowerSharp.Fuzz.Regressions;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Fuzz;

/// <summary>
/// The replay of the minimized findings of the PPTX reader (T21.18.03, TR-PPTX-012): every <c>.bin</c> file of <c>fuzz/regressions/pptx-reader/</c> runs
/// again in the PR suite, in two ways, and must load or fail with a documented exception in both.
/// </summary>
/// <remarks>
/// <para>
/// The folder is read, not listed here: a finding becomes a regression input with <c>PowerSharp.Fuzz promote</c> once it is fixed
/// (<c>fuzz/regressions/README.md</c>), and the next run of these tests replays it without a change to the code. The replay of the target is the one of
/// <see cref="RegressionCorpus"/> (the stages of the reader, judged by the oracle of FR-TST-213); the replay of the public entry point loads the package
/// with <see cref="Presentation.Load(ReadOnlyMemory{byte}, LoadOptions?)"/> under <see cref="ResourceLimits.Untrusted"/>, where the documented outcomes are a
/// loaded presentation or a <see cref="PowerSharpException"/> (the exceptions of the API), and anything else is a finding. The generic replay of every target
/// is <see cref="FuzzRegressionTests"/>; this class adds the check of the load and a guard that the folder of the PPTX reader exists and is not empty.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Fuzz)]
[Requirement("TR-PPTX-012")]
public sealed class PptxFuzzReplayTests
{
    private const string TargetName = "pptx-reader";

    private static string FolderPath()
    {
        string? root = RegressionCorpus.FindDefaultRoot();
        Assert.IsNotNull(root, "fuzz/regressions was not found above " + AppContext.BaseDirectory + ".");
        return Path.Combine(root, TargetName);
    }

    private static string[] InputFiles()
    {
        string folder = FolderPath();
        Assert.IsTrue(Directory.Exists(folder), "The folder of the PPTX reader regressions is missing: " + folder);
        return [.. Directory.GetFiles(folder, "*" + RegressionCorpus.InputExtension).Order(StringComparer.Ordinal)];
    }

    [TestMethod]
    public void Folder_IsThere_HoldsAReadme_AndAtLeastOneInput()
    {
        string folder = FolderPath();

        Assert.IsTrue(Directory.Exists(folder), "The folder of the PPTX reader regressions is missing: " + folder);
        Assert.IsTrue(File.Exists(Path.Combine(folder, RegressionCorpus.ReadmeFileName)), "The folder has no README.md that says what its inputs are.");
        Assert.IsNotEmpty(InputFiles(), "The folder has no input, so the replay would run nothing; the hand-made inputs of T21.18.03 must stay.");
    }

    [TestMethod]
    public void EveryInput_PassesTheOracleOfThePptxReaderTarget()
    {
        string[] files = InputFiles();

        RegressionReport report = new RegressionCorpus(Path.GetDirectoryName(FolderPath())!).Run(TargetRegistry.CreateDefault(), TargetName);

        string[] ownProblems = [.. report.Problems.Where(static problem => problem.StartsWith(TargetName + "/", StringComparison.Ordinal))];
        Assert.IsEmpty(ownProblems, string.Join('\n', ownProblems));
        Assert.HasCount(files.Length, report.Results, "An input of the folder did not run:\n" + report.Describe());
        Assert.IsEmpty(report.Failures, "A fixed finding of the PPTX reader came back:\n" + report.Describe());
    }

    [TestMethod]
    public void EveryInput_LoadsOrFailsWithADocumentedException_ThroughPresentationLoad()
    {
        var options = new LoadOptions { Format = DocumentFormat.Pptx, Limits = ResourceLimits.Untrusted };
        List<string> failures = [];

        foreach (string file in InputFiles())
        {
            byte[] content = File.ReadAllBytes(file);
            try
            {
                using var presentation = Presentation.Load(content, options);
                Assert.IsNotNull(presentation);
            }
            catch (PowerSharpException)
            {
                // A documented failure: the exception of the API.
            }
            catch (Exception exception)
            {
                failures.Add(string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(file)}: {exception.GetType().FullName}: {exception.Message}"));
            }
        }

        Assert.IsEmpty(failures, "Presentation.Load threw an exception that the API does not document:\n" + string.Join('\n', failures));
    }
}
