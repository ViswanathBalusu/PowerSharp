// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>
/// The default token estimator (T38.02.06, FR-AIX-013), and its error against the reference counts recorded in the token corpus <c>corpus/tokens</c> (T36.08.03, FR-TST-392,
/// spec 36 section 6.11).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-013")]
public sealed class TokenEstimatorTests
{
    private const double MaxAggregateError = 0.15;
    private const double ScriptWarning = 0.25;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("", 0)]
    [DataRow("a", 1)]
    [DataRow("abcd", 1)]
    [DataRow("abcde", 2)]
    [DataRow("{}", 1, DisplayName = "two punctuation marks")]
    [DataRow("{\"id\":12}", 4, DisplayName = "one for each two marks and digits, a half for the two letters")]
    [DataRow("a b\nc d\n", 2, DisplayName = "white space counts as letters")]
    [DataRow("éé", 1, DisplayName = "two letters of two bytes")]
    [DataRow("漢字かなカナ한글", 8, DisplayName = "one for each ideograph, kana and syllable")]
    [DataRow("漢 abc", 2, DisplayName = "the rest counts by its bytes")]
    [DataRow("\U00020000", 1, DisplayName = "an ideograph outside the first plane")]
    [DataRow("\U0001F600", 1, DisplayName = "an emoji has four bytes")]
    public void Count_FollowsTheRule(string text, int expected)
    {
        Assert.AreEqual(expected, HeuristicTokenEstimator.Default.Count(text));
    }

    [TestMethod]
    public void Count_AllocatesNothing()
    {
        const string Text = "A slide with 漢字, 한글 and кириллица.";
        _ = HeuristicTokenEstimator.Default.Count(Text);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            _ = HeuristicTokenEstimator.Default.Count(Text);
        }

        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [TestMethod]
    [Requirement("FR-TST-392")]
    [Timeout(TestTimeouts.Slow)]
    public void Corpus_AggregateErrorIsWithinFifteenPercent_OfEveryReferenceTokenizer()
    {
        // Estimate and reference by tokenizer and script; the script "all" has every sample.
        Dictionary<(string Tokenizer, string Script), (long Estimate, long Reference)> sums = [];
        string corpus = Path.Combine(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory), "corpus", "tokens");
        foreach (string path in Directory.EnumerateFiles(corpus, "*.txt", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string[] samples = File.ReadAllText(path).ReplaceLineEndings("\n")[..^1].Split("\n%%\n");
            using var sidecar = JsonDocument.Parse(File.ReadAllBytes(Path.ChangeExtension(path, ".json")));
            JsonElement root = sidecar.RootElement;
            long estimate = samples.Sum(static sample => (long)HeuristicTokenEstimator.Default.Count(sample));
            foreach (JsonProperty counts in root.GetProperty("counts").EnumerateObject())
            {
                Assert.AreEqual(samples.Length, counts.Value.GetArrayLength(), path);
                long reference = counts.Value.EnumerateArray().Sum(static count => count.GetInt64());
                foreach (string script in new[] { "all", root.GetProperty("script").GetString()! })
                {
                    (long Estimate, long Reference) sum = sums.GetValueOrDefault((counts.Name, script));
                    sums[(counts.Name, script)] = (sum.Estimate + estimate, sum.Reference + reference);
                }
            }
        }

        var report = new StringBuilder("tokenizer, script, estimate, reference, error\n");
        List<string> failures = [];
        foreach (((string tokenizer, string script), (long estimate, long reference)) in sums.OrderBy(static sum => sum.Key))
        {
            double error = (double)(estimate - reference) / reference;
            string line = string.Create(CultureInfo.InvariantCulture, $"{tokenizer}, {script}, {estimate}, {reference}, {error:P1}");
            _ = report.Append(line).Append(script != "all" && Math.Abs(error) > ScriptWarning ? " (warning: beyond 25 %)\n" : "\n");
            if (script == "all" && Math.Abs(error) > MaxAggregateError)
            {
                failures.Add(line);
            }
        }

        TestContext.WriteLine(report.ToString());
        Assert.IsGreaterThanOrEqualTo(2, sums.Keys.Select(static key => key.Tokenizer).Distinct().Count(), "The corpus has too few reference tokenizers.");
        Assert.IsEmpty(failures, report.ToString());
    }
}
