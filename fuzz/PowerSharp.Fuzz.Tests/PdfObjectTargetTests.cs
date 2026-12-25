// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the PDF object syntax fuzz target (T31.02.04, T31.02.06, NFR-NFR-170): the outcome flags of known inputs, the limits it parses under, and the
/// seeds, which pass the oracle.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-025")]
[Requirement("FR-IMP-030")]
public sealed class PdfObjectTargetTests
{
    // The flags of the outcome label (PdfObjectTarget.Flags), written out here.
    private const int Indirect = 1;
    private const int Stream = 2;
    private const int LengthCorrected = 4;
    private const int Recovered = 8;
    private const int Limit = 16;
    private const int Header = 32;
    private const int Date = 64;

    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("pdf-objects", out IFuzzTarget? target), "The target 'pdf-objects' is not registered.");
        return target;
    }

    private static FuzzRunResult Run(string text)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target().Run(Encoding.Latin1.GetBytes(text), scope);
    }

    private static string Label(int flags)
    {
        return "ok-" + flags.ToString("x2", System.Globalization.CultureInfo.InvariantCulture);
    }

    // The files of fuzz/seeds/pdf-objects, the corpus that a campaign starts from.
    private static List<byte[]> SeedFiles()
    {
        string? seeds = FuzzFolders.Find(FuzzFolders.Seeds);
        Assert.IsNotNull(seeds, "fuzz/seeds was not found above the test assembly.");
        string folder = Path.Combine(seeds, "pdf-objects");
        Assert.IsTrue(Directory.Exists(folder), "fuzz/seeds/pdf-objects does not exist.");
        return [.. Directory.EnumerateFiles(folder, "*.bin").OrderBy(static path => path, StringComparer.Ordinal).Select(File.ReadAllBytes)];
    }

    [TestMethod]
    public void CreateDefault_RegistersThePdfObjectTarget()
    {
        IFuzzTarget target = Target();

        Assert.AreEqual(FuzzInputFormat.Text, target.InputFormat);
        Assert.IsTrue(target.CheckDeterminism);
        Assert.IsNotEmpty(target.Dictionary);
        Assert.IsGreaterThan(5, target.Seeds.Count);
    }

    [TestMethod]
    public void Limits_AreSmallEnoughForTheEnginesInputs()
    {
        Assert.AreEqual(16, PdfObjectTarget.Limits.MaxObjectNesting);
        Assert.AreEqual(256L, PdfObjectTarget.Limits.MaxStringBytes);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Outcomes_FlagWhatTheInputReached()
    {
        Assert.AreEqual(Label(0), Run("<< /A 1 >> [1 2 R]").Outcome);
        Assert.AreEqual(2, Run("<< /A 1 >> [1 2 R]").Elements);
        Assert.AreEqual(Label(Indirect), Run("1 0 obj 5 endobj").Outcome);
        Assert.AreEqual(Label(Indirect | Stream), Run("1 0 obj <</Length 3>> stream\nabc\nendstream endobj").Outcome);
        Assert.AreEqual(Label(Indirect | Stream), Run("2 0 obj 3 endobj 1 0 obj <</Length 2 0 R>> stream\nabc\nendstream endobj").Outcome);
        Assert.AreEqual(Label(Indirect | Stream | LengthCorrected), Run("1 0 obj <</Length 9>> stream\nabc\nendstream endobj").Outcome);
        Assert.AreEqual(Label(Recovered), Run("[1 2").Outcome);
        Assert.AreEqual(Label(Limit), Run(new string('[', 17) + new string(']', 17)).Outcome);
        Assert.AreEqual(Label(Limit), Run("(" + new string('x', 257) + ")").Outcome);
        Assert.AreEqual(Label(Header), Run("%PDF-1.7\n").Outcome);
        Assert.AreEqual(Label(Date), Run("(D:20231005143015+05'30)").Outcome);
        Assert.AreEqual(Label(Recovered), Run("trailer").Outcome);
    }

    [TestMethod]
    public void Digest_IsTheSameForTheSameBytes()
    {
        const string Text = "1 0 obj << /Title <FEFF001B656E001B0041> /D (D:2023) /N /A#20B /R 1.5 >> endobj";

        Assert.AreEqual(Run(Text).Digest, Run(Text).Digest);
        Assert.IsNotNull(Run(Text).Digest);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void BuiltInSeeds_PassTheOracle()
    {
        foreach (ReadOnlyMemory<byte> seed in Target().Seeds)
        {
            FuzzExecution execution = Engine.RunInput(Target(), seed.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    public void SeedFiles_PassTheOracle()
    {
        List<byte[]> files = SeedFiles();

        Assert.IsGreaterThan(3, files.Count);
        foreach (byte[] file in files)
        {
            FuzzExecution execution = Engine.RunInput(Target(), file);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    public void ShortCampaign_FindsNothing()
    {
        FuzzCampaignResult result = new Engine().Run(Target(), new FuzzCampaignOptions { Seed = 20261218, MaxInputs = 3_000, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings, string.Join(Environment.NewLine, result.Findings.Select(static f => $"{f.Kind} {f.Message}")));
        Assert.IsGreaterThan(Target().Seeds.Count, result.Corpus.Count);
    }
}
