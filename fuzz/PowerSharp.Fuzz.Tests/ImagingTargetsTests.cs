// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Campaign;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the imaging fuzz targets (TR-IMG-017, T14.27.01 to T14.27.03): their seeds are inputs that decode, and nesting is bounded.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMG-017")]
public sealed class ImagingTargetsTests
{
    [TestMethod]
    [DataRow("image-png")]
    [DataRow("image-jpeg")]
    [DataRow("image-gif")]
    [DataRow("image-bmp")]
    [DataRow("image-tiff")]
    [DataRow("image-ico")]
    [DataRow("image-webp")]
    [DataRow("image-sniffer")]
    [DataRow("icc")]
    [DataRow("metafile-emf")]
    [DataRow("metafile-emfplus")]
    [DataRow("metafile-wmf")]
    [DataRow("svg")]
    public void EverySeed_IsAccepted(string name)
    {
        IFuzzTarget target = Target(name);

        foreach (ReadOnlyMemory<byte> seed in target.Seeds)
        {
            FuzzRunResult result = Run(target, seed.Span);

            Assert.IsGreaterThan(0, result.Elements, result.Outcome);
        }
    }

    [TestMethod]
    public void EverySeedOfTheSnifferCampaign_IsRecognized()
    {
        var sniffer = new SnifferTarget();

        foreach (ReadOnlyMemory<byte> seed in sniffer.Seeds)
        {
            Assert.AreNotEqual("unknown", Run(sniffer, seed.Span).Outcome, Convert.ToHexString(seed.Span[..Math.Min(40, seed.Length)]));
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-703")]
    public void MetafilesInsideEachOther_EndWithoutRunningDeeperThanTheLimit()
    {
        FuzzRunResult result = Run(Target("metafile-emfplus"), MetafileFormatTarget.Nested(64));

        Assert.IsGreaterThan(0, result.Elements, result.Outcome);
    }

    [TestMethod]
    [Requirement("FR-IMG-703")]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void DeeplyNestedAndExpandingSvg_IsRefusedOrCut_WithoutCrashing()
    {
        const string Ns = "xmlns='http://www.w3.org/2000/svg'";
        string deep = $"<svg {Ns}>" + string.Concat(Enumerable.Repeat("<g>", 100_000)) + string.Concat(Enumerable.Repeat("</g>", 100_000)) + "</svg>";
        string bomb = $"<svg {Ns} width='9' height='9'><defs><rect id='u0' width='1' height='1'/>" + string.Concat(Enumerable.Range(1, 40).Select(
            static i => FormattableString.Invariant($"<g id='u{i}'><use href='#u{i - 1}'/><use href='#u{i - 1}'/></g>"))) + "</defs><use href='#u40'/></svg>";

        foreach (string document in new[] { deep, bomb })
        {
            FuzzExecution execution = Engine.RunInput(Target("svg"), System.Text.Encoding.UTF8.GetBytes(document));

            Assert.IsNull(execution.Verdict.Primary);
        }
    }

    [TestMethod]
    [DataRow("image-png")]
    [DataRow("image-jpeg")]
    [DataRow("image-gif")]
    [DataRow("image-bmp")]
    [DataRow("image-tiff")]
    [DataRow("image-webp")]
    [DataRow("metafile-emf")]
    [DataRow("metafile-emfplus")]
    [DataRow("svg")]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-IMG-704")]
    public void SlowInputs_EndSoonAfterTheirCancellation(string name)
    {
        CancelResult result = CancelCommand.Measure(Target(name), corpus: null, slowest: 1, TimeSpan.FromMilliseconds(100));

        Assert.IsGreaterThan(0, result.Cancelled);
        Assert.IsLessThan(TimeSpan.FromMilliseconds(100), result.Longest);
    }

    [TestMethod]
    [Requirement("FR-IMG-704")]
    public void Cancel_ATargetThatGoesOn_Fails()
    {
        TargetRegistry registry = new TargetRegistry().Register(new DeafTarget());
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.AreEqual(Program.FindingsFound, CancelCommand.Run(["cancel", "--target", "deaf", "--milliseconds", "5"], output, error, registry));
        StringAssert.Contains(error.ToString(), "deaf went on for longer than 5 ms", StringComparison.Ordinal);
        Assert.AreEqual(Program.Success, CancelCommand.Run(["cancel", "--target", "deaf", "--milliseconds", "20000"], output, error, registry));
        Assert.AreEqual(Program.UsageError, CancelCommand.Run(["cancel"], output, error, registry));
        Assert.AreEqual(Program.UsageError, CancelCommand.Run(["cancel", "--target", "unknown"], output, error, registry));
    }

    [TestMethod]
    public void TheNightlyJob_RunsEveryImagingTarget()
    {
        string[] lines = File.ReadAllLines(Path.Combine(RepositoryRoot(), ".github", "workflows", "nightly.yml"));
        int job = Array.IndexOf(lines, "  fuzz-imaging:");
        int first = Array.IndexOf(lines, "        target:", job) + 1;
        string[] nightly = [.. lines.Skip(first).TakeWhile(static line => line.StartsWith("          - ", StringComparison.Ordinal)).Select(static line => line.Trim(' ', '-'))];

        string[] registered =
        [
            .. TargetRegistry.CreateDefault().Targets.Select(static target => target.Name)
                .Where(static name => (name.StartsWith("image-", StringComparison.Ordinal) && name != "image-import")
                    || name.StartsWith("metafile", StringComparison.Ordinal) || name is "svg" or "icc" or "ccitt"),
        ];
        CollectionAssert.AreEqual(registered, nightly);
    }

    private static string RepositoryRoot()
    {
        string? folder = AppContext.BaseDirectory;
        while (folder is not null && !File.Exists(Path.Combine(folder, "PowerSharp.slnx")))
        {
            folder = Path.GetDirectoryName(folder);
        }

        return folder ?? throw new InvalidOperationException("The tests run outside the repository.");
    }

    private static IFuzzTarget Target(string name)
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(name, out IFuzzTarget? target), name);
        return target;
    }

    private static FuzzRunResult Run(IFuzzTarget target, ReadOnlySpan<byte> input)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return target.Run(input, scope);
    }

    // Goes on for 40 ms after the cancellation, and tells that it was cancelled. It waits for the cancellation, because on a busy computer a fixed time can be over before it comes.
    private sealed class DeafTarget : IFuzzTarget
    {
        public string Name => "deaf";

        public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

        public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => [new byte[] { 1 }];

        public IReadOnlyList<string> Dictionary => [];

        public bool CheckDeterminism => false;

        public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
        {
            if (scope.CallerCancellation.CanBeCanceled)
            {
                _ = scope.CallerCancellation.WaitHandle.WaitOne(TimeSpan.FromSeconds(5));
            }

            Thread.Sleep(40);
            scope.Cancellation.ThrowIfCancellationRequested();
            return new FuzzRunResult(1);
        }
    }
}
