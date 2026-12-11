using System.Text.Json;
using PowerSharp.CorpusTool;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of <c>powersharp-corpus validate</c> (T36.02.01, FR-TST-042, SR-TST-001, SR-TST-002). Each fixture under
/// Fixtures/Corpus/&lt;Case&gt; holds the corpus/manifest files of one case; the committed corpus/manifest.schema.json
/// is staged next to them, so the tests run against the real schema.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ManifestValidationTests
{
    private const string Team = "corpus/manifest/team-authored.json";

    [TestMethod]
    [Requirement("FR-TST-042")]
    [Requirement("SR-TST-001")]
    public void Validate_ValidFixture_IsClean()
    {
        using var corpus = StagedCorpus.Create("Valid");

        CorpusResult result = corpus.Validate();

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output);
        Assert.AreEqual("corpus validate: 2 manifests, 4 entries, 0 errors.", result.Output.TrimEnd());
    }

    [TestMethod]
    [Requirement("SR-TST-001")]
    public void Validate_UnsortedEntriesAndTags_ReportsEachOutOfOrderItem()
    {
        using var corpus = StagedCorpus.Create("Unsorted");

        CorpusResult result = corpus.Validate();

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        AssertLines(
            [
                $"{Team}(23): error MAN005: the entry 'team-authored/alpha' must come before 'team-authored/beta': entries are sorted by id in ordinal order (SR-TST-001)",
                $"{Team}(31): error MAN008: tags: 'format:pptx' must come before 'part:/ppt/presentation.xml': tags are in ordinal order",
                $"{Team}(49): error MAN008: manualTags: 'feature:table' must come before 'smoke': tags are in ordinal order",
                "corpus validate: 1 manifests, 3 entries, 3 errors.",
            ],
            result);
    }

    [TestMethod]
    [Requirement("SR-TST-002")]
    [Requirement("FR-TST-050")]
    public void Validate_DuplicateId_ReportsTheSecondDefinition()
    {
        using var corpus = StagedCorpus.Create("DuplicateId");

        CorpusResult result = corpus.Validate();

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        AssertLines(
            [
                $"{Team}(23): error MAN006: duplicate id 'team-authored/alpha' (first defined at {Team}(6)); an id is never reused (FR-TST-050)",
                "corpus validate: 1 manifests, 2 entries, 1 errors.",
            ],
            result);
    }

    [TestMethod]
    [Requirement("FR-TST-049")]
    public void Validate_DuplicateHashInOneFileAndAcrossFiles_ReportsBothRepeats()
    {
        using var corpus = StagedCorpus.Create("DuplicateHash");

        CorpusResult result = corpus.Validate();

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        AssertLines(
            [
                $"{Team}(24): error MAN007: the sha256 of 'team-authored/beta' is the same as the one of 'team-authored/alpha' ({Team}(7)); the same content cannot be in the corpus twice (FR-TST-049)",
                $"{Team}(41): error MAN007: the sha256 of 'team-authored/gamma' is the same as the one of 'malformed/broken' (corpus/manifest/malformed.json(7)); the same content cannot be in the corpus twice (FR-TST-049)",
                "corpus validate: 2 manifests, 4 entries, 2 errors.",
            ],
            result);
    }

    [TestMethod]
    [Requirement("SR-TST-002")]
    public void Validate_MissingRequiredFields_ReportsEachFieldAtItsObject()
    {
        using var corpus = StagedCorpus.Create("MissingField");

        CorpusResult result = corpus.Validate();

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        AssertLines(
            [
                $"{Team}(5): error MAN002: /entries/0: the required property 'license' is missing",
                $"{Team}(5): error MAN002: /entries/0: the required property 'privacyReview' is missing",
                $"{Team}(28): error MAN002: /entries/1/producer: the required property 'build' is missing",
                $"{Team}(31): error MAN002: /entries/1/expectations: the required property 'schemaValid' is missing",
                "corpus validate: 1 manifests, 2 entries, 4 errors.",
            ],
            result);
    }

    [TestMethod]
    [Requirement("SR-TST-002")]
    public void Validate_BadHashFormats_RejectsUpperCaseShortTrailingNewlineAndNonHex()
    {
        using var corpus = StagedCorpus.Create("BadHash");

        CorpusResult result = corpus.Validate();

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        string pattern = "does not match the pattern ^[0-9a-f]{64}$";
        Assert.Contains($"{Team}(7): error MAN002: /entries/0/sha256: the string 'AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAB' {pattern}", result.Output);
        Assert.Contains($"{Team}(24): error MAN002: /entries/1/sha256: the string '0123456789abcdef' {pattern}", result.Output);
        Assert.Contains($"{Team}(41): error MAN002: /entries/2/sha256: the string '0000000000000000000000000000000000000000000000000000000000000003\\n' {pattern}", result.Output);
        Assert.Contains($"{Team}(58): error MAN002: /entries/3/sha256: the string 'g000000000000000000000000000000000000000000000000000000000000004' {pattern}", result.Output);
        Assert.AreEqual("corpus validate: 1 manifests, 4 entries, 4 errors.", result.Lines[^1]);
    }

    [TestMethod]
    [Requirement("SR-TST-002")]
    [Requirement("FR-TST-050")]
    [Requirement("FR-TST-070")]
    public void Validate_BadFieldValues_ReportsEachRuleOfTheSchema()
    {
        using var corpus = StagedCorpus.Create("BadValues");

        CorpusResult result = corpus.Validate();

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        Assert.Contains($"{Team}(6): error MAN002: /entries/0/id: the string 'Team-Authored/id' does not match the pattern", result.Output);
        Assert.Contains($"{Team}(6): error MAN004: the id 'Team-Authored/id' must start with the group 'team-authored/'", result.Output);
        Assert.Contains($"{Team}(25): error MAN002: /entries/1/size: the number -1 is less than 0", result.Output);
        Assert.Contains($"{Team}(43): error MAN002: /entries/2/format: the string 'PPTX' does not match the pattern", result.Output);
        Assert.Contains($"{Team}(61): error MAN002: /entries/3/source: the string 'ftp://example.org/x.pptx' does not match the pattern", result.Output);
        Assert.Contains($"{Team}(79): error MAN002: /entries/4/license: the string 'LicenseRef-corporate-7' does not match the pattern", result.Output);
        Assert.Contains($"{Team}(104): error MAN002: /entries/5/added: '2026-13-45' is not a calendar date (yyyy-MM-dd)", result.Output);
        Assert.Contains($"{Team}(122): error MAN002: /entries/6/status: the value is not one of \"active\", \"retired\"", result.Output);
        Assert.Contains($"{Team}(137): error MAN002: /entries/7/privacyReview: the value matches none of the 2 alternatives", result.Output);
        Assert.Contains($"{Team}(141): error MAN002: /entries/8: the required property 'notes' is missing (a retired entry records its reason in notes (FR-TST-050))", result.Output);
        Assert.Contains($"{Team}(174): error MAN002: /entries/9/colour: the property 'colour' is not allowed", result.Output);
        Assert.Contains($"{Team}(185): error MAN002: /entries/10/tags/1: item 1 repeats item 0", result.Output);
        Assert.Contains($"{Team}(185): error MAN002: /entries/10/tags/2: the string 'has space' does not match the pattern", result.Output);
        Assert.AreEqual("corpus validate: 1 manifests, 11 entries, 13 errors.", result.Lines[^1]);
    }

    [TestMethod]
    [Requirement("SR-TST-001")]
    public void Validate_GroupDifferentFromFileName_ReportsGroupAndIdPrefix()
    {
        using var corpus = StagedCorpus.Create("GroupMismatch");

        CorpusResult result = corpus.Validate();

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        AssertLines(
            [
                $"{Team}(3): error MAN003: the group 'other' must equal the file name 'team-authored' (SR-TST-001)",
                $"{Team}(6): error MAN004: the id 'malformed/stray' must start with the group 'other/' (SR-TST-002)",
                "corpus validate: 1 manifests, 2 entries, 2 errors.",
            ],
            result);
    }

    [TestMethod]
    [Requirement("SR-TST-001")]
    public void Validate_MalformedJson_ReportsTheLineOfTheProblem()
    {
        using var corpus = StagedCorpus.Create("MalformedJson");

        CorpusResult result = corpus.Validate();

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        Assert.StartsWith($"{Team}(5): error MAN001: the JSON is not valid: ", result.Lines[0]);
        Assert.AreEqual("corpus validate: 1 manifests, 0 entries, 1 errors.", result.Lines[^1]);
    }

    [TestMethod]
    [Requirement("SR-TST-001")]
    public void Validate_DuplicatePropertyNames_IsMalformedJson()
    {
        using var corpus = StagedCorpus.Create("Valid");
        corpus.Write("corpus/manifest/team-authored.json", "{\n  \"group\": \"team-authored\",\n  \"group\": \"team-authored\",\n  \"entries\": []\n}\n");

        CorpusResult result = corpus.Validate();

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        Assert.Contains("team-authored.json", result.Lines[0]);
        Assert.Contains("error MAN001", result.Lines[0]);
    }

    [TestMethod]
    [Requirement("SR-TST-001")]
    public void Validate_ByteOrderMark_IsAccepted()
    {
        using var corpus = StagedCorpus.Create("Valid");
        string path = Path.Combine(corpus.Root, "corpus", "manifest", "malformed.json");
        byte[] content = File.ReadAllBytes(path);
        File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, .. content]);

        CorpusResult result = corpus.Validate();

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output);
    }

    [TestMethod]
    [Requirement("SR-TST-001")]
    public void Validate_NoManifests_IsClean()
    {
        using var corpus = StagedCorpus.Create(null);

        CorpusResult result = corpus.Validate();

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output);
        Assert.AreEqual("corpus validate: 0 manifests, 0 entries, 0 errors.", result.Output.TrimEnd());
    }

    [TestMethod]
    [Requirement("SR-TST-001")]
    public void Validate_SchemaMissing_ReportsMan009()
    {
        using var corpus = StagedCorpus.Create("Valid");
        File.Delete(Path.Combine(corpus.Root, "corpus", "manifest.schema.json"));

        CorpusResult result = corpus.Validate();

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        Assert.Contains("corpus/manifest.schema.json: error MAN009: the manifest schema cannot be used: ", result.Lines[0]);
    }

    [TestMethod]
    [Requirement("SR-TST-001")]
    public void Validate_SchemaWithUnsupportedKeyword_ReportsMan009InsteadOfSkippingTheRule()
    {
        using var corpus = StagedCorpus.Create("Valid");
        corpus.Write("corpus/manifest.schema.json", "{ \"type\": \"object\", \"propertyNames\": { \"pattern\": \"^x\" } }\n");

        CorpusResult result = corpus.Validate();

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        Assert.Contains("MAN009: the manifest schema cannot be used: the schema keyword 'propertyNames' is not supported by the validator", result.Output);
    }

    [TestMethod]
    [Requirement("NFR-TST-007")]
    public void Validate_RunTwice_GivesIdenticalOutput()
    {
        using var corpus = StagedCorpus.Create("BadValues");

        string first = corpus.Validate().Output;
        string second = corpus.Validate().Output;

        Assert.AreEqual(first, second);
    }

    [TestMethod]
    [Requirement("SR-TST-002")]
    public void Schema_DefinesEveryFieldOfSrTst002()
    {
        using var corpus = StagedCorpus.Create(null);
        using var schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(corpus.Root, "corpus", "manifest.schema.json")));
        JsonElement entry = schema.RootElement.GetProperty("$defs").GetProperty("entry");
        string[] required =
        [
            "id", "sha256", "size", "format", "source", "license", "attribution", "producer",
            "tags", "manualTags", "expectations", "redistributable", "privacyReview", "added", "status",
        ];

        Assert.AreEqual("https://json-schema.org/draft/2020-12/schema", schema.RootElement.GetProperty("$schema").GetString());
        CollectionAssert.AreEquivalent(required, entry.GetProperty("required").EnumerateArray().Select(e => e.GetString()).ToArray());
        JsonElement properties = entry.GetProperty("properties");
        foreach (string name in required)
        {
            Assert.IsTrue(properties.TryGetProperty(name, out _), $"the schema defines '{name}'");
        }

        Assert.IsTrue(properties.TryGetProperty("notes", out _), "notes is optional but defined");
        Assert.AreEqual(JsonValueKind.False, entry.GetProperty("additionalProperties").ValueKind);
        JsonElement expectations = properties.GetProperty("expectations").GetProperty("properties");
        Assert.IsTrue(expectations.TryGetProperty("opensWithoutRepair", out _));
        Assert.IsTrue(expectations.TryGetProperty("schemaValid", out _));
        Assert.IsTrue(expectations.TryGetProperty("knownIssues", out _));
        JsonElement producer = properties.GetProperty("producer").GetProperty("properties");
        Assert.IsTrue(producer.TryGetProperty("application", out _));
        Assert.IsTrue(producer.TryGetProperty("version", out _));
        Assert.IsTrue(producer.TryGetProperty("build", out _));
    }

    [TestMethod]
    [Requirement("SR-TST-002")]
    [DataRow("MIT")]
    [DataRow("CC0-1.0")]
    [DataRow("Apache-2.0 OR MIT")]
    [DataRow("GPL-2.0-or-later WITH Classpath-exception-2.0")]
    [DataRow("(MIT OR Apache-2.0) AND CC0-1.0")]
    [DataRow("LicenseRef-permission-7")]
    public void Validate_LicenseExpressionsWithValidSyntax_AreAccepted(string license)
    {
        using var corpus = StagedCorpus.Create("Valid");
        string path = Path.Combine(corpus.Root, "corpus", "manifest", "team-authored.json");
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"license\": \"MIT\"", $"\"license\": \"{license}\"", StringComparison.Ordinal));

        CorpusResult result = corpus.Validate();

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output);
    }

    [TestMethod]
    [Requirement("SR-TST-002")]
    [DataRow("")]
    [DataRow("LicenseRef-other")]
    [DataRow("LicenseRef-permission-x")]
    [DataRow("MIT; DROP")]
    public void Validate_LicenseExpressionsWithInvalidSyntax_AreRejected(string license)
    {
        using var corpus = StagedCorpus.Create("Valid");
        string path = Path.Combine(corpus.Root, "corpus", "manifest", "team-authored.json");
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"license\": \"MIT\"", $"\"license\": \"{license}\"", StringComparison.Ordinal));

        CorpusResult result = corpus.Validate();

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
        Assert.Contains("/license: ", result.Output);
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public void Run_UnknownCommand_IsAUsageError()
    {
        using var corpus = StagedCorpus.Create(null);
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        int exitCode = Cli.Run(["--root", corpus.Root, "frobnicate"], output, error, corpus.Root);

        Assert.AreEqual(Cli.UsageError, exitCode);
        Assert.Contains("unknown command or arguments: 'frobnicate'", error.ToString());
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public void Run_RootWithoutCorpusDirectory_IsAUsageError()
    {
        using var empty = new TestTempDirectory();
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        int exitCode = Cli.Run(["--root", empty.Path, "validate"], output, error, empty.Path);

        Assert.AreEqual(Cli.UsageError, exitCode);
        Assert.Contains("no corpus directory", error.ToString());
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public void Run_Help_ListsValidate()
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        int exitCode = Cli.Run(["help"], output, error, Environment.CurrentDirectory);

        Assert.AreEqual(Cli.Success, exitCode);
        Assert.Contains("validate", output.ToString());
    }

    [TestMethod]
    public void JsonLineIndex_Pointers_MapToTheLineOfTheValue()
    {
        const string Text = "{\n  \"a/b\": [\n    1,\n    { \"c~d\": true }\n  ],\n  \"e\": \"x\"\n}\n";
        var index = JsonLineIndex.Build(System.Text.Encoding.UTF8.GetBytes(Text));

        Assert.AreEqual(1, index.LineOf(string.Empty));
        Assert.AreEqual(2, index.LineOf("/a~1b"));
        Assert.AreEqual(3, index.LineOf("/a~1b/0"));
        Assert.AreEqual(4, index.LineOf("/a~1b/1/c~0d"));
        Assert.AreEqual(6, index.LineOf("/e"));
        Assert.AreEqual(2, index.LineOf("/a~1b/7"), "a missing child maps to its parent");
        Assert.AreEqual(1, index.LineOf("/missing"), "a missing top-level value maps to the root");
    }

    private static void AssertLines(string[] expected, CorpusResult actual)
    {
        CollectionAssert.AreEqual(expected, actual.Lines, actual.Output);
    }

    private sealed record CorpusResult(int ExitCode, string Output, string Error)
    {
        public string[] Lines => Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>A temporary repository: the committed schema plus the manifests of one fixture case.</summary>
    private sealed class StagedCorpus : IDisposable
    {
        private readonly TestTempDirectory _directory;

        private StagedCorpus(TestTempDirectory directory)
        {
            _directory = directory;
        }

        public string Root => _directory.Path;

        public static StagedCorpus Create(string? fixtureCase)
        {
            string fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Corpus");
            var directory = new TestTempDirectory();
            Directory.CreateDirectory(directory.GetPath("corpus"));
            File.Copy(Path.Combine(fixtures, "manifest.schema.json"), directory.GetPath("corpus", "manifest.schema.json"));
            if (fixtureCase is not null)
            {
                string source = Path.Combine(fixtures, fixtureCase, "corpus", "manifest");
                Directory.CreateDirectory(directory.GetPath("corpus", "manifest"));
                foreach (string file in Directory.GetFiles(source))
                {
                    File.Copy(file, directory.GetPath("corpus", "manifest", Path.GetFileName(file)));
                }
            }

            return new StagedCorpus(directory);
        }

        public void Write(string relativePath, string content)
        {
            _directory.WriteAllText(relativePath, content);
        }

        public CorpusResult Validate()
        {
            using var output = new StringWriter { NewLine = "\n" };
            using var error = new StringWriter { NewLine = "\n" };
            int exitCode = Cli.Run(["--root", Root, "validate"], output, error, Root);
            return new CorpusResult(exitCode, output.ToString(), error.ToString());
        }

        public void Dispose()
        {
            _directory.Dispose();
        }
    }
}
