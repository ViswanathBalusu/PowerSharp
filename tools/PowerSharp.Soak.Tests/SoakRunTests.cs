// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.CorpusGen;

namespace PowerSharp.Soak.Tests;

/// <summary>The run itself (T35.10.01): it works on the decks, keeps the samples, and reports what goes wrong.</summary>
[TestClass]
public sealed class SoakRunTests
{
    private static readonly SoakSettings s_short = new(TimeSpan.FromMilliseconds(600), TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(10), 2);

    [TestMethod]
    public void Settings_AreThoseOfTheSpec_AndShorterForShorterRuns()
    {
        Assert.AreEqual(new SoakSettings(TimeSpan.FromHours(24), TimeSpan.FromHours(1), TimeSpan.FromMinutes(1), 2), SoakSettings.For(TimeSpan.FromHours(24)));
        Assert.AreEqual(new SoakSettings(TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(30), 2), SoakSettings.For(TimeSpan.FromMinutes(30)));
    }

    [TestMethod]
    public void FlatRun_Passes()
    {
        SoakResult result = Soak.Run(["a", "b"], static deck => deck, s_short, measure: Flat);

        Assert.IsTrue(result.Passed, string.Join('\n', result.Verdict.Problems.Concat(result.Failures)));
        Assert.IsGreaterThan(10, result.Samples.Count);
    }

    [TestMethod]
    public void Exception_IsReportedAndEndsNothing()
    {
        int calls = 0;

        SoakResult result = Soak.Run(["a", "b"], deck => deck == "b" && Interlocked.Increment(ref calls) == 2 ? throw new InvalidOperationException("planted") : deck, s_short, measure: Flat);

        Assert.IsFalse(result.Passed);
        StringAssert.Contains(result.Failures.Single(), "b: System.InvalidOperationException: planted", StringComparison.Ordinal);
        Assert.IsGreaterThan(2, calls);
    }

    [TestMethod]
    public void OutputThatChanges_IsReported()
    {
        int calls = 0;

        SoakResult result = Soak.Run(["a"], _ => Interlocked.Increment(ref calls) == 5 ? "other" : "same", s_short, measure: Flat);

        Assert.HasCount(1, result.Failures);
        StringAssert.Contains(result.Failures[0], "other output", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Leak_IsReported()
    {
        SoakResult result = Soak.Run(["a"], static deck => deck, s_short, measure: static (elapsed, rounds) => Flat(elapsed, rounds) with { Handles = (int)elapsed.TotalMilliseconds });

        Assert.IsFalse(result.Passed);
        StringAssert.Contains(result.Verdict.Problems.Single(), "handles", StringComparison.Ordinal);
        StringAssert.Contains(SoakCli.Summary(result), "FAILED", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Deck_IsLoadedDrawnAndExported_WithTheSameOutputEachTime()
    {
        string path = Path.Combine(Directory.CreateTempSubdirectory("powersharp-soak-").FullName, "deck.pptx");
        try
        {
            using (Presentation deck = CorpusGenerator.CreateEmpty(1))
            {
                _ = deck.Slides.Add(deck.Layouts[0]);
                File.WriteAllBytes(path, CorpusGenerator.Save(deck, DocumentFormat.Pptx));
            }

            Assert.AreEqual(Soak.Process(path), Soak.Process(path));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [TestMethod]
    public void Measure_SeesThisProcess()
    {
        SoakSample sample = Soak.Measure(TimeSpan.FromSeconds(1), 7);

        Assert.IsGreaterThan(1024 * 1024, sample.WorkingSet);
        Assert.IsGreaterThan(0, sample.ManagedHeap);
        Assert.IsGreaterThan(0, sample.Handles);
        Assert.IsGreaterThan(0, sample.Threads);
        Assert.AreEqual(7, sample.Rounds);
    }

    [TestMethod]
    [DataRow("24h", 86400)]
    [DataRow("30m", 1800)]
    [DataRow("90s", 90)]
    [DataRow("0s", 0)]
    [DataRow("h", 0)]
    [DataRow("10", 0)]
    [DataRow("-1h", 0)]
    [DataRow(null, 0)]
    public void Duration_IsANumberWithItsUnit(string? text, int seconds)
    {
        Assert.AreEqual(seconds > 0, SoakCli.TryParseDuration(text, out TimeSpan duration));
        Assert.AreEqual(seconds, duration.TotalSeconds);
    }

    [TestMethod]
    [DataRow("--duration", "soon")]
    [DataRow("--decks", "no such folder")]
    [DataRow("--workers", "0")]
    [DataRow("--other", "1")]
    public void WrongArguments_AreAUsageError(string name, string value)
    {
        using var error = new StringWriter();

        Assert.AreEqual(2, SoakCli.Run([name, value], TextWriter.Null, error));
        StringAssert.Contains(error.ToString(), "usage:", StringComparison.Ordinal);
    }

    private static SoakSample Flat(TimeSpan elapsed, long rounds)
    {
        return new SoakSample(elapsed, 1_000_000, 1_000, 10, 10, rounds);
    }
}
