// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Fuzz;
using PowerSharp.Fuzz.Mutators;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Packaging;

/// <summary>
/// The differential tests of the ZIP pre-scan against <see cref="System.IO.Compression.ZipArchive"/> (T06.12.02, TR-PKG-002). The comparison and the
/// rules that explain a difference are the fuzz target <c>zip-differential</c>; here it runs on every archive of the corpus and on 100,000 archives
/// mutated from the seeds with a fixed seed, so that a failure reproduces.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Fuzz)]
[Requirement("TR-PKG-002")]
public sealed class ZipDifferentialTests
{
    private const int FuzzedArchives = 100_000;
    private const int MaxLength = 4096;

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("zip-differential", out IFuzzTarget? target), "zip-differential is registered.");
        return target;
    }

    private static FuzzRunResult Run(IFuzzTarget target, byte[] input)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return target.Run(input, scope);
    }

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void EveryArchiveOfTheCorpus_DiffersOnlyByADocumentedRule()
    {
        IFuzzTarget target = Target();
        var failures = new List<string>();
        int run = 0;
        foreach (CorpusFile file in CorpusApi.Default.Files.Where(static f => f.IsCached))
        {
            byte[] input = file.ReadAllBytes();
            if (input is not [(byte)'P', (byte)'K', ..])
            {
                continue;
            }

            TestContext.CancellationToken.ThrowIfCancellationRequested();
            run++;
            try
            {
                FuzzRunResult result = Run(target, input);
                if (result.Outcome != "ok")
                {
                    TestContext.WriteLine(file.Id + ": " + result.Outcome);
                }
            }
            catch (InvalidOperationException exception)
            {
                failures.Add(file.Id + ": " + exception.Message);
            }
        }

        if (run == 0)
        {
            Assert.Inconclusive("No ZIP file of the corpus is in the cache (corpus/.cache).");
        }

        TestContext.WriteLine($"{run} archives of the corpus.");
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void HundredThousandFuzzedArchives_DifferOnlyByADocumentedRule()
    {
        IFuzzTarget target = Target();
        IMutator[] mutators = [.. DefaultMutators.All.Where(m => m.AppliesTo(target.InputFormat))];
        byte[][] dictionary = [.. target.Dictionary.Select(static t => System.Text.Encoding.Latin1.GetBytes(t))];
        var context = new MutationContext(new FuzzRandom(612_002), MaxLength, dictionary);
        var outcomes = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var failures = new SortedDictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < FuzzedArchives; i++)
        {
            byte[] input = target.Seeds[i % target.Seeds.Count].ToArray();
            int steps = 1 + context.Random.Next(3);
            for (int step = 0; step < steps; step++)
            {
                input = mutators[context.Random.Next(mutators.Length)].Mutate(input, context);
            }

            TestContext.CancellationToken.ThrowIfCancellationRequested();
            try
            {
                string outcome = Run(target, input).Outcome ?? string.Empty;
                outcomes[outcome] = outcomes.GetValueOrDefault(outcome) + 1;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // One input for each kind of failure is enough to find it.
                string message = exception.GetType().Name + " " + exception.Message;
                string kind = string.Concat(message.Where(static c => !char.IsDigit(c)));
                failures.TryAdd(kind, i.ToString(CultureInfo.InvariantCulture) + ": " + message + " input " + Convert.ToBase64String(input));
            }
        }

        foreach ((string outcome, int count) in outcomes)
        {
            TestContext.WriteLine($"{count} {outcome}");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Values.Take(10)));

        // The comparison must have had something to compare.
        Assert.IsGreaterThan(FuzzedArchives / 10, outcomes.Where(static o => !o.Key.Contains("reject", StringComparison.Ordinal)).Sum(static o => o.Value));
    }
}
