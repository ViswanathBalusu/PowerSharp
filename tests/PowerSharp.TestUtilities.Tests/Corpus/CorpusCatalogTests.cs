// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Testing.Tests.Corpus;

/// <summary>
/// Tests of <c>Corpus.Query</c>, <c>Corpus.Subset</c> and <c>CorpusFile.OpenRead</c> (T36.02.04) on a fixture
/// repository tree in a temporary directory: manifests, subset lists and cache files written by the test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-043")]
[Requirement("FR-TST-048")]
public sealed class CorpusCatalogTests
{
    private const string TableDeck = "table deck content";

    private static string[] Ids(IEnumerable<CorpusFile> files)
    {
        return [.. files.Select(f => f.Id)];
    }

    private static void AssertSequence(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static void AssertIds(IEnumerable<CorpusFile> actual, params string[] expectedIds)
    {
        CollectionAssert.AreEqual(expectedIds, Ids(actual));
    }

    /// <summary>The fixture corpus used by most tests: five active files, one retired and one with a pending privacy review.</summary>
    private static Fixture CreateStandardFixture()
    {
        Fixture fixture = new();
        fixture.WriteManifest(
            "team-authored",
            new Spec("a-table") { Content = TableDeck, Tags = ["ct:application/xml", "format:pptx"], ManualTags = ["feature:table"] },
            new Spec("b-text") { Content = "text deck content", Tags = [] },
            new Spec("c-legacy") { Content = "legacy deck content", Format = "ppt", Tags = ["format:ppt"], ManualTags = ["feature:table"] },
            new Spec("d-old") { Content = "retired deck content", ManualTags = ["feature:table"], Status = "retired" });
        fixture.WriteManifest(
            "malformed",
            new Spec("broken-table") { Content = "broken deck content", Tags = ["format:pptx", "scan:zip-error"], ManualTags = ["feature:table", "malformed"] });
        fixture.WriteManifest(
            "hostile",
            new Spec("bomb") { Content = "bomb content", ManualTags = ["hostile"] });
        fixture.WriteManifest(
            "m365",
            new Spec("pending-review") { Content = "pending content", ManualTags = ["owner:alice"], Reviewed = false });
        return fixture;
    }

    // ---- Query ----

    [TestMethod]
    public void Query_FormatFeatureAndNotMalformed_SelectsTheCleanTableDeck()
    {
        using Fixture fixture = CreateStandardFixture();

        IReadOnlyList<CorpusFile> files = CorpusApi.Open(fixture.Root).Query("format:pptx and feature:table and not malformed");

        AssertIds(files, "team-authored/a-table");
    }

    [TestMethod]
    public void Query_OrAndParentheses_FollowTheGrammar()
    {
        using Fixture fixture = CreateStandardFixture();
        CorpusCatalog catalog = CorpusApi.Open(fixture.Root);

        // and binds tighter than or.
        AssertIds(catalog.Query("feature:table and format:ppt or hostile"), "hostile/bomb", "team-authored/c-legacy");

        // Parentheses and not.
        AssertIds(
            catalog.Query("format:pptx and not (malformed or hostile)"),
            "m365/pending-review",
            "team-authored/a-table",
            "team-authored/b-text");
    }

    [TestMethod]
    public void Query_Result_IsInOrdinalOrderOfTheId()
    {
        using Fixture fixture = CreateStandardFixture();

        string[] ids = Ids(CorpusApi.Open(fixture.Root).Query("format:pptx or format:ppt"));

        CollectionAssert.AreEqual(ids.Order(StringComparer.Ordinal).ToArray(), ids);
        Assert.HasCount(6, ids);
    }

    [TestMethod]
    public void Query_RetiredEntry_IsNeverSelected()
    {
        using Fixture fixture = CreateStandardFixture();
        CorpusCatalog catalog = CorpusApi.Open(fixture.Root);

        IReadOnlyList<CorpusFile> files = catalog.Query("feature:table");

        Assert.IsFalse(Ids(files).Contains("team-authored/d-old"));
        Assert.HasCount(3, files);
    }

    [TestMethod]
    public void Query_FormatFieldOfTheManifest_CountsAsAFormatTag()
    {
        using Fixture fixture = CreateStandardFixture();

        // b-text lists no scanner tags at all; its format field still makes it a format:pptx file.
        IReadOnlyList<CorpusFile> files = CorpusApi.Open(fixture.Root).Query("format:pptx and not feature:table and not hostile");

        AssertIds(files, "m365/pending-review", "team-authored/b-text");
    }

    [TestMethod]
    public void Query_NothingMatches_ReturnsAnEmptyList()
    {
        using Fixture fixture = CreateStandardFixture();

        Assert.IsEmpty(CorpusApi.Open(fixture.Root).Query("format:odp"));
    }

    [TestMethod]
    public void Query_ManualTagPrefixOfTheManifests_IsAccepted()
    {
        using Fixture fixture = CreateStandardFixture();
        CorpusCatalog catalog = CorpusApi.Open(fixture.Root);

        AssertIds(catalog.Query("owner:alice"), "m365/pending-review");
        Assert.IsTrue(catalog.TagPrefixes.Contains("owner"));
        Assert.IsTrue(catalog.TagPrefixes.Contains("format"));
    }

    [TestMethod]
    public void Query_UnknownPrefix_ThrowsAndNamesTheKnownPrefixes()
    {
        using Fixture fixture = CreateStandardFixture();
        CorpusCatalog catalog = CorpusApi.Open(fixture.Root);

        TagQueryException ex = Assert.Throws<TagQueryException>(() => catalog.Query("format:pptx and fature:table"));

        Assert.Contains("fature", ex.Message, StringComparison.Ordinal);
        Assert.Contains("owner", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Query_ParsedQuery_GivesTheSameFilesAsTheText()
    {
        using Fixture fixture = CreateStandardFixture();
        CorpusCatalog catalog = CorpusApi.Open(fixture.Root);
        const string Text = "feature:table and not (malformed or format:ppt)";

        CollectionAssert.AreEqual(Ids(catalog.Query(Text)), Ids(catalog.Query(TagQuery.Parse(Text))));
    }

    [TestMethod]
    public void Files_AreTheActiveEntriesInOrdinalOrder()
    {
        using Fixture fixture = CreateStandardFixture();

        AssertIds(
            CorpusApi.Open(fixture.Root).Files,
            "hostile/bomb",
            "m365/pending-review",
            "malformed/broken-table",
            "team-authored/a-table",
            "team-authored/b-text",
            "team-authored/c-legacy");
    }

    [TestMethod]
    public void CorpusFile_Properties_FollowTheManifestEntry()
    {
        using Fixture fixture = CreateStandardFixture();
        CorpusCatalog catalog = CorpusApi.Open(fixture.Root);

        CorpusFile file = catalog.Get("team-authored/a-table");

        Assert.AreEqual("team-authored/a-table", file.Id);
        Assert.AreEqual("team-authored", file.Group);
        Assert.AreEqual("team-authored/a-table", file.ToString());
        Assert.AreEqual(Spec.HashOf(TableDeck), file.Sha256);
        Assert.AreEqual(Encoding.UTF8.GetByteCount(TableDeck), file.Size);
        Assert.AreEqual("pptx", file.Format);
        AssertSequence(file.ManualTags, "feature:table");
        AssertSequence(file.Tags.Order(StringComparer.Ordinal), "ct:application/xml", "feature:table", "format:pptx");
        Assert.IsTrue(file.HasTag("feature:table"));
        Assert.IsFalse(file.HasTag("malformed"));
        Assert.AreEqual(
            Path.Combine(fixture.Root, "corpus", ".cache", file.Sha256[..2], file.Sha256),
            file.CachePath);
    }

    [TestMethod]
    public void Get_UnknownRetiredAndKnownIds_AreTold()
    {
        using Fixture fixture = CreateStandardFixture();
        CorpusCatalog catalog = CorpusApi.Open(fixture.Root);

        CorpusException unknown = Assert.Throws<CorpusException>(() => catalog.Get("team-authored/nope"));
        CorpusException retired = Assert.Throws<CorpusException>(() => catalog.Get("team-authored/d-old"));

        Assert.Contains("'team-authored/nope' is not an id", unknown.Message, StringComparison.Ordinal);
        Assert.Contains("retired", retired.Message, StringComparison.Ordinal);
    }

    // ---- Subsets ----

    [TestMethod]
    public void Subset_ListedIds_AreReturnedInOrdinalOrderWhateverTheOrderInTheFile()
    {
        using Fixture fixture = CreateStandardFixture();
        fixture.WriteSubset(
            "m1-roundtrip",
            """
            # The first round-trip subset (comments and blank lines are allowed).
            team-authored/c-legacy

            team-authored/a-table   # trailing comment
              hostile/bomb
            """);

        IReadOnlyList<CorpusFile> files = CorpusApi.Open(fixture.Root).Subset("m1-roundtrip");

        AssertIds(files, "hostile/bomb", "team-authored/a-table", "team-authored/c-legacy");
    }

    [TestMethod]
    public void Subset_EmptyList_IsAnEmptySubset()
    {
        using Fixture fixture = CreateStandardFixture();
        fixture.WriteSubset("m0-smoke", "# nothing yet\n");

        Assert.IsEmpty(CorpusApi.Open(fixture.Root).Subset("m0-smoke"));
    }

    [TestMethod]
    public void Subset_UnknownSubset_NamesTheAvailableOnes()
    {
        using Fixture fixture = CreateStandardFixture();
        fixture.WriteSubset("m0-smoke", string.Empty);
        fixture.WriteSubset("m1-roundtrip", string.Empty);

        CorpusException ex = Assert.Throws<CorpusException>(() => CorpusApi.Open(fixture.Root).Subset("m2-visual"));

        Assert.Contains("corpus/subsets/m2-visual.txt", ex.Message, StringComparison.Ordinal);
        Assert.Contains("m0-smoke, m1-roundtrip", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Subset_NoSubsetDirectory_SaysThereAreNoSubsets()
    {
        using Fixture fixture = CreateStandardFixture();

        CorpusException ex = Assert.Throws<CorpusException>(() => CorpusApi.Open(fixture.Root).Subset("m1-roundtrip"));

        Assert.Contains("there are no subsets", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("../secret", DisplayName = "parent directory")]
    [DataRow("a/b", DisplayName = "slash")]
    [DataRow("a\\b", DisplayName = "backslash")]
    [DataRow("M1-Roundtrip", DisplayName = "upper case")]
    [DataRow("-m1", DisplayName = "leading hyphen")]
    [DataRow("m1-", DisplayName = "trailing hyphen")]
    [DataRow("m1--x", DisplayName = "double hyphen")]
    [DataRow("m1.txt", DisplayName = "extension")]
    [DataRow("", DisplayName = "empty")]
    public void Subset_NameOutsideTheNamingRule_IsRejectedBeforeAnyFileIsTouched(string name)
    {
        using Fixture fixture = CreateStandardFixture();

        CorpusException ex = Assert.Throws<CorpusException>(() => CorpusApi.Open(fixture.Root).Subset(name));

        Assert.Contains("is not a subset name", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Subset_UnknownId_FailsWithFileAndLine()
    {
        using Fixture fixture = CreateStandardFixture();
        fixture.WriteSubset("m1-roundtrip", "team-authored/a-table\nteam-authored/missing\n");

        CorpusException ex = Assert.Throws<CorpusException>(() => CorpusApi.Open(fixture.Root).Subset("m1-roundtrip"));

        Assert.Contains("corpus/subsets/m1-roundtrip.txt(2)", ex.Message, StringComparison.Ordinal);
        Assert.Contains("'team-authored/missing'", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Subset_RetiredId_Fails()
    {
        using Fixture fixture = CreateStandardFixture();
        fixture.WriteSubset("m1-roundtrip", "team-authored/d-old\n");

        CorpusException ex = Assert.Throws<CorpusException>(() => CorpusApi.Open(fixture.Root).Subset("m1-roundtrip"));

        Assert.Contains("retired", ex.Message, StringComparison.Ordinal);
        Assert.Contains("m1-roundtrip.txt(1)", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Subset_DuplicateId_FailsAndNamesTheFirstLine()
    {
        using Fixture fixture = CreateStandardFixture();
        fixture.WriteSubset("m1-roundtrip", "team-authored/a-table\n# c\nteam-authored/b-text\nteam-authored/a-table\n");

        CorpusException ex = Assert.Throws<CorpusException>(() => CorpusApi.Open(fixture.Root).Subset("m1-roundtrip"));

        Assert.Contains("m1-roundtrip.txt(4)", ex.Message, StringComparison.Ordinal);
        Assert.Contains("first on line 1", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Subset_PendingPrivacyReview_StaysOut()
    {
        using Fixture fixture = CreateStandardFixture();
        fixture.WriteSubset("m1-roundtrip", "m365/pending-review\n");

        CorpusException ex = Assert.Throws<CorpusException>(() => CorpusApi.Open(fixture.Root).Subset("m1-roundtrip"));

        Assert.Contains("privacy review", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void SubsetNames_ListsTheTextFilesInOrdinalOrder()
    {
        using Fixture fixture = CreateStandardFixture();
        fixture.WriteSubset("m3-pdf", string.Empty);
        fixture.WriteSubset("m1-roundtrip", string.Empty);
        fixture.WriteFile("corpus/subsets/README.md", "# Subsets");

        AssertSequence(CorpusApi.Open(fixture.Root).SubsetNames(), "m1-roundtrip", "m3-pdf");
    }

    // ---- Content from the verified cache ----

    [TestMethod]
    public void OpenRead_FileInTheCache_ReturnsTheVerifiedContent()
    {
        using Fixture fixture = CreateStandardFixture();
        fixture.PutInCache(TableDeck);
        CorpusFile file = CorpusApi.Open(fixture.Root).Get("team-authored/a-table");

        using (Stream stream = file.OpenRead())
        {
            Assert.IsTrue(stream.CanRead);
            Assert.IsTrue(stream.CanSeek);
            Assert.IsFalse(stream.CanWrite);
            Assert.AreEqual(0, stream.Position);
            using StreamReader reader = new(stream, Encoding.UTF8);
            Assert.AreEqual(TableDeck, reader.ReadToEnd());
        }

        Assert.IsTrue(file.IsCached);
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(TableDeck), file.ReadAllBytes());
    }

    [TestMethod]
    public void OpenRead_SecondTime_StillStartsAtTheBeginning()
    {
        using Fixture fixture = CreateStandardFixture();
        fixture.PutInCache(TableDeck);
        CorpusFile file = CorpusApi.Open(fixture.Root).Get("team-authored/a-table");

        using Stream first = file.OpenRead();
        using Stream second = file.OpenRead();

        Assert.AreEqual(0, first.Position);
        Assert.AreEqual(0, second.Position);
        Assert.AreEqual(first.ReadByte(), second.ReadByte());
    }

    [TestMethod]
    public void OpenRead_FileNotInTheCache_IsInconclusiveWithTheFetchCommand()
    {
        using Fixture fixture = CreateStandardFixture();
        CorpusFile file = CorpusApi.Open(fixture.Root).Get("team-authored/a-table");

        AssertInconclusiveException ex = Assert.Throws<AssertInconclusiveException>(() => file.OpenRead());

        Assert.IsFalse(file.IsCached);
        Assert.Contains("team-authored/a-table", ex.Message, StringComparison.Ordinal);
        Assert.Contains(file.Sha256, ex.Message, StringComparison.Ordinal);
        Assert.Contains("dotnet run --project tools/corpus -c Release -- fetch", ex.Message, StringComparison.Ordinal);
        Assert.Contains("POWERSHARP_CORPUS_STORE", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void ReadAllBytes_FileNotInTheCache_IsInconclusive()
    {
        using Fixture fixture = CreateStandardFixture();
        CorpusFile file = CorpusApi.Open(fixture.Root).Get("team-authored/b-text");

        Assert.Throws<AssertInconclusiveException>(() => file.ReadAllBytes());
    }

    [TestMethod]
    public void OpenRead_CachedContentWithAnotherHash_FailsAndNamesBothHashes()
    {
        using Fixture fixture = CreateStandardFixture();
        CorpusFile file = CorpusApi.Open(fixture.Root).Get("team-authored/a-table");
        string sameLengthOtherContent = new('x', Encoding.UTF8.GetByteCount(TableDeck));
        fixture.PutInCache(file.Sha256, sameLengthOtherContent);

        AssertFailedException ex = Assert.Throws<AssertFailedException>(() => file.OpenRead());

        Assert.Contains(file.Sha256, ex.Message, StringComparison.Ordinal);
        Assert.Contains(Spec.HashOf(sameLengthOtherContent), ex.Message, StringComparison.Ordinal);
        Assert.Contains("-- fetch", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void OpenRead_CachedContentOfAnotherSize_FailsBeforeHashing()
    {
        using Fixture fixture = CreateStandardFixture();
        CorpusFile file = CorpusApi.Open(fixture.Root).Get("team-authored/a-table");
        fixture.PutInCache(file.Sha256, TableDeck + " and more");

        AssertFailedException ex = Assert.Throws<AssertFailedException>(() => file.OpenRead());

        Assert.Contains("bytes, but the manifest says", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void OpenRead_FailedVerification_LeavesNoFileOpen()
    {
        using Fixture fixture = CreateStandardFixture();
        CorpusFile file = CorpusApi.Open(fixture.Root).Get("team-authored/a-table");
        fixture.PutInCache(file.Sha256, new string('x', Encoding.UTF8.GetByteCount(TableDeck)));

        Assert.Throws<AssertFailedException>(() => file.OpenRead());

        // On Windows an open handle would stop the delete; the fixture's Dispose reports it.
        File.Delete(file.CachePath);
        Assert.IsFalse(file.IsCached);
    }

    [TestMethod]
    public void OpenRead_FileReplacedAfterItWasVerified_IsVerifiedAgain()
    {
        using Fixture fixture = CreateStandardFixture();
        fixture.PutInCache(TableDeck);
        CorpusFile file = CorpusApi.Open(fixture.Root).Get("team-authored/a-table");
        file.OpenRead().Dispose();
        DateTime written = File.GetLastWriteTimeUtc(file.CachePath);

        // Same length, other bytes, other write time: the earlier verification no longer counts.
        fixture.PutInCache(file.Sha256, new string('y', Encoding.UTF8.GetByteCount(TableDeck)));
        File.SetLastWriteTimeUtc(file.CachePath, written.AddHours(1));

        Assert.Throws<AssertFailedException>(() => file.OpenRead());
    }

    [TestMethod]
    public void OpenRead_FileInTheCacheForSomeOtherEntry_DoesNotSatisfyThisOne()
    {
        using Fixture fixture = CreateStandardFixture();
        fixture.PutInCache("text deck content");
        CorpusCatalog catalog = CorpusApi.Open(fixture.Root);

        Assert.AreEqual("text deck content", Encoding.UTF8.GetString(catalog.Get("team-authored/b-text").ReadAllBytes()));
        Assert.Throws<AssertInconclusiveException>(() => catalog.Get("team-authored/a-table").OpenRead());
    }

    // ---- Manifests and the repository root ----

    [TestMethod]
    public void Open_TreeWithoutManifests_HasNoFiles()
    {
        using TestTempDirectory directory = new();

        CorpusCatalog catalog = CorpusApi.Open(directory.Path);

        Assert.IsEmpty(catalog.Files);
        Assert.IsEmpty(catalog.Query("format:pptx"));
        Assert.IsEmpty(catalog.SubsetNames());
    }

    [TestMethod]
    public void Open_ManifestWithBrokenJson_FailsAndNamesTheFile()
    {
        using TestTempDirectory directory = new();
        directory.WriteAllText("corpus/manifest/team-authored.json", "{ \"group\": ");

        CorpusException ex = Assert.Throws<CorpusException>(() => CorpusApi.Open(directory.Path));

        Assert.Contains("corpus/manifest/team-authored.json", ex.Message, StringComparison.Ordinal);
        Assert.Contains("-- validate", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Open_ManifestWithoutEntries_Fails()
    {
        using TestTempDirectory directory = new();
        directory.WriteAllText("corpus/manifest/team-authored.json", "{ \"group\": \"team-authored\" }");

        CorpusException ex = Assert.Throws<CorpusException>(() => CorpusApi.Open(directory.Path));

        Assert.Contains("'entries'", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("""{ "id": "g/x", "sha256": "abc", "size": 1, "format": "pptx", "tags": [], "manualTags": [], "status": "active" }""", "sha256", DisplayName = "bad hash")]
    [DataRow("""{ "id": "g/x", "sha256": "0000000000000000000000000000000000000000000000000000000000000000", "format": "pptx", "tags": [], "manualTags": [], "status": "active" }""", "'size'", DisplayName = "no size")]
    [DataRow("""{ "sha256": "0000000000000000000000000000000000000000000000000000000000000000", "size": 1, "format": "pptx" }""", "'id'", DisplayName = "no id")]
    [DataRow("""{ "id": "g/x", "sha256": "0000000000000000000000000000000000000000000000000000000000000000", "size": 1, "tags": [] }""", "'format'", DisplayName = "no format")]
    [DataRow("""{ "id": "g/x", "sha256": "0000000000000000000000000000000000000000000000000000000000000000", "size": 1, "format": "pptx", "tags": "a" }""", "'tags'", DisplayName = "tags not an array")]
    [DataRow("""{ "id": "g/x", "sha256": "0000000000000000000000000000000000000000000000000000000000000000", "size": 1, "format": "pptx", "tags": [1] }""", "'tags'", DisplayName = "tag not a string")]
    public void Open_UnusableEntry_FailsWithTheEntryAndTheField(string entry, string expectedFragment)
    {
        using TestTempDirectory directory = new();
        directory.WriteAllText("corpus/manifest/g.json", "{ \"group\": \"g\", \"entries\": [" + entry + "] }");

        CorpusException ex = Assert.Throws<CorpusException>(() => CorpusApi.Open(directory.Path));

        Assert.Contains(expectedFragment, ex.Message, StringComparison.Ordinal);
        Assert.Contains("corpus/manifest/g.json", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Open_SameIdInTwoManifests_Fails()
    {
        using Fixture fixture = new();
        fixture.WriteManifest("g", new Spec("x") { Content = "one" });
        fixture.WriteManifest("h", new Spec("x") { Content = "two", IdGroup = "g" });

        CorpusException ex = Assert.Throws<CorpusException>(() => CorpusApi.Open(fixture.Root));

        Assert.Contains("'g/x' is defined twice", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void FindRepositoryRoot_StartBelowTheSolutionFile_ReturnsTheDirectoryWithIt()
    {
        using TestTempDirectory directory = new();
        directory.WriteAllText("PowerSharp.slnx", "<Solution />");
        string nested = Path.Combine(directory.Path, "tests", "Some.Tests", "bin", "Release", "net10.0");
        Directory.CreateDirectory(nested);

        Assert.AreEqual(directory.Path, CorpusCatalog.FindRepositoryRoot(nested));
        Assert.AreEqual(directory.Path, CorpusCatalog.FindRepositoryRoot(directory.Path));
    }

    [TestMethod]
    public void FindRepositoryRoot_NoSolutionFileAbove_Fails()
    {
        using TestTempDirectory directory = new();

        CorpusException ex = Assert.Throws<CorpusException>(() => CorpusCatalog.FindRepositoryRoot(directory.Path));

        Assert.Contains("PowerSharp.slnx", ex.Message, StringComparison.Ordinal);
    }

    // ---- The repository's own corpus ----

    [TestMethod]
    public void Default_RunningInTheRepository_FindsTheRoot()
    {
        CorpusCatalog catalog = CorpusApi.Default;

        Assert.IsTrue(File.Exists(Path.Combine(catalog.RepositoryRoot, "PowerSharp.slnx")), catalog.RepositoryRoot);
        Assert.AreEqual(Path.Combine(catalog.RepositoryRoot, "corpus", ".cache"), catalog.CacheDirectory);
        Assert.AreSame(catalog, CorpusApi.Default);
    }

    [TestMethod]
    public void StaticApi_BadInput_ThrowsTheSameExceptionsAsTheCatalog()
    {
        Assert.Throws<TagQueryException>(() => CorpusApi.Query("fature:table"));
        Assert.Throws<TagQueryException>(() => CorpusApi.Query("format:pptx and"));
        Assert.Throws<CorpusException>(() => CorpusApi.Subset("no-such-subset-for-this-test"));
    }

    // ---- Fixture ----

    /// <summary>An entry of a fixture manifest and its content.</summary>
    private sealed record Spec(string Name)
    {
        public string Content { get; init; } = string.Empty;

        public string Format { get; init; } = "pptx";

        public string[] Tags { get; init; } = ["format:pptx"];

        public string[] ManualTags { get; init; } = [];

        public string Status { get; init; } = "active";

        public bool Reviewed { get; init; } = true;

        /// <summary>Gets the group in the id when it differs from the manifest's group (to provoke a duplicate).</summary>
        public string? IdGroup { get; init; }

        public static string HashOf(string content)
        {
            return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
        }
    }

    /// <summary>A repository tree in a temporary directory.</summary>
    private sealed class Fixture : IDisposable
    {
        private readonly TestTempDirectory _directory = new();

        public string Root => _directory.Path;

        public void Dispose()
        {
            _directory.Dispose();
        }

        public void WriteManifest(string group, params Spec[] entries)
        {
            using MemoryStream buffer = new();
            using (Utf8JsonWriter json = new(buffer, new JsonWriterOptions { Indented = true }))
            {
                json.WriteStartObject();
                json.WriteString("group", group);
                json.WriteStartArray("entries");
                foreach (Spec spec in entries)
                {
                    WriteEntry(json, spec.IdGroup ?? group, spec);
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            WriteFile("corpus/manifest/" + group + ".json", Encoding.UTF8.GetString(buffer.ToArray()));
        }

        public void WriteSubset(string name, string text)
        {
            WriteFile("corpus/subsets/" + name + ".txt", text);
        }

        public void WriteFile(string relativePath, string text)
        {
            _directory.WriteAllText(relativePath, text);
        }

        public void PutInCache(string content)
        {
            PutInCache(Spec.HashOf(content), content);
        }

        public void PutInCache(string sha256, string content)
        {
            _directory.WriteAllBytes(Path.Combine("corpus", ".cache", sha256[..2], sha256), Encoding.UTF8.GetBytes(content));
        }

        private static void WriteEntry(Utf8JsonWriter json, string group, Spec spec)
        {
            json.WriteStartObject();
            json.WriteString("id", group + "/" + spec.Name);
            json.WriteString("sha256", Spec.HashOf(spec.Content));
            json.WriteNumber("size", Encoding.UTF8.GetByteCount(spec.Content));
            json.WriteString("format", spec.Format);
            json.WriteString("source", "team");
            json.WriteStartArray("tags");
            foreach (string tag in spec.Tags)
            {
                json.WriteStringValue(tag);
            }

            json.WriteEndArray();
            json.WriteStartArray("manualTags");
            foreach (string tag in spec.ManualTags)
            {
                json.WriteStringValue(tag);
            }

            json.WriteEndArray();
            json.WriteStartObject("privacyReview");
            if (spec.Reviewed)
            {
                json.WriteString("reviewer", "maintainer");
                json.WriteString("date", "2026-12-11");
            }
            else
            {
                json.WriteNull("reviewer");
                json.WriteNull("date");
            }

            json.WriteEndObject();
            json.WriteString("status", spec.Status);
            if (spec.Status == "retired")
            {
                json.WriteString("notes", "superseded");
            }

            json.WriteEndObject();
        }
    }
}
