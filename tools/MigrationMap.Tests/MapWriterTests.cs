using System.Text;
using System.Text.Json;

namespace PowerSharp.MigrationMap.Tests;

/// <summary>Tests of the deterministic writer and the schemas (T37.05.03, FR-CMP-029, TR-CMP-001).</summary>
[TestClass]
public sealed class MapWriterTests
{
    private static readonly string[] s_requiredEntryProperties =
        ["namespace", "type", "kind", "typeKind", "powerSharp", "status", "requirements", "chapter", "priority", "notes", "facade"];

    [TestMethod]
    public void Render_IsByteIdenticalAcrossRuns()
    {
        using var repo = TestRepository.Create();

        byte[] first = Render(repo);
        byte[] second = Render(repo);

        CollectionAssert.AreEqual(first, second);
    }

    [TestMethod]
    public void Render_IsByteIdenticalWhateverTheInputOrder()
    {
        using var repo = TestRepository.Create();
        var findings = new FindingBag();
        IReadOnlyList<CatalogType> catalog = CatalogReader.Read(repo.Options.CatalogPath, "api-surface.json", findings);
        IReadOnlyList<CoverageRow> rows = CoverageReader.ReadDirectory(repo.Options.SpecDirectory, repo.Root, findings);
        IReadOnlySet<string> none = new HashSet<string>(StringComparer.Ordinal);

        byte[] forward = MapWriter.Render(MapBuilder.Build(catalog, rows, none, "api-surface.json", findings));
        byte[] reversed = MapWriter.Render(MapBuilder.Build([.. catalog.Reverse()], [.. rows.Reverse()], none, "api-surface.json", findings));

        Assert.AreEqual(0, findings.Count);
        CollectionAssert.AreEqual(forward, reversed);
    }

    [TestMethod]
    public void Render_IsByteIdenticalAcrossGenerateRunsInDifferentFolders()
    {
        using var first = TestRepository.Create();
        using var second = TestRepository.Create();

        Assert.AreEqual(0, first.Run("generate").ExitCode);
        Assert.AreEqual(0, second.Run("generate").ExitCode);

        CollectionAssert.AreEqual(first.GeneratedFiles().ToArray(), second.GeneratedFiles().ToArray());
        foreach (string name in first.GeneratedFiles())
        {
            CollectionAssert.AreEqual(
                File.ReadAllBytes(Path.Combine(first.Options.OutputDirectory, name)),
                File.ReadAllBytes(Path.Combine(second.Options.OutputDirectory, name)),
                name);
        }
    }

    [TestMethod]
    public void Render_MatchesTheSnapshot()
    {
        using var repo = TestRepository.Create();

        string actual = Encoding.UTF8.GetString(Render(repo));

        Assert.AreEqual(Snapshot("api-map.json"), actual);
    }

    [TestMethod]
    public void Render_IsUtf8WithoutBomLfOnlyAndEndsWithOneNewline()
    {
        using var repo = TestRepository.Create();

        byte[] bytes = Render(repo);

        Assert.AreNotEqual((byte)0xEF, bytes[0], "no byte order mark");
        Assert.DoesNotContain((byte)'\r', bytes, "LF line endings only");
        Assert.AreEqual((byte)'\n', bytes[^1]);
        Assert.AreNotEqual((byte)'\n', bytes[^2]);
    }

    [TestMethod]
    public void Render_EntriesAreSortedByNamespaceThenTypeOrdinally()
    {
        using var repo = TestRepository.Create();
        using var document = JsonDocument.Parse(Render(repo));

        List<(string Namespace, string Type)> keys =
        [
            .. document.RootElement.GetProperty("entries").EnumerateArray()
                .Select(e => (e.GetProperty("namespace").GetString()!, e.GetProperty("type").GetString()!)),
        ];

        Assert.HasCount(11, keys);
        List<(string Namespace, string Type)> sorted =
        [
            .. keys.OrderBy(k => k.Namespace, StringComparer.Ordinal).ThenBy(k => k.Type, StringComparer.Ordinal),
        ];
        CollectionAssert.AreEqual(sorted, keys);
        Assert.AreEqual(("Aspose.Slides", "DomObject`1"), keys[0]);
    }

    [TestMethod]
    public void Render_EntriesHaveEveryPropertyInFixedOrder()
    {
        using var repo = TestRepository.Create();
        using var document = JsonDocument.Parse(Render(repo));

        foreach (JsonElement entry in document.RootElement.GetProperty("entries").EnumerateArray())
        {
            CollectionAssert.AreEqual(s_requiredEntryProperties, entry.EnumerateObject().Select(p => p.Name).ToArray());
        }

        CollectionAssert.AreEqual(new[] { "schemaVersion", "notice", "entries" }, document.RootElement.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.AreEqual("1.0", document.RootElement.GetProperty("schemaVersion").GetString());
        Assert.AreEqual(Notice.Text, document.RootElement.GetProperty("notice").GetString());
    }

    [TestMethod]
    public void Render_ValidatesAgainstTheSchema()
    {
        using var repo = TestRepository.Create();

        IReadOnlyList<string> errors = ValidateAgainst("api-map.schema.json", Encoding.UTF8.GetString(Render(repo)));

        Assert.IsEmpty(errors, string.Join('\n', errors));
    }

    [TestMethod]
    public void ApiMapSchema_RejectsEachKindOfViolation()
    {
        using var repo = TestRepository.Create();
        string json = Encoding.UTF8.GetString(Render(repo));

        AssertRejected(json.Replace("\"status\": \"mapped\"", "\"status\": \"done\"", StringComparison.Ordinal), "api-map.schema.json", "/entries/", "allowed values");
        AssertRejected(json.Replace("\"schemaVersion\": \"1.0\"", "\"schemaVersion\": \"2.0\"", StringComparison.Ordinal), "api-map.schema.json", "/schemaVersion", "constant");
        AssertRejected(json.Replace("\"facade\": false", "\"facade\": \"no\"", StringComparison.Ordinal), "api-map.schema.json", "/facade", "expected boolean");
        AssertRejected(json.Replace("\"FR-FIX-020\"", "\"FIX-20\"", StringComparison.Ordinal), "api-map.schema.json", "/requirements/0", "pattern");
        AssertRejected(json.Replace("\"priority\": \"P1\"", "\"priority\": \"P7\"", StringComparison.Ordinal), "api-map.schema.json", "/priority", "pattern");
        AssertRejected(json.Replace("\"chapter\": \"03\"", "\"chapter\": 3", StringComparison.Ordinal), "api-map.schema.json", "/chapter", "expected string");
        AssertRejected(json.Replace("\"kind\": \"type\"", "\"kind\": \"member\"", StringComparison.Ordinal), "api-map.schema.json", "/kind", "constant");
        AssertRejected(json.Replace("\"entries\": [", "\"extra\": 1, \"entries\": [", StringComparison.Ordinal), "api-map.schema.json", "'extra' is not allowed", string.Empty);
        AssertRejected(json.Replace("      \"namespace\": \"Aspose.Slides\",\n", string.Empty, StringComparison.Ordinal), "api-map.schema.json", "'namespace' is missing", string.Empty);
        AssertRejected("{ \"schemaVersion\": \"1.0\", \"entries\": [] }", "api-map.schema.json", "'notice' is missing", string.Empty);
    }

    [TestMethod]
    public void MemberMapSchema_AcceptsACuratedFileAndRejectsBadOnes()
    {
        const string Valid = """
            {
              "schemaVersion": "1.0",
              "notice": "Product names appear only to identify features. PowerSharp is not affiliated with Aspose.",
              "entries": [
                { "namespace": "Aspose.Slides", "type": "Presentation", "member": "Save", "memberKind": "method",
                  "signature": "Save(string, SaveFormat)", "target": "PowerSharp.Presentation.Save", "targetKind": "member" },
                { "namespace": "Aspose.Slides.Export", "type": "Export.PdfOptions", "member": ".ctor", "memberKind": "constructor",
                  "target": "recipes#pdf-export", "targetKind": "recipe", "link": "docs/migration/aspose-slides/recipes.md", "notes": "Options record" }
              ]
            }
            """;

        Assert.IsEmpty(ValidateAgainst("member-map.schema.json", Valid), string.Join('\n', ValidateAgainst("member-map.schema.json", Valid)));
        AssertRejected(Valid.Replace("\"memberKind\": \"method\"", "\"memberKind\": \"indexer\"", StringComparison.Ordinal), "member-map.schema.json", "allowed values", string.Empty);
        AssertRejected(Valid.Replace("\"targetKind\": \"member\"", "\"targetKind\": \"guess\"", StringComparison.Ordinal), "member-map.schema.json", "allowed values", string.Empty);
        AssertRejected(Valid.Replace("\"target\": \"PowerSharp.Presentation.Save\", ", string.Empty, StringComparison.Ordinal), "member-map.schema.json", "'target' is missing", string.Empty);
        AssertRejected(Valid.Replace("\"namespace\": \"Aspose.Slides.Export\"", "\"namespace\": \"System.IO\"", StringComparison.Ordinal), "member-map.schema.json", "pattern", string.Empty);
        AssertRejected(Valid.Replace("\"notes\": \"Options record\"", "\"remark\": \"x\"", StringComparison.Ordinal), "member-map.schema.json", "'remark' is not allowed", string.Empty);
    }

    [TestMethod]
    public void SchemaValidator_ChecksTheKeywordsTheSchemasUse()
    {
        const string Schema = """
            {
              "type": "object",
              "required": ["n", "list"],
              "properties": {
                "n": { "type": "integer", "minimum": 1, "maximum": 5 },
                "s": { "type": "string", "minLength": 2, "maxLength": 3, "pattern": "^[a-z]+$" },
                "list": { "type": "array", "minItems": 1, "maxItems": 2, "uniqueItems": true, "items": { "$ref": "#/$defs/word" } },
                "either": { "type": ["string", "null"] },
                "map": { "type": "object", "additionalProperties": { "type": "integer" } }
              },
              "$defs": { "word": { "enum": ["a", "b", "c"] } }
            }
            """;

        Assert.IsEmpty(Check(Schema, """{ "n": 3, "s": "abc", "list": ["a", "b"], "either": null, "map": { "x": 1 } }"""));
        Assert.HasCount(1, Check(Schema, """{ "n": 0, "list": ["a"] }"""));
        Assert.HasCount(1, Check(Schema, """{ "n": 6, "list": ["a"] }"""));
        Assert.HasCount(1, Check(Schema, """{ "n": 1.5, "list": ["a"] }"""));
        Assert.HasCount(1, Check(Schema, """{ "n": 1, "s": "a", "list": ["a"] }"""));
        Assert.HasCount(1, Check(Schema, """{ "n": 1, "s": "abcd", "list": ["a"] }"""));
        Assert.HasCount(1, Check(Schema, """{ "n": 1, "s": "AB", "list": ["a"] }"""));
        Assert.HasCount(1, Check(Schema, """{ "n": 1, "list": [] }"""));
        Assert.HasCount(1, Check(Schema, """{ "n": 1, "list": ["a", "b", "c"] }"""));
        Assert.HasCount(1, Check(Schema, """{ "n": 1, "list": ["a", "a"] }"""));
        Assert.HasCount(1, Check(Schema, """{ "n": 1, "list": ["z"] }"""));
        Assert.HasCount(1, Check(Schema, """{ "n": 1, "list": ["a"], "either": 3 }"""));
        Assert.HasCount(1, Check(Schema, """{ "n": 1, "list": ["a"], "map": { "x": "y" } }"""));
        Assert.HasCount(1, Check(Schema, """{ "n": 1 }"""));
        Assert.HasCount(1, Check(Schema, "[]"));
        Assert.AreEqual("/list/0: the value is not one of the allowed values", Check(Schema, """{ "n": 1, "list": ["z"] }""")[0]);
    }

    [TestMethod]
    public void SchemaValidator_UnsupportedKeywordOrReference_Throws()
    {
        Assert.Throws<NotSupportedException>(() => Check("""{ "oneOf": [ { "type": "string" } ] }""", "\"x\""));
        Assert.Throws<NotSupportedException>(() => Check("""{ "$ref": "https://example.com/other.json" }""", "1"));
        Assert.Throws<NotSupportedException>(() => Check("""{ "$ref": "#/$defs/missing" }""", "1"));
        Assert.Throws<NotSupportedException>(() => Check("""{ "type": "float" }""", "1"));
    }

    [TestMethod]
    public void Generate_OutputViolatingTheSchema_FailsWithMm031AndWritesNothing()
    {
        using var repo = TestRepository.Create();
        repo.Replace("schemas/compat/api-map.schema.json", "[\"mapped\", \"partial\", \"outOfScope\", \"notApplicable\"]", "[\"mapped\", \"outOfScope\", \"notApplicable\"]");

        CliResult result = repo.Run("generate");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        StringAssert.Contains(result.Error, "error MM031");
        StringAssert.Contains(result.Error, "the generated map violates its schema");
        Assert.IsEmpty(repo.GeneratedFiles());
    }

    [TestMethod]
    public void Generate_MissingOrUnsupportedSchema_FailsWithMm030()
    {
        using var repo = TestRepository.Create();
        File.Delete(repo.FullPath("schemas/compat/api-map.schema.json"));

        CliResult missing = repo.Run("generate");

        Assert.AreEqual(Cli.FindingsReported, missing.ExitCode);
        StringAssert.Contains(missing.Error, "schemas/compat/api-map.schema.json: error MM030");

        repo.WriteText("schemas/compat/api-map.schema.json", """{ "oneOf": [] }""");
        CliResult unsupported = repo.Run("generate");

        Assert.AreEqual(Cli.FindingsReported, unsupported.ExitCode);
        StringAssert.Contains(unsupported.Error, "error MM030");
        Assert.IsEmpty(repo.GeneratedFiles());
    }

    [TestMethod]
    public void RealSchemas_AreValidJsonAndUseOnlySupportedKeywords()
    {
        foreach (string name in new[] { "api-map.schema.json", "member-map.schema.json" })
        {
            string text = File.ReadAllText(Path.Combine(TestRepository.RealRoot(), "schemas", "compat", name));
            Assert.IsEmpty(ValidateAgainst(name, """{ "schemaVersion": "1.0", "notice": "n", "entries": [] }"""), name);
            using var schema = JsonDocument.Parse(text);
            Assert.AreEqual("https://json-schema.org/draft/2020-12/schema", schema.RootElement.GetProperty("$schema").GetString(), name);
        }
    }

    private static byte[] Render(TestRepository repo)
    {
        GenerationResult result = Generator.Generate(repo.Options);
        Assert.IsEmpty(result.Findings, string.Join('\n', result.Findings));
        return MapWriter.Render(result.Map!);
    }

    private static string Snapshot(string name)
    {
        return File.ReadAllText(TestRepository.FixturePath("Snapshots", name)).Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static IReadOnlyList<string> ValidateAgainst(string schemaName, string json)
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestRepository.RealRoot(), "schemas", "compat", schemaName)));
        using var instance = JsonDocument.Parse(json);
        return SchemaValidator.Validate(schema.RootElement, instance.RootElement);
    }

    private static void AssertRejected(string json, string schemaName, string expectedPart, string expectedPart2)
    {
        IReadOnlyList<string> errors = ValidateAgainst(schemaName, json);
        Assert.IsNotEmpty(errors, "the schema must reject: " + expectedPart);
        string all = string.Join('\n', errors);
        StringAssert.Contains(all, expectedPart);
        StringAssert.Contains(all, expectedPart2);
    }

    private static IReadOnlyList<string> Check(string schema, string instance)
    {
        using var schemaDocument = JsonDocument.Parse(schema);
        using var instanceDocument = JsonDocument.Parse(instance);
        return SchemaValidator.Validate(schemaDocument.RootElement, instanceDocument.RootElement);
    }
}
