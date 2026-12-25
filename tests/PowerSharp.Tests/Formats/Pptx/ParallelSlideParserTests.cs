// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Benchmarks.Pptx;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives.Threading;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// A load on several threads gives what a sequential one gives (T21.21.01, FR-PPTX-034): the same full view of the deck, the same diagnostics in the same order, the same repairs and the same saved bytes, or the same failure.
/// </summary>
[TestClass]
[Requirement("FR-PPTX-034")]
public sealed class ParallelSlideParserTests
{
    private const int Degree = 4;
    private static readonly TestClock s_clock = new();

    public static IEnumerable<object[]> FixtureIds => RepairFixtureCatalog.Fixtures.Select(static fixture => new object[] { fixture.Id });

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void CountWorkers_IsOneLessThanTheDegree()
    {
        Assert.AreEqual(0, ParallelSlideParser.CountWorkers(new LoadOptions()));
        Assert.AreEqual(ParallelismPolicy.EffectiveDegree(Degree) - 1, ParallelSlideParser.CountWorkers(new LoadOptions { MaxDegreeOfParallelism = Degree }));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DynamicData(nameof(FixtureIds))]
    public void Load_RepairFixture_IsTheSequentialLoad(string id)
    {
        AssertSame(RepairFixturePackages.Build(id), id);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_LargerDeck_IsTheSequentialLoad()
    {
        AssertSame(PptxBenchmarkSupport.CreateTextHeavyDeck(slideCount: 100, paragraphsPerSlide: 12), "text");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_DamagedPackage_IsTheSequentialLoad()
    {
        byte[] package = new RepairDeck().Build().Build();
        for (int at = 7; at < package.Length; at += Math.Max(1, package.Length / 150))
        {
            byte[] damaged = [.. package];
            damaged[at] ^= 0x10;
            AssertSame(damaged, at.ToString(CultureInfo.InvariantCulture));
        }
    }

    // Each limit is met at some part of the deck, by the package, a part or the model.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_LimitExceeded_IsTheSequentialLoad()
    {
        byte[] package = new RepairDeck().Build().Build();
        for (long total = 2000; total < 60_000; total += 1500)
        {
            AssertSame(package, "total " + total.ToString(CultureInfo.InvariantCulture), ResourceLimits.Server with { MaxTotalUncompressedBytes = total });
        }

        foreach (long part in new long[] { 200, 500, 1000, 2000, 4000 })
        {
            AssertSame(package, "part " + part.ToString(CultureInfo.InvariantCulture), ResourceLimits.Server with { MaxXmlPartBytes = part });
        }

        foreach (int depth in new[] { 2, 4, 6, 8, 10 })
        {
            AssertSame(package, "depth " + depth.ToString(CultureInfo.InvariantCulture), ResourceLimits.Server with { MaxXmlDepth = depth });
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-PPTX-007")]
    public void Load_TokenCancelledDuringTheLoad_ThrowsForThatToken()
    {
        byte[] package = new RepairDeck().Build().Build();
        var options = new LoadOptions { MaxDegreeOfParallelism = Degree };
        int parts = 0;
        using (PptxPresentationLoader.Load(new MemoryStream(package), DocumentFormat.Pptx, options, new Reports(() => parts++)))
        {
        }

        for (int at = 1; at < parts; at++)
        {
            using var cancellation = new CancellationTokenSource();
            using var stream = new MemoryStream(package);
            int left = at;
            var progress = new Reports(() =>
            {
                if (--left == 0)
                {
                    cancellation.Cancel();
                }
            });
            try
            {
                using Presentation finished = PptxPresentationLoader.Load(stream, DocumentFormat.Pptx, options, progress, cancellation.Token);
                Assert.IsGreaterThanOrEqualTo(parts - 8, at, "A load that is cancelled early does not finish.");
            }
            catch (OperationCanceledException exception)
            {
                Assert.AreEqual(cancellation.Token, exception.CancellationToken);
            }

            Assert.IsTrue(stream.CanRead);
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    [Timeout(TestTimeouts.Slow)] // It reads every deck of the corpus, so it grows with it.
    public void Load_CorpusDecks_AreTheSequentialLoads()
    {
        CorpusFile[] decks = [.. Corpus.Query("format:pptx").Where(static file => file.IsCached)];
        if (decks.Length == 0)
        {
            Assert.Inconclusive("No PPTX deck is in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        foreach (CorpusFile deck in decks)
        {
            AssertSame(deck.ReadAllBytes(), deck.Id);
        }
    }

    private static void AssertSame(byte[] package, string message, ResourceLimits? limits = null)
    {
        (string sequential, byte[] saved) = Outcome(package, 1, limits);
        (string parallel, byte[] parallelSaved) = Outcome(package, Degree, limits);
        Assert.AreEqual(sequential, parallel, message);
        Assert.IsTrue(saved.AsSpan().SequenceEqual(parallelSaved), message);
    }

    // What a load gives, as text: the failure, or the diagnostics, the repairs and the whole view; and the bytes of a save.
    private static (string Text, byte[] Saved) Outcome(byte[] package, int degree, ResourceLimits? limits)
    {
        var text = new StringBuilder();
        var sink = new RecordingDiagnosticsSink();
        byte[] saved = [];
        try
        {
            var options = new LoadOptions
            {
                Format = DocumentFormat.Pptx,
                MaxDegreeOfParallelism = degree,
                Limits = limits ?? ResourceLimits.Server,
                Diagnostics = new DiagnosticsOptions { Sink = sink },
                TimeProvider = s_clock, // The view shows the time of date fields.
            };
            using var presentation = Presentation.Load(package, options);
            foreach (LoadRepair repair in presentation.LoadReport.Repairs)
            {
                text.Append(repair.Code.Value).Append(' ').Append(repair.PartName).Append(' ').Append(repair.Occurrences).Append('\n');
            }

            text.Append(presentation.Describe(new DescribeOptions(DetailLevel.Full, IncludeHidden: true)).ToJson());
            using var target = new MemoryStream();
            presentation.Save(target, DocumentFormat.Pptx);
            saved = target.ToArray();
        }
        catch (Exception exception) when (exception is not UnitTestAssertException)
        {
            text.Append(exception.GetType()).Append(": ").Append(exception.Message);
        }

        foreach (Diagnostic diagnostic in sink.Diagnostics)
        {
            text.Append('\n').Append(diagnostic).Append(" @ ").Append(diagnostic.Location);
        }

        return (text.ToString(), saved);
    }

    private sealed class Reports(Action report) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            report();
        }
    }
}
