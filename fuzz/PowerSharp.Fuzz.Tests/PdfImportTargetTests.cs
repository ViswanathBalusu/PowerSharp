// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Import.Pdf;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the fuzz target of the PDF import with its options (T31.23.02): what the seeds reach, that every option can be chosen, and that the seeds pass the oracle.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMP-010")]
public sealed class PdfImportTargetTests
{
    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("pdf-import", out IFuzzTarget? target), "The target 'pdf-import' is not registered.");
        return target;
    }

    private static string? Outcome(ReadOnlySpan<byte> input)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target().Run(input, scope).Outcome;
    }

    [TestMethod]
    public void Seeds_ReachWhatTheyAreFor()
    {
        string[] expected = ["ok-editable-table-text-sections", "ok-editable-table", "ok-picture", "ok-pictureWithText-text", "ok-editable-text"];
        Assert.AreEqual(string.Join(' ', expected), string.Join(' ', Target().Seeds.Select(static seed => Outcome(seed.Span))));
        Assert.StartsWith("ok-", Outcome([])!);
        Assert.StartsWith("ok-", Outcome(Encoding.ASCII.GetBytes("no objects"))!);
    }

    [TestMethod]
    public void EveryValueOfEveryOption_CanBeChosen()
    {
        // Each bit alone, and the two or four bits of an option together, reach all its values; every combination is valid.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (uint low = 0; low <= ushort.MaxValue; low += 1)
        {
            PdfImportOptions options = PdfImportTarget.Options(low);
            foreach (Enum value in (Enum[])[options.Mode, options.TextMode, options.TextGrouping, options.InvisibleText, options.Annotations, options.Fit, options.PageBox])
            {
                _ = seen.Add(value.GetType().Name + "." + value);
            }
        }

        foreach (Type type in (Type[])[typeof(PdfImportMode), typeof(PdfTextMode), typeof(TextGrouping), typeof(InvisibleTextPolicy), typeof(PdfAnnotationPolicy), typeof(PageFit), typeof(PdfPageBox)])
        {
            foreach (object value in Enum.GetValues(type))
            {
                // Auto is refused by every public method.
                if (value is PdfImportMode.Auto)
                {
                    Assert.DoesNotContain("PdfImportMode.Auto", seen);
                    continue;
                }

                Assert.Contains(type.Name + "." + value, seen);
            }
        }

        for (int bit = 0; bit < 16; bit++)
        {
            PdfImportTarget.Options(1u << (16 + bit)).Validate();
        }

        PdfImportTarget.Options(uint.MaxValue).Validate();
    }

    [TestMethod]
    public void BuiltInSeeds_PassTheOracle()
    {
        foreach (ReadOnlyMemory<byte> seed in Target().Seeds)
        {
            FuzzExecution execution = Engine.RunInput(Target(), seed.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void ShortCampaign_FindsNothing()
    {
        FuzzCampaignResult result = new Engine().Run(Target(), new FuzzCampaignOptions { Seed = 20261224, MaxInputs = 500, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings, string.Join(Environment.NewLine, result.Findings.Select(static f => $"{f.Kind} {f.Message}")));
        Assert.IsGreaterThan(Target().Seeds.Count, result.Corpus.Count);
    }
}
