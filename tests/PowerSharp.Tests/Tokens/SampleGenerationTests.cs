// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;
using PowerSharp.Tools.Tokens;

namespace PowerSharp.Tests.Tokens;

/// <summary>The samples of the token corpus (T36.08.01): the generator, and the size and coverage of the committed files.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-390")]
[Requirement("SR-TST-008")]
public sealed class SampleGenerationTests
{
    private static readonly string[] s_scripts = ["Latn", "Cyrl", "Grek", "Arab", "Hebr", "Deva", "Thai", "Hans", "Hant", "Kore", "Jpan"];

    private static readonly string s_root = ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory);

    private static readonly Lazy<IReadOnlyDictionary<string, JsonNode>> s_sidecars = new(static () =>
        Directory.EnumerateFiles(Path.Combine(s_root, "corpus", "tokens"), "*.txt", SearchOption.AllDirectories)
            .ToDictionary(static path => path, static path => JsonNode.Parse(File.ReadAllText(Path.ChangeExtension(path, ".json")))!));

    [TestMethod]
    public void Corpus_HasTwoThousandDeckSamplesAndTheLanguagesAndScripts()
    {
        JsonNode[] sidecars = [.. s_sidecars.Value.Values];
        JsonNode[] texts = [.. sidecars.Where(static sidecar => (string)sidecar["kind"]! == "text")];

        Assert.IsGreaterThanOrEqualTo(2000, sidecars.Where(static sidecar => (string)sidecar["kind"]! == "deck").Sum(static sidecar => sidecar["samples"]!.AsArray().Count));
        Assert.IsGreaterThanOrEqualTo(20, texts.Select(static sidecar => (string)sidecar["language"]!).Distinct().Count());
        CollectionAssert.IsSubsetOf(
            s_scripts, texts.Select(static sidecar => (string)sidecar["script"]!).Distinct().ToArray());
        Assert.IsTrue(sidecars.Any(static sidecar => (string)sidecar["kind"]! == "code"));
        Assert.IsTrue(sidecars.All(static sidecar => (string)sidecar["license"]! == "MIT"));
    }

    [TestMethod]
    public void Sidecars_BelongToTheirTexts()
    {
        foreach ((string path, JsonNode sidecar) in s_sidecars.Value)
        {
            IReadOnlyList<TokenSample> samples = TokenSamples.Read(File.ReadAllText(path));

            Assert.HasCount(sidecar["samples"]!.AsArray().Count, samples, path);
            var file = new TokenSampleFile("x", "x", "x", "x", "x", "x", samples);
            Assert.AreEqual((string)TokenSamples.Sidecar(file)["textSha256"]!, (string)sidecar["textSha256"]!, path);
            foreach (JsonNode? tokenizer in sidecar["tokenizers"]!.AsArray())
            {
                Assert.HasCount(samples.Count, sidecar["counts"]![(string)tokenizer!["name"]!]!.AsArray(), path);
            }
        }
    }

    [TestMethod]
    public void WriteAndRead_KeepTheSamples()
    {
        TokenSample[] samples = [new("1", "a\nb\n"), new("2", "%% x"), new("3", "c")];

        IReadOnlyList<TokenSample> read = TokenSamples.Read(TokenSamples.Write(samples));

        CollectionAssert.AreEqual(samples, read.ToArray());
        Assert.ThrowsExactly<InvalidOperationException>(() => TokenSamples.Write([new("1", "a\n%%\nb")]));
        Assert.ThrowsExactly<InvalidOperationException>(() => TokenSamples.Write([new("1", "a\r\nb")]));
    }

    // The view of a deck may change with the library; the generator is deterministic for one version of it.
    [TestMethod]
    public void LanguageDeck_IsTheSameEveryTime_AndHasEveryDetailLevelInBothForms()
    {
        TokenSampleFile texts = TokenSamples.CreateTexts(s_root).Single(static file => file.Path == "texts/el");

        TokenSampleFile first = TokenSamples.CreateLanguageDeck(texts);
        TokenSampleFile second = TokenSamples.CreateLanguageDeck(texts);

        CollectionAssert.AreEqual(first.Samples.ToArray(), second.Samples.ToArray());
        Assert.AreEqual("language-decks/el", first.Path);
        Assert.AreEqual("Grek", first.Script);
        Assert.HasCount(0, first.Samples.Where(static sample => !sample.Id.EndsWith("/json", StringComparison.Ordinal) && !sample.Id.EndsWith("/prompt", StringComparison.Ordinal)));
        Assert.AreEqual(first.Samples.Count, first.Samples.DistinctBy(static sample => sample.Id).Count());
    }
}
