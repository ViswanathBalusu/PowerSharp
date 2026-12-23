using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.CorpusTool;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of <c>powersharp-corpus add</c>, <c>tag</c>, <c>retire</c> and <c>report</c> (T36.02.03, FR-TST-041,
/// FR-TST-049, FR-TST-050, FR-TST-051). Every test works on a temporary corpus: the committed manifest schema, a
/// local-directory store and fixture files built with <see cref="ZipBuilder"/>. After each command the tests run
/// <c>validate</c>, so a command that leaves an invalid manifest behind fails here.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CommandTests
{
    private const string Today = "2026-12-11";
    private const string Team = "team-authored";
    private const string PkgRels = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string PkgTypes = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string PresentationNs = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string DrawingNs = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string RelationshipsContentType = "application/vnd.openxmlformats-package.relationships+xml";
    private const string PptxMain = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string OdfPresentation = "application/vnd.oasis.opendocument.presentation";
    private const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string ManifestNs = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";

    [TestMethod]
    [Requirement("FR-TST-041")]
    [Requirement("FR-TST-049")]
    public void Add_NewFile_WritesAPendingEntryUploadsAndKeepsTheManifestValid()
    {
        using var repo = new Repo();
        byte[] bytes = Pptx("hello");
        string file = repo.Incoming("Hello Deck.pptx", bytes);

        Result result = repo.Add(
            file,
            Team,
            null,
            "--manual-tag", "smoke",
            "--manual-tag", "feature:table",
            "--producer", "PowerPoint",
            "--producer-version", "16.0",
            "--producer-build", "17928.20114",
            "--notes", "first deck",
            "--redistributable");

        string sha256 = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
        IReadOnlyList<string> scanned = Scanner.ScanFile(file).Tags;
        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output + result.Error);
        Assert.StartsWith(
            FormattableString.Invariant($"corpus add: team-authored/hello-deck (pptx, {bytes.Length} bytes, {scanned.Count} tags, sha256 {sha256}) added to corpus/manifest/team-authored.json; privacy review pending; stored in the local directory "),
            result.Output);

        using JsonDocument manifest = repo.ManifestJson(Team);
        Assert.AreEqual("../manifest.schema.json", manifest.RootElement.GetProperty("$schema").GetString());
        Assert.AreEqual(Team, manifest.RootElement.GetProperty("group").GetString());
        JsonElement entry = manifest.RootElement.GetProperty("entries")[0];
        Assert.AreEqual("team-authored/hello-deck", entry.GetProperty("id").GetString());
        Assert.AreEqual(sha256, entry.GetProperty("sha256").GetString());
        Assert.AreEqual(bytes.Length, entry.GetProperty("size").GetInt32());
        Assert.AreEqual("pptx", entry.GetProperty("format").GetString());
        Assert.AreEqual("team", entry.GetProperty("source").GetString());
        Assert.AreEqual("MIT", entry.GetProperty("license").GetString());
        Assert.AreEqual("none", entry.GetProperty("attribution").GetString());
        Assert.AreEqual("PowerPoint", entry.GetProperty("producer").GetProperty("application").GetString());
        Assert.AreEqual("16.0", entry.GetProperty("producer").GetProperty("version").GetString());
        Assert.AreEqual("17928.20114", entry.GetProperty("producer").GetProperty("build").GetString());
        CollectionAssert.AreEqual(scanned.ToArray(), Strings(entry.GetProperty("tags")), "the tags are the scanner tags");
        AssertStrings(Strings(entry.GetProperty("manualTags")), "feature:table", "smoke"); // manual tags are kept apart and sorted
        Assert.IsTrue(entry.GetProperty("expectations").GetProperty("opensWithoutRepair").GetBoolean());
        Assert.IsTrue(entry.GetProperty("expectations").GetProperty("schemaValid").GetBoolean());
        Assert.AreEqual(0, entry.GetProperty("expectations").GetProperty("knownIssues").GetArrayLength());
        Assert.IsTrue(entry.GetProperty("redistributable").GetBoolean());
        Assert.AreEqual(JsonValueKind.Null, entry.GetProperty("privacyReview").GetProperty("reviewer").ValueKind, "the privacy review is pending");
        Assert.AreEqual(JsonValueKind.Null, entry.GetProperty("privacyReview").GetProperty("date").ValueKind);
        Assert.AreEqual(Today, entry.GetProperty("added").GetString());
        Assert.AreEqual("active", entry.GetProperty("status").GetString());
        Assert.AreEqual("first deck", entry.GetProperty("notes").GetString());

        CollectionAssert.AreEqual(bytes, File.ReadAllBytes(Path.Combine(repo.StoreDirectory, sha256[..2], sha256)), "the file is in the store under its hash");
        AssertValid(repo, 1, 1);

        Result fetch = repo.Run("--store", repo.StoreDirectory, "fetch");
        Assert.AreEqual("corpus fetch: 1 files, 1 downloaded (0 resumed), 0 already in the cache, 0 errors.", fetch.Output.TrimEnd());
        CollectionAssert.AreEqual(bytes, File.ReadAllBytes(Path.Combine(repo.Root, "corpus", ".cache", sha256[..2], sha256)));
    }

    [TestMethod]
    [Requirement("SR-TST-001")]
    [Requirement("FR-TST-049")]
    public void Add_InAnyOrder_KeepsTheEntriesSortedAndGivesIdenticalManifests()
    {
        using var first = new Repo();
        using var second = new Repo();
        string[] names = ["mid", "zeta", "alpha", "beta.v2"];
        foreach (string name in names)
        {
            Assert.AreEqual(Cli.Success, first.Add(first.Incoming(name + ".pptx", Pptx(name)), Team, name).ExitCode);
        }

        foreach (string name in names.Reverse())
        {
            Assert.AreEqual(Cli.Success, second.Add(second.Incoming(name + ".pptx", Pptx(name)), Team, name).ExitCode);
        }

        using JsonDocument manifest = first.ManifestJson(Team);
        string[] ids = [.. manifest.RootElement.GetProperty("entries").EnumerateArray().Select(static e => e.GetProperty("id").GetString()!)];
        AssertStrings(ids, "team-authored/alpha", "team-authored/beta.v2", "team-authored/mid", "team-authored/zeta");
        Assert.AreEqual(first.ManifestText(Team), second.ManifestText(Team), "the same files give the same bytes whatever the order");
        AssertValid(first, 1, 4);
        AssertValid(second, 1, 4);
    }

    [TestMethod]
    [Requirement("FR-TST-049")]
    public void Add_SameContentAgain_IsRejectedAcrossGroupsAndRetiredEntriesAndNothingChanges()
    {
        using var repo = new Repo();
        byte[] bytes = Pptx("same");
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("one.pptx", bytes), Team, "alpha").ExitCode);
        string before = repo.ManifestText(Team);

        Result other = repo.Add(repo.Incoming("copy.pptx", bytes), "m365", "copy");

        Assert.AreEqual(Cli.ValidationFailed, other.ExitCode, other.Output);
        Assert.Contains("corpus/manifest/team-authored.json: error ADD002: the content is already in the corpus as the entry 'team-authored/alpha'", other.Output);
        Assert.Contains("corpus add: nothing was added.", other.Output);
        Assert.IsFalse(File.Exists(repo.ManifestPath("m365")), "no manifest of the new group is created");
        Assert.AreEqual(before, repo.ManifestText(Team));

        Assert.AreEqual(Cli.Success, repo.Run("retire", "team-authored/alpha", "--reason", "gone").ExitCode);
        string retired = repo.ManifestText(Team);
        Result again = repo.Add(repo.Incoming("copy2.pptx", bytes), Team, "beta");

        Assert.AreEqual(Cli.ValidationFailed, again.ExitCode, again.Output);
        Assert.Contains("error ADD002: the content is already in the corpus as the retired entry 'team-authored/alpha'", again.Output);
        Assert.AreEqual(retired, repo.ManifestText(Team));
        AssertValid(repo, 1, 1);
    }

    [TestMethod]
    [Requirement("FR-TST-050")]
    public void Add_IdOfARetiredEntry_IsNeverReused()
    {
        using var repo = new Repo();
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("a.pptx", Pptx("first")), Team, "alpha").ExitCode);
        Assert.AreEqual(Cli.Success, repo.Run("retire", "team-authored/alpha", "--reason", "replaced").ExitCode);
        string before = repo.ManifestText(Team);

        Result result = repo.Add(repo.Incoming("b.pptx", Pptx("other content")), Team, "alpha");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
        Assert.Contains("corpus/manifest/team-authored.json: error ADD004: the id 'team-authored/alpha' belongs to a retired entry and is never reused for other content (FR-TST-050); choose another --name", result.Output);
        Assert.AreEqual(before, repo.ManifestText(Team));
        Assert.IsFalse(Directory.Exists(repo.StoreDirectory) && Directory.EnumerateFiles(repo.StoreDirectory, "*", SearchOption.AllDirectories).Count() > 1, "the rejected file is not uploaded");
        AssertValid(repo, 1, 1);
    }

    [TestMethod]
    [Requirement("FR-TST-049")]
    public void Add_IdOfAnActiveEntry_IsRejected()
    {
        using var repo = new Repo();
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("a.pptx", Pptx("first")), Team, "alpha").ExitCode);
        string before = repo.ManifestText(Team);

        Result result = repo.Add(repo.Incoming("b.pptx", Pptx("second")), Team, "alpha");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
        Assert.Contains("error ADD003: the id 'team-authored/alpha' is already taken by an active entry; choose another --name", result.Output);
        Assert.AreEqual(before, repo.ManifestText(Team));
    }

    [TestMethod]
    [Requirement("FR-TST-049")]
    [Requirement("FR-TST-070")]
    public void Add_WithoutGroupLicenseOrSource_IsAUsageError()
    {
        using var repo = new Repo();
        string file = repo.Incoming("a.pptx", Pptx("a"));

        Result noGroup = repo.Run("--store", repo.StoreDirectory, "add", file, "--license", "MIT", "--source", "team");
        Result noLicense = repo.Run("--store", repo.StoreDirectory, "add", file, "--group", Team, "--source", "team");
        Result noSource = repo.Run("--store", repo.StoreDirectory, "add", file, "--group", Team, "--license", "MIT");
        Result badSource = repo.Run("--store", repo.StoreDirectory, "add", file, "--group", Team, "--license", "MIT", "--source", "somewhere");

        Assert.AreEqual(Cli.UsageError, noGroup.ExitCode);
        Assert.Contains("add needs --group", noGroup.Error);
        Assert.AreEqual(Cli.UsageError, noLicense.ExitCode);
        Assert.Contains("add needs --license", noLicense.Error);
        Assert.AreEqual(Cli.UsageError, noSource.ExitCode);
        Assert.Contains("add needs --source", noSource.Error);
        Assert.AreEqual(Cli.UsageError, badSource.ExitCode);
        Assert.Contains("--source 'somewhere' must be 'team' or an http(s) URL", badSource.Error);
        Assert.IsFalse(File.Exists(repo.ManifestPath(Team)));
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public void Add_BadArguments_AreUsageErrors()
    {
        using var repo = new Repo();
        string file = repo.Incoming("a.pptx", Pptx("a"));
        string unusable = repo.Incoming("###.pptx", Pptx("b"));

        Assert.AreEqual(Cli.UsageError, repo.Add(file, "Bad_Group", null).ExitCode);
        Assert.AreEqual(Cli.UsageError, repo.Add(file, Team, "Not Valid").ExitCode);
        Assert.AreEqual(Cli.UsageError, repo.Add(file, Team, null, "--manual-tag", "two words").ExitCode);
        Assert.AreEqual(Cli.UsageError, repo.Add(file, Team, null, "--added", "12/11/2026").ExitCode);
        Result noName = repo.Add(unusable, Team, null);
        Assert.AreEqual(Cli.UsageError, noName.ExitCode);
        Assert.Contains("give --name", noName.Error);
        Result missing = repo.Add(Path.Combine(repo.Root, "incoming", "none.pptx"), Team, null);
        Assert.AreEqual(Cli.UsageError, missing.ExitCode);
        Assert.Contains("file not found", missing.Error);
        Assert.AreEqual(Cli.UsageError, repo.Run("--store", repo.StoreDirectory, "add", file, "--group", Team, "--license", "MIT", "--source", "team", "--opens-without-repair", "maybe").ExitCode);
        Assert.IsFalse(File.Exists(repo.ManifestPath(Team)));
    }

    [TestMethod]
    [Requirement("FR-TST-049")]
    public void Add_InvalidLicense_IsRejectedByTheLicenseCheckAndWritesAndUploadsNothing()
    {
        using var repo = new Repo();
        string file = repo.Incoming("a.pptx", Pptx("a"));

        Result result = repo.Run("--store", repo.StoreDirectory, "add", file, "--group", Team, "--license", "MIT!", "--source", "team", "--added", Today);

        // T36.02.06: the license check runs before the manifest is written, so the schema is only a second line of defence.
        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
        Assert.Contains("error LIC001", result.Output);
        Assert.Contains("'MIT!' is not a valid SPDX license expression", result.Output);
        Assert.Contains("corpus add: the license check failed; nothing was added (1 errors).", result.Output);
        Assert.IsFalse(File.Exists(repo.ManifestPath(Team)), "the new manifest is taken back");
        Assert.IsFalse(Directory.Exists(repo.StoreDirectory), "nothing is uploaded");
    }

    [TestMethod]
    [Requirement("FR-TST-049")]
    public void Add_UploadFailure_PutsTheManifestBack()
    {
        using var repo = new Repo();
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("a.pptx", Pptx("a")), Team, "alpha").ExitCode);
        string before = repo.ManifestText(Team);
        string notADirectory = repo.Incoming("store-is-a-file", [1, 2, 3]);

        Result existingGroup = repo.Run("--store", notADirectory, "add", repo.Incoming("b.pptx", Pptx("b")), "--group", Team, "--license", "MIT", "--source", "team", "--added", Today);
        Result newGroup = repo.Run("--store", notADirectory, "add", repo.Incoming("c.pptx", Pptx("c")), "--group", "m365", "--license", "MIT", "--source", "team", "--added", Today);

        Assert.AreEqual(Cli.ValidationFailed, existingGroup.ExitCode, existingGroup.Output);
        Assert.Contains("error ADD006: the upload to the local directory", existingGroup.Output);
        Assert.Contains("corpus add: nothing was added.", existingGroup.Output);
        Assert.AreEqual(Cli.ValidationFailed, newGroup.ExitCode, newGroup.Output);
        Assert.AreEqual(before, repo.ManifestText(Team), "the manifest has the bytes it had");
        Assert.IsFalse(File.Exists(repo.ManifestPath("m365")), "a manifest that was new is deleted");
        AssertValid(repo, 1, 1);
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public void Add_WithoutAStore_IsAUsageErrorAndWritesNothing()
    {
        using var repo = new Repo();
        string file = repo.Incoming("a.pptx", Pptx("a"));
        CommandOptions options = Options("--group", Team, "--license", "MIT", "--source", "team");
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        int exitCode = AddCommand.Run(file, new CorpusLayout(repo.Root), repo.Root, options, new StoreOptions(), output, error, static _ => null);

        Assert.AreEqual(Cli.UsageError, exitCode);
        Assert.Contains("no corpus store is configured", error.ToString());
        Assert.IsFalse(File.Exists(repo.ManifestPath(Team)));
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public void Add_WithoutAStoreOption_UsesTheEnvironment()
    {
        using var repo = new Repo();
        string file = repo.Incoming("a.pptx", Pptx("a"));
        CommandOptions options = Options("--group", Team, "--license", "MIT", "--source", "team", "--added", Today);
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        int exitCode = AddCommand.Run(file, new CorpusLayout(repo.Root), repo.Root, options, new StoreOptions(), output, error, name => name == StoreFactory.StoreVariable ? repo.StoreDirectory : null);

        Assert.AreEqual(Cli.Success, exitCode, output.ToString() + error);
        Assert.IsTrue(Directory.EnumerateFiles(repo.StoreDirectory, "*", SearchOption.AllDirectories).Any());
    }

    [TestMethod]
    [Requirement("FR-TST-049")]
    public void Add_TodayIsTheDefaultAddedDate()
    {
        using var repo = new Repo();
        string file = repo.Incoming("a.pptx", Pptx("a"));
        CommandOptions options = Options("--group", Team, "--license", "MIT", "--source", "team");
        var clock = new FixedTime(new DateTimeOffset(2027, 3, 4, 23, 59, 0, TimeSpan.Zero));
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        int exitCode = AddCommand.Run(file, new CorpusLayout(repo.Root), repo.Root, options, Store(repo.StoreDirectory), output, error, static _ => null, clock);

        Assert.AreEqual(Cli.Success, exitCode, output.ToString() + error);
        using JsonDocument manifest = repo.ManifestJson(Team);
        Assert.AreEqual("2027-03-04", manifest.RootElement.GetProperty("entries")[0].GetProperty("added").GetString());
    }

    [TestMethod]
    [Requirement("FR-TST-049")]
    public void Add_FileBelowAnAsposeDirectory_IsNeverRead()
    {
        using var repo = new Repo();
        string path = Path.Combine(repo.Root, "Aspose.Slides", "x.pptx");

        Result result = repo.Add(path, Team, "x");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
        Assert.Contains("error ADD005: files below an Aspose.Slides directory are never read (ADR-0006)", result.Output);
        Assert.IsFalse(File.Exists(repo.ManifestPath(Team)));
    }

    // The injected fault: an attribute that p:cSld does not have.
    [TestMethod]
    [Requirement("FR-TST-194")]
    public void Add_FileWithSchemaErrors_RecordsThemInTheExpectations()
    {
        string repository = ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory);
        var suites = ExternalSuites.Open(repository);
        if (!new SchemaCache(suites).HasEcma376())
        {
            Assert.Inconclusive("The ECMA-376 schemas are not in the cache. Fetch them with: " + ExternalSuites.FetchCommand);
        }

        using var repo = new Repo();
        repo.WriteText("tests/external-suites.json", File.ReadAllText(Path.Combine(repository, "tests", "external-suites.json")));
        foreach (string file in Directory.EnumerateFiles(Path.Combine(suites.CacheDirectory, "suites"), "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(repo.Root, "docs", "standards", "cache", Path.GetRelativePath(suites.CacheDirectory, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }

        OpcBuilder builder = MinimalPptx.CreateBuilder(MinimalPptxVariant.Transitional);
        byte[] good = builder.Build();
        int index = builder.Parts.ToList().FindIndex(static part => part.PartName == MinimalPptx.SlidePartName);
        OpcPart slide = builder.Parts[index];
        OpcPart changed = new(slide.PartName, slide.ContentType, slide.Xml!.Replace("<p:cSld>", "<p:cSld injected=\"1\">", StringComparison.Ordinal));
        foreach (OpcRelationship relationship in slide.Relationships)
        {
            changed.Relationships.Add(relationship);
        }

        builder.Parts[index] = changed;
        byte[] bad = builder.Build();

        Result valid = repo.Add(repo.Incoming("good.pptx", good), "team", "a-good");
        Result invalid = repo.Add(repo.Incoming("bad.pptx", bad), "team", "b-bad");

        Assert.AreEqual(Cli.Success, valid.ExitCode, valid.Output + valid.Error);
        Assert.AreEqual(Cli.Success, invalid.ExitCode, invalid.Output + invalid.Error);
        using JsonDocument manifest = repo.ManifestJson("team");
        JsonElement entries = manifest.RootElement.GetProperty("entries");
        Assert.IsTrue(entries[0].GetProperty("expectations").GetProperty("schemaValid").GetBoolean(), valid.Output);
        Assert.IsFalse(entries[1].GetProperty("expectations").GetProperty("schemaValid").GetBoolean());
        StringAssert.Contains(invalid.Output, "injected");
    }

    [TestMethod]
    [Requirement("FR-TST-049")]
    public void Add_ScannerProblem_ExpectsAFileThatDoesNotOpenAndTakesKnownIssues()
    {
        using var repo = new Repo();
        byte[] truncated = [.. Pptx("broken").AsSpan(0, 120)];

        Result result = repo.Add(repo.Incoming("broken.pptx", truncated), "malformed", "broken", "--known-issue", "ISSUE-2", "--known-issue", "ISSUE-1", "--manual-tag", "malformed");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output + result.Error);
        using JsonDocument manifest = repo.ManifestJson("malformed");
        JsonElement expectations = manifest.RootElement.GetProperty("entries")[0].GetProperty("expectations");
        Assert.IsFalse(expectations.GetProperty("opensWithoutRepair").GetBoolean());
        Assert.IsFalse(expectations.GetProperty("schemaValid").GetBoolean());
        AssertStrings(Strings(expectations.GetProperty("knownIssues")), "ISSUE-1", "ISSUE-2");
        AssertValid(repo, 1, 1);
    }

    [TestMethod]
    [Requirement("FR-TST-047")]
    [DataRow("malformed")]
    [DataRow("hostile")]
    public void Add_ToMalformedOrHostileGroup_TagsTheEntryWithItsGroup(string group)
    {
        using var repo = new Repo();

        Result result = repo.Add(repo.Incoming("odd.pptx", Pptx("odd")), group, "odd", "--manual-tag", "feature:table");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output + result.Error);
        using JsonDocument manifest = repo.ManifestJson(group);
        AssertStrings(Strings(manifest.RootElement.GetProperty("entries")[0].GetProperty("manualTags")), "feature:table", group);
        AssertValid(repo, 1, 1);
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    [Requirement("FR-TST-044")]
    public void Tag_AddsAndRemovesManualTagsInOrderAndLeavesTheScannerTagsAlone()
    {
        using var repo = new Repo();
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("a.pptx", Pptx("a")), Team, "alpha", "--manual-tag", "smoke").ExitCode);
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("b.pptx", Pptx("b")), Team, "beta", "--manual-tag", "keep").ExitCode);
        string[] scannerTags = TagsOf(repo, "team-authored/alpha");

        Result result = repo.Run("tag", "team-authored/alpha", "+zeta", "+feature:table", "-smoke", "+zeta");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output + result.Error);
        Assert.AreEqual("corpus tag: team-authored/alpha: 2 added, 1 removed, manual tags: feature:table zeta.\n", result.Output);
        using (JsonDocument manifest = repo.ManifestJson(Team))
        {
            JsonElement alpha = manifest.RootElement.GetProperty("entries")[0];
            AssertStrings(Strings(alpha.GetProperty("manualTags")), "feature:table", "zeta");
            CollectionAssert.AreEqual(scannerTags, Strings(alpha.GetProperty("tags")));
            AssertStrings(Strings(manifest.RootElement.GetProperty("entries")[1].GetProperty("manualTags")), "keep"); // other entries are untouched
        }

        AssertValid(repo, 1, 2);
        string before = repo.ManifestText(Team);
        Result unchanged = repo.Run("tag", "team-authored/alpha", "+zeta");
        Assert.AreEqual(Cli.Success, unchanged.ExitCode);
        Assert.AreEqual("corpus tag: team-authored/alpha: no change, manual tags: feature:table zeta.\n", unchanged.Output);
        Assert.AreEqual(before, repo.ManifestText(Team));

        Result emptied = repo.Run("tag", "team-authored/alpha", "-feature:table", "-zeta");
        Assert.AreEqual(Cli.Success, emptied.ExitCode);
        Assert.AreEqual("corpus tag: team-authored/alpha: 0 added, 2 removed, manual tags: (none).\n", emptied.Output);
        AssertValid(repo, 1, 2);
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public void Tag_Problems_ChangeNothing()
    {
        using var repo = new Repo();
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("a.pptx", Pptx("a")), Team, "alpha", "--manual-tag", "smoke").ExitCode);
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("b.pptx", Pptx("b")), Team, "beta").ExitCode);
        Assert.AreEqual(Cli.Success, repo.Run("retire", "team-authored/beta", "--reason", "gone").ExitCode);
        string before = repo.ManifestText(Team);

        Result unknown = repo.Run("tag", "team-authored/none", "+x");
        Result absent = repo.Run("tag", "team-authored/alpha", "-nope", "+fresh");
        Result scanner = repo.Run("tag", "team-authored/alpha", "-format:pptx");
        Result retired = repo.Run("tag", "team-authored/beta", "+x");
        Result minusH = repo.Run("tag", "team-authored/alpha", "-h");

        Assert.AreEqual(Cli.ValidationFailed, unknown.ExitCode);
        Assert.Contains("error TAG001: the id 'team-authored/none' is not in the corpus", unknown.Output);
        Assert.AreEqual(Cli.ValidationFailed, absent.ExitCode);
        Assert.Contains("corpus/manifest/team-authored.json: error TAG003: 'nope' is not a manual tag of 'team-authored/alpha'", absent.Output);
        Assert.AreEqual(Cli.ValidationFailed, scanner.ExitCode);
        Assert.Contains("error TAG003: 'format:pptx' is not a manual tag of 'team-authored/alpha'; scanner tags cannot be removed", scanner.Output);
        Assert.AreEqual(Cli.ValidationFailed, retired.ExitCode);
        Assert.Contains("error TAG002: 'team-authored/beta' is retired", retired.Output);
        Assert.AreEqual(Cli.ValidationFailed, minusH.ExitCode, "-h after tag is a tag to remove, not a request for help");
        Assert.Contains("error TAG003: 'h' is not a manual tag", minusH.Output);
        Assert.AreEqual(before, repo.ManifestText(Team), "no failed command writes");

        foreach (string[] args in new string[][] { ["tag", "team-authored/alpha", "smoke"], ["tag", "team-authored/alpha", "+a", "-a"], ["tag", "team-authored/alpha", "+"], ["tag", "team-authored/alpha", "+(x)"], ["tag", "team-authored/alpha"] })
        {
            Result usage = repo.Run(args);
            Assert.AreEqual(Cli.UsageError, usage.ExitCode, string.Join(' ', args));
        }

        Assert.AreEqual(before, repo.ManifestText(Team));
    }

    [TestMethod]
    [Requirement("FR-TST-050")]
    public void Retire_SetsTheStatusAndTheReasonAndKeepsTheEntry()
    {
        using var repo = new Repo();
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("a.pptx", Pptx("a")), Team, "alpha").ExitCode);
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("b.pptx", Pptx("b")), Team, "beta", "--notes", "Made in PowerPoint.").ExitCode);
        string sha256 = ShaOf(repo, "team-authored/alpha");

        Result result = repo.Run("retire", "team-authored/alpha", "--reason", "Replaced by team-authored/beta.");
        Result withNotes = repo.Run("retire", "team-authored/beta", "--reason", "Dropped.");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output + result.Error);
        Assert.AreEqual("corpus retire: team-authored/alpha retired in corpus/manifest/team-authored.json; the id and the hash stay taken.\n", result.Output);
        Assert.AreEqual(Cli.Success, withNotes.ExitCode);
        using JsonDocument manifest = repo.ManifestJson(Team);
        JsonElement alpha = manifest.RootElement.GetProperty("entries")[0];
        Assert.AreEqual("retired", alpha.GetProperty("status").GetString());
        Assert.AreEqual("Replaced by team-authored/beta.", alpha.GetProperty("notes").GetString());
        Assert.AreEqual(sha256, alpha.GetProperty("sha256").GetString(), "the entry keeps its hash");
        Assert.AreEqual("Made in PowerPoint. Retired: Dropped.", manifest.RootElement.GetProperty("entries")[1].GetProperty("notes").GetString());
        AssertValid(repo, 1, 2);

        Result fetch = repo.Run("--store", repo.StoreDirectory, "fetch");
        Assert.AreEqual("corpus fetch: 0 files, 0 downloaded (0 resumed), 0 already in the cache, 0 errors.", fetch.Output.TrimEnd(), "retired entries are not fetched");
    }

    [TestMethod]
    [Requirement("FR-TST-050")]
    public void Retire_Problems_ChangeNothing()
    {
        using var repo = new Repo();
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("a.pptx", Pptx("a")), Team, "alpha").ExitCode);
        Assert.AreEqual(Cli.Success, repo.Run("retire", "team-authored/alpha", "--reason", "gone").ExitCode);
        string before = repo.ManifestText(Team);

        Result already = repo.Run("retire", "team-authored/alpha", "--reason", "again");
        Result unknown = repo.Run("retire", "team-authored/none", "--reason", "x");
        Result noReason = repo.Run("retire", "team-authored/alpha");
        Result blank = repo.Run("retire", "team-authored/alpha", "--reason", "  ");

        Assert.AreEqual(Cli.ValidationFailed, already.ExitCode);
        Assert.Contains("error RET002: 'team-authored/alpha' is already retired", already.Output);
        Assert.AreEqual(Cli.ValidationFailed, unknown.ExitCode);
        Assert.Contains("error RET001: the id 'team-authored/none' is not in the corpus", unknown.Output);
        Assert.AreEqual(Cli.UsageError, noReason.ExitCode);
        Assert.Contains("retire needs --reason", noReason.Error);
        Assert.AreEqual(Cli.UsageError, blank.ExitCode);
        Assert.AreEqual(before, repo.ManifestText(Team));
    }

    [TestMethod]
    [Requirement("FR-TST-048")]
    [Requirement("FR-TST-050")]
    public void Retire_EntryOfASubset_WarnsAboutTheSubset()
    {
        using var repo = new Repo();
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("a.pptx", Pptx("a")), Team, "alpha").ExitCode);
        repo.WriteText("corpus/subsets/m1-roundtrip.txt", "# members\nteam-authored/alpha\n\n");
        repo.WriteText("corpus/subsets/m0-smoke.txt", "team-authored/other\n");

        Result result = repo.Run("retire", "team-authored/alpha", "--reason", "gone");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output);
        Assert.AreEqual(
            "corpus/subsets/m1-roundtrip.txt: warning RET010: the subset 'm1-roundtrip' still lists the retired id 'team-authored/alpha'; remove it in the same pull request\n"
            + "corpus retire: team-authored/alpha retired in corpus/manifest/team-authored.json; the id and the hash stay taken.\n",
            result.Output);
    }

    [TestMethod]
    [Requirement("FR-TST-048")]
    public void Retire_SubsetWithTrailingComment_StillFindsTheId()
    {
        using var repo = new Repo();
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("a.pptx", Pptx("a")), Team, "alpha").ExitCode);
        repo.WriteText("corpus/subsets/m1-roundtrip.txt", "# members\nteam-authored/alpha   # the blank deck\n");

        Result result = repo.Run("retire", "team-authored/alpha", "--reason", "gone");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output);
        Assert.Contains("warning RET010: the subset 'm1-roundtrip' still lists the retired id 'team-authored/alpha'", result.Output);
    }

    [TestMethod]
    [Requirement("SR-TST-001")]
    public void Commands_OnInvalidManifests_RefuseAndWriteNothing()
    {
        using var repo = new Repo();
        string file = repo.Incoming("a.pptx", Pptx("a"));
        repo.WriteText("corpus/manifest/broken.json", "{");

        Result add = repo.Add(file, Team, "alpha");
        Result tag = repo.Run("tag", "x/y", "+z");
        Result retire = repo.Run("retire", "x/y", "--reason", "r");
        Result report = repo.Run("report");

        foreach (Result result in new[] { add, tag, retire, report })
        {
            Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
            Assert.Contains("corpus/manifest/broken.json(1): error MAN001", result.Output);
            Assert.Contains("the manifests are not valid; run 'validate' and fix them first", result.Output);
        }

        Assert.IsFalse(File.Exists(repo.ManifestPath(Team)));
        Assert.IsFalse(Directory.Exists(repo.StoreDirectory));
    }

    [TestMethod]
    [Requirement("FR-TST-051")]
    public void Report_CountsFormatsGroupsTagsAndSubsets_AndListsFeaturesWithFewerThanThreeFiles()
    {
        using var repo = new Repo();
        BuildReportCorpus(repo);

        Result markdown = repo.Run("report");

        Assert.AreEqual(Cli.Success, markdown.ExitCode, markdown.Output + markdown.Error);
        int distinct = DistinctActiveTags(repo);
        string output = markdown.Output;
        Assert.StartsWith("# Corpus report\n\n## Summary\n", output);
        Assert.AreEqual(
            "| Item | Value |\n| --- | --- |\n| Entries | 5 |\n| Active | 4 |\n| Retired | 1 |\n| Privacy review pending | 4 |\n| Source groups | 2 |\n| Formats | 2 |\n"
            + FormattableString.Invariant($"| Distinct tags | {distinct} |\n| Subsets | 2 |\n"),
            MarkdownSection(output, "Summary"));
        Assert.AreEqual("| Format | Files |\n| --- | --- |\n| `pptx` | 3 |\n| `odp` | 1 |\n", MarkdownSection(output, "Formats"));
        Assert.AreEqual("| Group | Active | Retired |\n| --- | --- | --- |\n| `m365` | 1 | 0 |\n| `team-authored` | 3 | 1 |\n", MarkdownSection(output, "Source groups"));
        Assert.AreEqual(
            "| Subset | Members | Active | Not active |\n| --- | --- | --- | --- |\n| `m0-smoke` | 1 | 1 | 0 |\n| `m1-roundtrip` | 4 | 2 | 2 |\n",
            MarkdownSection(output, "Subsets"));

        string tags = MarkdownSection(output, "Tags");
        Assert.Contains("| `format:pptx` | 3 |\n", tags);
        Assert.Contains("| `format:odp` | 1 |\n", tags);
        Assert.Contains("| `feature:ink` | 3 |\n", tags);
        Assert.Contains("| `feature:table` | 2 |\n", tags, "the retired file is not counted");
        Assert.Contains("| `smoke` | 2 |\n", tags, "manual tags are counted too");
        Assert.IsLessThan(tags.IndexOf("| `feature:chart` | 2 |", StringComparison.Ordinal), tags.IndexOf("| `feature:ink` | 3 |", StringComparison.Ordinal), "tags are ordered by count, highest first");
        Assert.IsLessThan(tags.IndexOf("| `smoke` | 2 |", StringComparison.Ordinal), tags.IndexOf("| `feature:chart` | 2 |", StringComparison.Ordinal), "and by name within a count");

        string features = MarkdownSection(output, "Features with fewer than 3 files");
        Assert.StartsWith("| Feature | Files | Ids |\n| --- | --- | --- |\n", features);
        Assert.Contains("| `el:a:tbl` | 2 | `team-authored/a, team-authored/b` |\n", features);
        Assert.Contains("| `feature:chart` | 2 | `m365/e, team-authored/d` |\n", features);
        Assert.Contains("| `feature:table` | 2 | `team-authored/a, team-authored/b` |\n", features);
        Assert.Contains("| `el:office:body` | 1 | `team-authored/d` |\n", features, "an element of one file is a thin feature");
        Assert.DoesNotContain("feature:ink", features, "a feature of three files is not thin");
        Assert.DoesNotContain("`el:p:sp`", features);
        Assert.DoesNotContain("smoke", features, "only el: and feature: tags are features");

        CollectionAssert.AreEqual(
            features.Split('\n').Where(static l => l.StartsWith("| `", StringComparison.Ordinal)).Select(static l => l.Split('`')[1]).Order(StringComparer.Ordinal).ToArray(),
            features.Split('\n').Where(static l => l.StartsWith("| `", StringComparison.Ordinal)).Select(static l => l.Split('`')[1]).ToArray(),
            "features are in ordinal order");
        Assert.AreEqual(output, repo.Run("report").Output, "running twice gives identical output");
        Assert.AreEqual(output, repo.Run("report", "--format", "markdown").Output);
    }

    [TestMethod]
    [Requirement("FR-TST-051")]
    public void Report_AsText_AlignsTheColumns()
    {
        using var repo = new Repo();
        BuildReportCorpus(repo);

        Result result = repo.Run("report", "--format", "text");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output + result.Error);
        Assert.StartsWith("Corpus report\n\nSummary\n  " + "Item".PadRight(24) + "Value\n  " + "Entries".PadRight(24) + "5\n", result.Output);
        Assert.AreEqual("  Format  Files\n  pptx    3\n  odp     1\n", TextSection(result.Output, "Formats"));
        Assert.AreEqual("  Group          Active  Retired\n  m365           1       0\n  team-authored  3       1\n", TextSection(result.Output, "Source groups"));
        Assert.AreEqual(
            "  Subset        Members  Active  Not active\n  m0-smoke      1        1       0\n  m1-roundtrip  4        2       2\n",
            TextSection(result.Output, "Subsets"));
        string[] chart = TextSection(result.Output, "Features with fewer than 3 files").Split('\n').Single(static l => l.StartsWith("  feature:chart ", StringComparison.Ordinal)).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        AssertStrings(chart, "feature:chart", "2", "m365/e,", "team-authored/d");
        Assert.DoesNotContain("|", result.Output);
        Assert.DoesNotContain("`", result.Output);
        Assert.AreEqual(result.Output, repo.Run("report", "--format", "text").Output);
    }

    [TestMethod]
    [Requirement("FR-TST-051")]
    public void Report_OfAnEmptyCorpus_HasEmptySections()
    {
        using var repo = new Repo();

        Result markdown = repo.Run("report");
        Result text = repo.Run("report", "--format", "text");

        Assert.AreEqual(Cli.Success, markdown.ExitCode);
        Assert.AreEqual("None.\n", MarkdownSection(markdown.Output, "Formats"));
        Assert.AreEqual("None.\n", MarkdownSection(markdown.Output, "Features with fewer than 3 files"));
        Assert.Contains("| Entries | 0 |", markdown.Output);
        Assert.AreEqual(Cli.Success, text.ExitCode);
        Assert.AreEqual("  none\n", TextSection(text.Output, "Tags"));
    }

    [TestMethod]
    [Requirement("FR-TST-051")]
    public void Report_UnknownFormat_IsAUsageError()
    {
        using var repo = new Repo();

        Result result = repo.Run("report", "--format", "html");

        Assert.AreEqual(Cli.UsageError, result.ExitCode);
        Assert.Contains("--format must be markdown or text", result.Error);
    }

    [TestMethod]
    [Requirement("SR-TST-001")]
    public void ManifestWriter_RewritesTheCommittedStyleUnchanged()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Corpus", "Valid", "corpus", "manifest", "team-authored.json");
        string text = File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);
        var root = (JsonObject)JsonNode.Parse(text)!;

        string written = Encoding.UTF8.GetString(ManifestWriter.Write(root));

        Assert.AreEqual(text, written);
    }

    [TestMethod]
    [Requirement("SR-TST-001")]
    public void ManifestWriter_LongTagListsGetOneTagPerLineAndStayParseable()
    {
        JsonArray tags = [.. Enumerable.Range(0, 30).Select(static i => (JsonNode?)JsonValue.Create("tag-" + i.ToString("D2", CultureInfo.InvariantCulture)))];
        JsonObject root = new()
        {
            ["group"] = Team,
            ["entries"] = new JsonArray(new JsonObject { ["id"] = "team-authored/x", ["tags"] = tags, ["manualTags"] = new JsonArray("a", "b"), ["note"] = "café \"q\" + <b>" }),
        };

        string written = Encoding.UTF8.GetString(ManifestWriter.Write(root));

        Assert.Contains("      \"tags\": [\n        \"tag-00\",\n        \"tag-01\",\n", written);
        Assert.Contains("        \"tag-29\"\n      ],\n      \"manualTags\": [\"a\", \"b\"],\n", written);
        Assert.Contains("\"note\": \"café \\\"q\\\" + <b>\"", written, "text is written as UTF-8, not as escapes");
        Assert.EndsWith("    }\n  ]\n}\n", written);
        Assert.DoesNotContain("\r", written);
        using var parsed = JsonDocument.Parse(written);
        Assert.AreEqual(30, parsed.RootElement.GetProperty("entries")[0].GetProperty("tags").GetArrayLength());
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public void Help_ListsTheNewCommands()
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        int exitCode = Cli.Run(["help"], output, error, Environment.CurrentDirectory);

        Assert.AreEqual(Cli.Success, exitCode);
        foreach (string command in new[] { "  add <file>", "  tag <id> +tag -tag", "  retire <id> --reason", "  report ", "ADD004", "TAG003", "RET002" })
        {
            Assert.Contains(command, output.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public void Run_WrongArityOfTheNewCommands_IsAUsageError()
    {
        using var repo = new Repo();

        foreach (string[] args in new string[][] { ["add"], ["add", "a", "b"], ["retire"], ["report", "x"], ["tag"] })
        {
            Result result = repo.Run(args);
            Assert.AreEqual(Cli.UsageError, result.ExitCode, string.Join(' ', args));
            Assert.Contains("unknown command or arguments", result.Error);
        }
    }

    private static void BuildReportCorpus(Repo repo)
    {
        Add(repo, "a.pptx", Pptx("a", table: true), Team, "a", "--manual-tag", "feature:table", "--manual-tag", "feature:ink", "--manual-tag", "smoke");
        Add(repo, "b.pptx", Pptx("b", table: true), Team, "b", "--manual-tag", "feature:table", "--manual-tag", "feature:ink", "--manual-tag", "smoke");
        Add(repo, "c.pptx", Pptx("c", table: true), Team, "c", "--manual-tag", "feature:table");
        Add(repo, "d.odp", Odp("d"), Team, "d", "--manual-tag", "feature:chart");
        Add(repo, "e.pptx", Pptx("e"), "m365", "e", "--manual-tag", "feature:chart", "--manual-tag", "feature:ink");
        repo.WriteText("corpus/subsets/m1-roundtrip.txt", "# comment\nteam-authored/a\nteam-authored/b\nteam-authored/c\nteam-authored/zzz\n");
        repo.WriteText("corpus/subsets/m0-smoke.txt", "team-authored/a\n");
        Result retire = repo.Run("retire", "team-authored/c", "--reason", "superseded");
        Assert.AreEqual(Cli.Success, retire.ExitCode, retire.Output);
        AssertValid(repo, 2, 5);
    }

    private static void Add(Repo repo, string fileName, byte[] bytes, string group, string name, params string[] extra)
    {
        Result result = repo.Add(repo.Incoming(fileName, bytes), group, name, extra);
        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output + result.Error);
    }

    private static void AssertValid(Repo repo, int manifests, int entries)
    {
        Result validate = repo.Run("validate");
        Assert.AreEqual(Cli.Success, validate.ExitCode, validate.Output);
        Assert.AreEqual(FormattableString.Invariant($"corpus validate: {manifests} manifests, {entries} entries, 0 errors."), validate.Output.TrimEnd());
    }

    private static void AssertStrings(string[] actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual);
    }

    private static string[] Strings(JsonElement array)
    {
        return [.. array.EnumerateArray().Select(static e => e.GetString()!)];
    }

    private static string[] TagsOf(Repo repo, string id)
    {
        using JsonDocument manifest = repo.ManifestJson(id[..id.IndexOf('/', StringComparison.Ordinal)]);
        JsonElement entry = manifest.RootElement.GetProperty("entries").EnumerateArray().Single(e => e.GetProperty("id").GetString() == id);
        return Strings(entry.GetProperty("tags"));
    }

    private static string ShaOf(Repo repo, string id)
    {
        using JsonDocument manifest = repo.ManifestJson(id[..id.IndexOf('/', StringComparison.Ordinal)]);
        return manifest.RootElement.GetProperty("entries").EnumerateArray().Single(e => e.GetProperty("id").GetString() == id).GetProperty("sha256").GetString()!;
    }

    private static int DistinctActiveTags(Repo repo)
    {
        HashSet<string> tags = new(StringComparer.Ordinal);
        foreach (string group in new[] { Team, "m365" })
        {
            using JsonDocument manifest = repo.ManifestJson(group);
            foreach (JsonElement entry in manifest.RootElement.GetProperty("entries").EnumerateArray())
            {
                if (entry.GetProperty("status").GetString() == "active")
                {
                    tags.UnionWith(Strings(entry.GetProperty("tags")));
                    tags.UnionWith(Strings(entry.GetProperty("manualTags")));
                }
            }
        }

        return tags.Count;
    }

    private static string MarkdownSection(string output, string title)
    {
        string heading = "## " + title + "\n\n";
        int start = output.IndexOf(heading, StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, start, "section " + title);
        start += heading.Length;
        int end = output.IndexOf("\n## ", start, StringComparison.Ordinal);
        return end < 0 ? output[start..] : output[start..end];
    }

    private static string TextSection(string output, string title)
    {
        string heading = "\n" + title + "\n";
        int start = output.IndexOf(heading, StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, start, "section " + title);
        start += heading.Length;
        int end = output.IndexOf("\n\n", start, StringComparison.Ordinal);
        return end < 0 ? output[start..] : output[start..(end + 1)];
    }

    private static CommandOptions Options(params string[] args)
    {
        CommandOptions options = new();
        for (int i = 0; i < args.Length; i++)
        {
            Assert.IsTrue(CommandOptions.Handles(args[i]), args[i]);
            Assert.IsNull(options.Take(args, ref i));
        }

        return options;
    }

    private static StoreOptions Store(string directory)
    {
        StoreOptions options = new();
        string[] args = ["--store", directory];
        int index = 0;
        Assert.IsNull(options.Take(args, ref index));
        return options;
    }

    private static byte[] Utf8Bytes(string text)
    {
        return new UTF8Encoding(false).GetBytes(text);
    }

    private static byte[] Pptx(string text, bool table = false)
    {
        string tbl = table ? "<a:tbl/>" : string.Empty;
        string slide = $"""<p:sld xmlns:p="{PresentationNs}" xmlns:a="{DrawingNs}"><p:cSld><p:spTree><p:sp><p:txBody><a:bodyPr/><a:p><a:r><a:t>{text}</a:t></a:r></a:p>{tbl}</p:txBody></p:sp></p:spTree></p:cSld></p:sld>""";
        return new ZipBuilder()
            .Add("[Content_Types].xml", Utf8Bytes($"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="{PkgTypes}"><Default Extension="rels" ContentType="{RelationshipsContentType}"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/ppt/presentation.xml" ContentType="{PptxMain}"/><Override PartName="/ppt/slides/slide1.xml" ContentType="{SlideType}"/></Types>"""))
            .Add("_rels/.rels", Utf8Bytes($"""<Relationships xmlns="{PkgRels}"><Relationship Id="rId1" Type="{RelNs}/officeDocument" Target="ppt/presentation.xml"/></Relationships>"""))
            .Add("ppt/presentation.xml", Utf8Bytes($"""<p:presentation xmlns:p="{PresentationNs}" xmlns:r="{RelNs}"><p:sldIdLst><p:sldId id="256" r:id="rId1"/></p:sldIdLst></p:presentation>"""))
            .Add("ppt/_rels/presentation.xml.rels", Utf8Bytes($"""<Relationships xmlns="{PkgRels}"><Relationship Id="rId1" Type="{RelNs}/slide" Target="slides/slide1.xml"/></Relationships>"""))
            .Add("ppt/slides/slide1.xml", Utf8Bytes(slide))
            .Build();
    }

    private static byte[] Odp(string text)
    {
        return new ZipBuilder()
            .Add("mimetype", Utf8Bytes(OdfPresentation))
            .Add("META-INF/manifest.xml", Utf8Bytes($"""<manifest:manifest xmlns:manifest="{ManifestNs}" manifest:version="1.3"><manifest:file-entry manifest:full-path="/" manifest:media-type="{OdfPresentation}"/></manifest:manifest>"""))
            .Add("content.xml", Utf8Bytes($"""<office:document-content xmlns:office="{OfficeNs}" office:version="1.3"><office:body>{text}</office:body></office:document-content>"""))
            .Build();
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }
    }

    private sealed record Result(int ExitCode, string Output, string Error);

    /// <summary>A temporary repository: the committed manifest schema, an empty store location and a place for fixture files.</summary>
    private sealed class Repo : IDisposable
    {
        private readonly TestTempDirectory _directory = new();

        public Repo()
        {
            Directory.CreateDirectory(_directory.GetPath("corpus"));
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Corpus", "manifest.schema.json"), _directory.GetPath("corpus", "manifest.schema.json"));
        }

        public string Root => _directory.Path;

        public string StoreDirectory => _directory.GetPath("store");

        public string Incoming(string name, byte[] content)
        {
            return _directory.WriteAllBytes("incoming/" + name, content);
        }

        public void WriteText(string relativePath, string content)
        {
            _directory.WriteAllText(relativePath, content);
        }

        public string ManifestPath(string group)
        {
            return _directory.GetPath("corpus", "manifest", group + ".json");
        }

        public string ManifestText(string group)
        {
            return File.ReadAllText(ManifestPath(group));
        }

        public JsonDocument ManifestJson(string group)
        {
            return JsonDocument.Parse(File.ReadAllBytes(ManifestPath(group)));
        }

        public Result Run(params string[] args)
        {
            using var output = new StringWriter { NewLine = "\n" };
            using var error = new StringWriter { NewLine = "\n" };
            string[] all = ["--root", Root, .. args];
            int exitCode = Cli.Run(all, output, error, Root);
            return new Result(exitCode, output.ToString(), error.ToString());
        }

        public Result Add(string file, string group, string? name, params string[] extra)
        {
            List<string> args = ["--store", StoreDirectory, "add", file, "--group", group, "--license", "MIT", "--source", "team", "--added", Today];
            if (name is not null)
            {
                args.Add("--name");
                args.Add(name);
            }

            args.AddRange(extra);
            return Run([.. args]);
        }

        public void Dispose()
        {
            _directory.Dispose();
        }
    }
}
