// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;
using PowerSharp.Tools.Tokens;

namespace PowerSharp.Tests.Tokens;

/// <summary>The reference counts of the token corpus (T36.08.02): a small vocabulary whose tokens can be worked out by hand, and the published ones when they are in the cache.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-391")]
[Requirement("FR-TST-393")]
public sealed class CountTokensTests
{
    // The 256 bytes have the ranks 0 to 255; then come a few joined tokens.
    private static readonly string[] s_joined = ["ab", "abc", "bc", " a", "\u00E9"];

    [TestMethod]
    [DataRow("", 0)]
    [DataRow("abc", 1, DisplayName = "a piece that is a token")]
    [DataRow("abcd", 2, DisplayName = "ab, then abc, and d")]
    [DataRow("bcab", 2, DisplayName = "the lowest rank first: ab, then bc")]
    [DataRow("ab ab", 3, DisplayName = "the space goes with the second word: ab, space and a, b")]
    [DataRow("\u00E9\u00E8", 3, DisplayName = "a known letter and the two bytes of an unknown one")]
    [DataRow("\U0001D49C\U0001F600", 8, DisplayName = "characters outside the first plane are four bytes each")]
    [DataRow("1234", 4)]
    public void Count_SmallVocabulary_GivesTheTokensWorkedOutByHand(string text, int expected)
    {
        BytePairTokenizer tokenizer = Small("cl100k_base");

        Assert.AreEqual(expected, tokenizer.Count(text));
        Assert.HasCount(expected, tokenizer.Encode(text));
    }

    [TestMethod]
    public void Encode_GivesTheRanks()
    {
        int[] two = [257, 'd'];
        CollectionAssert.AreEqual(two, Small("r50k_base").Encode("abcd").ToArray());
        int[] three = [258, 256, 259];
        CollectionAssert.AreEqual(three, Small("o200k_base").Encode("bcab a").ToArray());
    }

    [TestMethod]
    [DataRow("YQ==", DisplayName = "no rank")]
    [DataRow("YQ== 0", DisplayName = "a token twice")]
    [DataRow("YWJk 5", DisplayName = "a rank twice")]
    public void Read_WrongLine_IsNamed(string line)
    {
        FormatException exception = Assert.ThrowsExactly<FormatException>(() => BytePairTokenizer.Read("r50k_base", new StringReader(Vocabulary() + line)));

        StringAssert.Contains(exception.Message, "Line 262", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Read_VocabularyWithoutAByteOrPattern_IsRefused()
    {
        Assert.ThrowsExactly<FormatException>(() => BytePairTokenizer.Read("r50k_base", new StringReader("YQ== 0\n")));
        Assert.ThrowsExactly<ArgumentException>(() => BytePairTokenizer.Read("other", new StringReader(Vocabulary())));
    }

    [TestMethod]
    public void Run_WritesTheCountsAndTheManifest_AndCheckFindsAChange()
    {
        using TestTempDirectory directory = new();
        string root = directory.Path;
        Write("PowerSharp.slnx", string.Empty);
        string hash = Write("cache/suites/token-vocabularies/r50k_base.tiktoken", Vocabulary());
        Write("tests/external-suites.json", $$"""
            {"suites": [{"name": "token-vocabularies", "archives": [
              {"url": "https://example.org/r50k_base.tiktoken", "sha256": "{{hash}}", "cachePath": "suites/token-vocabularies/r50k_base.tiktoken"},
              {"url": "https://example.org/cl100k_base.tiktoken", "sha256": null, "cachePath": "suites/token-vocabularies/cl100k_base.tiktoken"}]}]}
            """);
        TokenSampleFile file = new("texts/en", "text", "en", "Latn", "team", "MIT", [new("1", "abc"), new("2", "ab\n%%x\nab")]);
        Write("corpus/tokens/texts/en.txt", TokenSamples.Write(file.Samples));
        Write("corpus/tokens/texts/en.json", TokenCounts.ToText(TokenSamples.Sidecar(file)));
        string[] args = ["--root", root, "--cache", Path.Combine(root, "cache")];

        Assert.AreEqual(1, TokenCounts.Run([.. args, "--check"], new StringWriter(), new StringWriter()), "the counts are missing");
        var error = new StringWriter();
        Assert.AreEqual(0, TokenCounts.Run(args, new StringWriter(), error), error.ToString());
        Assert.AreEqual(0, TokenCounts.Run([.. args, "--check"], new StringWriter(), new StringWriter()));

        JsonNode sidecar = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "corpus/tokens/texts/en.json")))!;
        int[] expectedCounts = [1, 7]; // abc; and ab, a line end, two marks, x, a line end, ab
        CollectionAssert.AreEqual(expectedCounts, sidecar["counts"]!["r50k_base"]!.AsArray().Select(static count => (int)count!).ToArray());
        Assert.AreEqual("sha256:" + hash, (string?)sidecar["tokenizers"]![0]!["version"]);
        JsonNode manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "corpus/tokens/manifest.json")))!;
        Assert.AreEqual(2, (int)manifest["samples"]!);
        Assert.AreEqual("texts/en.txt", (string?)manifest["files"]![0]!["path"]);

        // Another text without a new sidecar, and another vocabulary, are found.
        Write("corpus/tokens/texts/en.txt", "abc\n%%\nchanged\n");
        Assert.AreEqual(1, TokenCounts.Run(args, new StringWriter(), new StringWriter()));
        Write("cache/suites/token-vocabularies/r50k_base.tiktoken", Vocabulary() + "\n");
        Assert.AreEqual(1, TokenCounts.Run(args, new StringWriter(), new StringWriter()));
        Assert.AreEqual(2, TokenCounts.Run(["--unknown"], new StringWriter(), new StringWriter()));

        string Write(string name, string content)
        {
            string path = Path.Combine(root, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            byte[] bytes = Encoding.UTF8.GetBytes(content);
            File.WriteAllBytes(path, bytes);
            return Convert.ToHexStringLower(SHA256.HashData(bytes));
        }
    }

    // The counts that the cookbook of the publisher of the vocabularies prints for these texts.
    [TestMethod]
    [DataRow("antidisestablishmentarianism", 6, 6)]
    [DataRow("2 + 2 = 4", 7, 7)]
    [DataRow("お誕生日おめでとう", 9, 8)]
    public void PublishedVocabularies_GiveThePublishedCounts(string text, int cl100k, int o200k)
    {
        string root = ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory);
        string cache = ExternalSuites.Open(root).CacheDirectory;
        IReadOnlyList<TokenVocabulary> vocabularies = TokenCounts.ReadRegistry(root);
        if (!vocabularies.All(vocabulary => File.Exists(Path.Combine(cache, vocabulary.CachePath))))
        {
            Assert.Inconclusive($"The vocabularies are not in the cache; fetch them with: {ExternalSuites.FetchCommand} -- --only token-vocabularies");
        }

        Assert.AreEqual(cl100k, TokenCounts.Load(cache, vocabularies.Single(static vocabulary => vocabulary.Name == "cl100k_base")).Count(text));
        Assert.AreEqual(o200k, TokenCounts.Load(cache, vocabularies.Single(static vocabulary => vocabulary.Name == "o200k_base")).Count(text));
    }

    private static BytePairTokenizer Small(string name)
    {
        return BytePairTokenizer.Read(name, new StringReader(Vocabulary()));
    }

    private static string Vocabulary()
    {
        IEnumerable<byte[]> tokens = Enumerable.Range(0, 256).Select(static value => new[] { (byte)value }).Concat(s_joined.Select(Encoding.UTF8.GetBytes));
        return string.Concat(tokens.Select(static (token, rank) => $"{Convert.ToBase64String(token)} {rank}\n"));
    }
}
