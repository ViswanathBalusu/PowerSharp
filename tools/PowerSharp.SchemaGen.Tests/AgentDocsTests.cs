using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.SchemaGen.Tests;

/// <summary>
/// The agent documents that <c>PowerSharp.SchemaGen</c> writes next to the schemas (T38.10.04, T38.10.06, FR-AIX-090, FR-AIX-092):
/// <c>docs/llms.txt</c>, <c>docs/llms-full.txt</c> and <c>docs/agents/schemas/README.md</c>. Both the content of the files and their
/// drift check (<c>generate --check</c>) are tested, and so is every link of the checked-in documents.
/// </summary>
[TestClass]
public sealed partial class AgentDocsTests
{
    private const string IdBase = "https://schemas.powersharp.dev/agent/";

    private const string DeckViewId = IdBase + "deck-view/1.0/deck-view.schema.json";

    private const string SetTextId = IdBase + "operations/setText/1.1/setText.schema.json";

    private const string PresentationTextId = IdBase + "presentation-text/2.0/presentation-text.schema.json";

    [GeneratedRegex(@"\]\((?<target>[^)\s]+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex MarkdownLink();

    // ------------------------------------------------------------------ the public API

    [TestMethod]
    public void ReadPublicApi_GroupsTypesByNamespaceAndShortensMembers()
    {
        using var root = new TempDirectory();
        Write(
            root.Path,
            "src/Core/PublicAPI.Shipped.txt",
            "#nullable enable\n"
            + "PowerSharp.AgentInterface.Thing\n"
            + "PowerSharp.AgentInterface.Thing.Name.get -> string!\n"
            + "PowerSharp.AgentInterface.Thing.Name.init -> void\n"
            + "PowerSharp.AgentInterface.Thing.Thing(string! name) -> void\n"
            + "static PowerSharp.AgentInterface.Thing.Parse(string! text) -> PowerSharp.AgentInterface.Thing!\n"
            + "PowerSharp.AgentInterface.Thing.Equals(PowerSharp.AgentInterface.Thing? other) -> bool\n"
            + "override PowerSharp.AgentInterface.Thing.GetHashCode() -> int\n"
            + "PowerSharp.AgentInterface.Thing.Deconstruct(out string! name) -> void\n"
            + "PowerSharp.AgentInterface.Thing.<Clone>$() -> PowerSharp.AgentInterface.Thing!\n"
            + "static PowerSharp.AgentInterface.Thing.operator ==(PowerSharp.AgentInterface.Thing? left, PowerSharp.AgentInterface.Thing? right) -> bool\n"
            + "static PowerSharp.AgentInterface.Thing.operator !=(PowerSharp.AgentInterface.Thing? left, PowerSharp.AgentInterface.Thing? right) -> bool\n"
            + "PowerSharp.AgentInterface.Thing.Inner\n"
            + "PowerSharp.AgentInterface.Thing.Inner.Value.get -> int\n"
            + "PowerSharp.AgentInterface.Kind\n"
            + "PowerSharp.AgentInterface.Kind.A = 0 -> PowerSharp.AgentInterface.Kind\n"
            + "PowerSharp.AgentInterface.Old\n"
            + "PowerSharp.AgentInterface.Old.Gone() -> void\n"
            + "PowerSharp.Other.Hidden\n"
            + "PowerSharp.Other.Hidden.Run() -> void\n");
        Write(
            root.Path,
            "src/Core/PublicAPI.Unshipped.txt",
            "*REMOVED*PowerSharp.AgentInterface.Old.Gone() -> void\n"
            + "PowerSharp.AgentInterface.Views.View\n"
            + "PowerSharp.AgentInterface.Views.View.Items.get -> System.Collections.Generic.IReadOnlyList<PowerSharp.AgentInterface.Thing!>!\n"
            + "PowerSharp.AgentInterface.Thing.Size.get -> int\n"
            + "PowerSharp.AgentInterface.Thing.Size.set -> void\n");
        Write(
            root.Path,
            "src/Rendering/PublicAPI.Unshipped.txt",
            "PowerSharp.Rendering.Vision.Marks\n"
            + "PowerSharp.Rendering.Vision.Marks.Count.get -> int\n"
            + "PowerSharp.Export.Svg.SvgExportException.SvgExportException(PowerSharp.AgentInterface.ElementRef? reference = null) -> void\n");

        IReadOnlyList<ApiNamespace> api = AgentDocsLoader.ReadPublicApi(root.Path, AgentDocsLoader.ApiNamespaces);

        string actual = string.Join(
            '\n',
            api.Select(static ns => ns.Name + ": " + string.Join(" | ", ns.Types.Select(static type => type.Name + " [" + string.Join("; ", type.Members) + "]"))));
        Assert.AreEqual(
            "PowerSharp.AgentInterface: Kind [A = 0 -> Kind] | Old [] | Thing [Name { get; init; } -> string; Size { get; set; } -> int; Thing(string name) -> void; static Parse(string text) -> Thing] | Thing.Inner [Value { get; } -> int]\n"
            + "PowerSharp.AgentInterface.Views: View [Items { get; } -> System.Collections.Generic.IReadOnlyList<PowerSharp.AgentInterface.Thing>]\n"
            + "PowerSharp.Rendering.Vision: Marks [Count { get; } -> int]",
            actual);
    }

    [TestMethod]
    public void ReadPublicApi_WithoutASourceFolderOrAMatchingType_IsEmpty()
    {
        using var root = new TempDirectory();
        Assert.IsEmpty(AgentDocsLoader.ReadPublicApi(root.Path, AgentDocsLoader.ApiNamespaces));

        Write(root.Path, "src/Core/PublicAPI.Unshipped.txt", "PowerSharp.Formats.Pptx.PptxReader\n");
        Assert.IsEmpty(AgentDocsLoader.ReadPublicApi(root.Path, AgentDocsLoader.ApiNamespaces));
    }

    // ------------------------------------------------------------------ the code catalog

    [TestMethod]
    public void ReadCodeCatalog_KeepsOperationErrorsAndLintRules_InOrdinalOrder_OnOneLine()
    {
        using var root = new TempDirectory();
        string file = Write(
            root.Path,
            "codes.json",
            """
            {"codes":[
              {"code":"PSL3802","name":"Overflow","kind":"lintRule","severity":"warning","message":"Text   overflows.","remediation":"Shrink\nthe text.\n\nOr split.","status":"active"},
              {"code":"PSA3801","name":"Stale","kind":"operationError","severity":null,"message":"Stale.","remediation":"","status":"active"},
              {"code":"PS0101","name":"Concurrent","kind":"diagnostic","severity":"error","message":"m","remediation":"r","status":"active"},
              {"code":"PSA3999","name":"Old","kind":"operationError","severity":null,"message":"Old.","remediation":"Never.","status":"retired"}
            ]}
            """);

        IReadOnlyList<CatalogCode> codes = AgentDocsLoader.ReadCodeCatalog(file);

        CollectionAssert.AreEqual(
            new[]
            {
                new CatalogCode("PSA3801", "Stale", IsLintRule: false, null, "Stale.", string.Empty, IsRetired: false),
                new CatalogCode("PSA3999", "Old", IsLintRule: false, null, "Old.", "Never.", IsRetired: true),
                new CatalogCode("PSL3802", "Overflow", IsLintRule: true, "warning", "Text overflows.", "Shrink the text. Or split.", IsRetired: false),
            },
            codes.ToArray());
    }

    [TestMethod]
    public void ReadCodeCatalog_AMissingOrDamagedCatalog_IsAGeneratorError()
    {
        using var root = new TempDirectory();

        SchemaGenException missing = Assert.Throws<SchemaGenException>(() => AgentDocsLoader.ReadCodeCatalog(Path.Combine(root.Path, "none.json")));
        SchemaGenException damaged = Assert.Throws<SchemaGenException>(() => AgentDocsLoader.ReadCodeCatalog(Write(root.Path, "bad.json", "{\"codes\":[{\"code\":\"PSA1\"}]}")));
        SchemaGenException notJson = Assert.Throws<SchemaGenException>(() => AgentDocsLoader.ReadCodeCatalog(Write(root.Path, "text.json", "codes")));

        Assert.Contains("does not exist", missing.Message);
        Assert.Contains("cannot be read", damaged.Message);
        Assert.Contains("cannot be read", notJson.Message);
    }

    [TestMethod]
    public void TheCodeCatalogOfThisRepository_HasOperationErrorsAndLintRules()
    {
        IReadOnlyList<CatalogCode> codes = AgentDocsLoader.ReadCodeCatalog(Path.Combine(RepositoryRoot(), "src", "PowerSharp", "Agent", "Catalog", "codes.json"));

        Assert.IsTrue(codes.Any(static code => code.Code == "PSA3801" && !code.IsLintRule));
        Assert.IsTrue(codes.Any(static code => code.IsLintRule && code.Code.StartsWith("PSL", StringComparison.Ordinal)));
        Assert.IsTrue(codes.All(static code => code.Code.StartsWith(code.IsLintRule ? "PSL" : "PSA", StringComparison.Ordinal)));
    }

    // ------------------------------------------------------------------ llms.txt and llms-full.txt

    [TestMethod]
    public void WriteSummary_ListsSchemasOperationsAndTheApi()
    {
        string text = LlmsTxtWriter.WriteSummary(SampleContent());

        Assert.StartsWith("# PowerSharp\n\n> PowerSharp is an MIT-licensed .NET library", text, StringComparison.Ordinal);
        Assert.AreEqual(
            """
            ## Documentation

            - [AI agent interface (spec 38)](spec/38-ai-agent-interface.md): the element refs, views, operations, lint rules, rendering for vision, builder and chunker.
            - [Schema versioning](agents/schema-versioning.md): how schema versions change and how CI checks it.
            - [Published schemas](agents/schemas/README.md): every schema with its versioned address.
            - [Document model operations](agents/document-model-operations.md): every operation on the deck, slides, sections, layouts, comments and links with a request and its result.
            - [Shape operations](agents/operations/shapes.md): every shape operation with an example, its value types, error codes and lint rules.
            - [Formatting operations](agents/operations/formatting.md): every formatting operation with an example, its value types, error codes and lint rules.
            - [Table operations](agents/operations/tables.md): every table operation with an example, its value types, error codes and lint rules.
            - [Animation and transition operations](agents/operations/animation.md): every animation and transition operation with an example, the requests that are refused, the error codes and the lint rules.
            - [Media and object operations](agents/operations/media-and-objects.md): every media, OLE, control, zoom, ink and 3D operation with an example, the error codes and the lint rules.
            - [Rendering operations and measured fields](agents/operations/rendering.md): setBlackWhiteMode, setBackgroundGraphicsVisible, the measured fields of the view and the lint rules about what is drawn.
            - [PowerPoint 97-2003 formats](ai/formats-ppt.md): previewConversion, pptSaveOptions and the PPT lint rules, with examples.
            - [OpenDocument formats](ai/formats-odf.md): previewConversion, odpSaveOptions and the loss codes, with examples.
            - [Export requests](ai/export-requests.md): the request of export_presentation, the PDF parameters, the error codes and the preflight rules.
            - [Security operations](ai/security-operations.md): protection, signatures, labels and hidden data, secret references and approvals, with examples.
            - [Diagnostic code catalog](reference/codes.md): every PS, PSA and PSL code.
            - [Resource limits](reference/limits.md): every limit of `ResourceLimits`.

            ## Schemas

            - [deck-operation 1.0](https://schemas.powersharp.dev/agent/deck-operation/1.0/deck-operation.schema.json): One operation of a batch.
            - [deck-view 1.0](https://schemas.powersharp.dev/agent/deck-view/1.0/deck-view.schema.json): The deck.
            - [operations/setText 1.1](https://schemas.powersharp.dev/agent/operations/setText/1.1/setText.schema.json): The Text operation setText: idempotent.
            - [presentation-text 2.0](https://schemas.powersharp.dev/agent/presentation-text/2.0/presentation-text.schema.json): Text of a deck.

            ## Operations

            The operation named by the `op` member; its schema is the document `operations/{op}`, and `deck-operation` combines them all.

            - [setText](https://schemas.powersharp.dev/agent/operations/setText/1.1/setText.schema.json): The Text operation setText: idempotent.

            ## Public API

            ### PowerSharp.AgentInterface

            ElementRef, RefStep

            ## Optional

            - [llms-full.txt](llms-full.txt): the schema documents, every member of the public API listed above, and the 3 operation errors and lint rules with their messages and remediation text.

            """,
            text[text.IndexOf("## Documentation", StringComparison.Ordinal)..]);
    }

    [TestMethod]
    public void WriteSummary_WithoutOperationsOrApi_SaysSo()
    {
        var content = new AgentDocsContent([], [], []);

        string text = LlmsTxtWriter.WriteSummary(content);

        Assert.Contains("## Operations\n\nNo operation is registered in this build.\n", text);
        Assert.Contains("## Public API\n\nNo type of the agent interface is public in this build.\n", text);
        Assert.EndsWith("and the 0 operation errors and lint rules with their messages and remediation text.\n", text, StringComparison.Ordinal);
    }

    [TestMethod]
    public void WriteFull_AddsSchemasMembersAndCodes()
    {
        string text = LlmsTxtWriter.WriteFull(SampleContent());

        Assert.StartsWith("# PowerSharp (full text)\n\n> PowerSharp is an MIT-licensed .NET library", text, StringComparison.Ordinal);
        string body = text[text.IndexOf("## Schemas", StringComparison.Ordinal)..];
        Assert.AreEqual(
            $$"""
            ## Schemas

            Every schema is JSON Schema 2020-12 and self-contained. A document is written below as one line of JSON.

            ### deck-operation 1.0

            `https://schemas.powersharp.dev/agent/deck-operation/1.0/deck-operation.schema.json`

            One operation of a batch.

            It combines the operation documents below: one of them, chosen by the `op` member.

            ### deck-view 1.0

            `{{DeckViewId}}`

            The deck. Second sentence.

            ```json
            {"$id":"{{DeckViewId}}","title":"DeckView","description":"The deck. Second sentence.","type":"object"}
            ```

            ### operations/setText 1.1

            `{{SetTextId}}`

            The Text operation setText: idempotent.

            ```json
            {"$id":"{{SetTextId}}","title":"setText","description":"The Text operation setText: idempotent.","type":"object"}
            ```

            ### presentation-text 2.0

            `{{PresentationTextId}}`

            Text of a deck.

            ```json
            {"$id":"{{PresentationTextId}}","title":"PresentationText","description":"Text of a deck.","type":"object"}
            ```

            ## Operations

            The operation named by the `op` member; its schema is the document `operations/{op}`, and `deck-operation` combines them all.

            - [setText]({{SetTextId}}): The Text operation setText: idempotent.

            ## Public API

            Members are listed under their type. The namespace of the heading and the name of the type are left out of a member; `static`, `override` and `const` mark what they say, and a property is written as `Name { get; init; } -> Type`. `Equals`, `GetHashCode`, `Deconstruct`, the equality operators and the clone method that every record has are omitted.

            ### PowerSharp.AgentInterface

            #### ElementRef

            ```text
            Parent { get; } -> ElementRef?
            static Parse(string text) -> ElementRef
            ```

            #### RefStep

            ## Operation errors (PSA)

            An operation error comes back in the result of an apply with its code, a JSON Pointer to the place, what was expected and found, and a hint (spec 38 section 6.3).

            - `PSA3801` Stale: The deck version differs from IfMatchVersion.
              Remediation: Describe the deck again and retry with its version.
            - `PSA3999` Old: Old. Retired: never raised, never reused.
              Remediation: none written yet.

            ## Lint rules (PSL)

            A lint finding carries the rule code, its severity, the ref, measured values and, for some rules, operations that fix it (spec 38 section 7).

            - `PSL3802` Overflow (warning): Text overflows its box.
              Remediation: Shrink the text or split the slide.

            """,
            body);
    }

    [TestMethod]
    public void WriteFull_WithoutCodes_SaysSo()
    {
        string text = LlmsTxtWriter.WriteFull(new AgentDocsContent([], [], []));

        Assert.Contains("## Operation errors (PSA)", text);
        Assert.Contains("No code is registered in this build.\n\n## Lint rules (PSL)", text);
        Assert.EndsWith("No code is registered in this build.\n", text, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Writers_AreDeterministic_UseLfAndEndWithOneLineEnd()
    {
        AgentDocsContent content = SampleContent();

        foreach (string text in new[] { LlmsTxtWriter.WriteSummary(content), LlmsTxtWriter.WriteFull(content), PublishedSchemasWriter.Write(content) })
        {
            Assert.DoesNotContain("\r", text);
            Assert.EndsWith("\n", text, StringComparison.Ordinal);
            Assert.IsFalse(text.EndsWith("\n\n", StringComparison.Ordinal));
        }

        Assert.AreEqual(LlmsTxtWriter.WriteFull(content), LlmsTxtWriter.WriteFull(SampleContent()));
        Assert.AreEqual(LlmsTxtWriter.WriteSummary(content), LlmsTxtWriter.WriteSummary(SampleContent()));
    }

    // ------------------------------------------------------------------ the published schemas page

    [TestMethod]
    public void PublishedSchemas_ListsEverySchemaWithItsVersionedAddress()
    {
        string text = PublishedSchemasWriter.Write(SampleContent());

        Assert.StartsWith("<!-- Generated by tools/PowerSharp.SchemaGen", text, StringComparison.Ordinal);
        Assert.Contains(
            "| Document | Version | Source | Address |\n|---|---|---|---|\n"
            + "| `deck-operation` | 1.0 | generated | `" + IdBase + "deck-operation/1.0/deck-operation.schema.json` |\n"
            + "| `deck-view` | 1.0 | generated | `" + DeckViewId + "` |\n"
            + "| `operations/setText` | 1.1 | generated | `" + SetTextId + "` |\n"
            + "| `presentation-text` | 2.0 | written by hand | `" + PresentationTextId + "` |\n",
            text);
        Assert.Contains("- `deck-view`: The deck. Second sentence.\n", text);
        Assert.Contains("[Schema versioning](../schema-versioning.md)", text);
        Assert.DoesNotContain("## Command line", text);
    }

    [TestMethod]
    public void PublishedSchemas_ListsTheSchemasOfTheCommandLine()
    {
        using var directory = new TempDirectory();
        const string Id = "https://schemas.powersharp.dev/cli/findings/1.0/findings.schema.json";
        File.WriteAllText(Path.Combine(directory.Path, "findings.schema.json"), "{\"$id\":\"" + Id + "\",\"title\":\"Findings\",\"description\":\"What validate | lint write.\"}\n");

        string text = PublishedSchemasWriter.Write(SampleContent() with { CliSchemas = AgentDocsLoader.ReadCliSchemas(directory.Path) });

        Assert.EndsWith("| `findings` | 1.0 | `" + Id + "` | What validate \\| lint write. |\n", text);
        Assert.IsEmpty(AgentDocsLoader.ReadCliSchemas(Path.Combine(directory.Path, "missing")));
    }

    // ------------------------------------------------------------------ the references of the agent skill

    [TestMethod]
    public void SkillOperations_ListEveryMemberWithItsType()
    {
        const string Schema = """
            {
              "$id": "https://schemas.powersharp.dev/agent/operations/paint/1.2/paint.schema.json", "title": "paint", "description": "The Shapes operation paint: idempotent.", "type": "object",
              "required": ["op", "target"],
              "properties": {
                "op": { "type": "string", "const": "paint" }, "color": { "$ref": "#/$defs/colorValue" }, "mode": { "enum": ["fill", "line", null] }, "target": { "type": "string" },
                "points": { "type": ["array", "null"], "items": { "type": "number" } }, "size": { "anyOf": [{ "type": "integer" }, { "type": "string" }, { "type": "null" }] }, "id": { "type": "string" }
              },
              "examples": [{ "op": "paint", "target": "slide:256/shape:2" }]
            }
            """;
        var content = new AgentDocsContent([SchemaEntry.FromText("operations/paint.schema.json", Schema, handWritten: false)], [], []);

        string text = SkillReferencesWriter.WriteOperations(content);

        Assert.EndsWith(
            "\n## Shapes\n\n### paint\n\n`target`* string, `color` colorValue, `mode` (fill | line), `points` list of number, `size` integer or string.\n"
            + "\n```json\n{\"op\":\"paint\",\"target\":\"slide:256/shape:2\"}\n```\n",
            text,
            StringComparison.Ordinal);
    }

    [TestMethod]
    public void SkillCodes_HaveRulesAndErrorsWithWhatToDo_ButNoRetiredOnes()
    {
        var content = new AgentDocsContent([], [],
        [
            new CatalogCode("PSA3801", "Stale", false, null, "Old.", "Describe again.", false),
            new CatalogCode("PSL1301", "Small", true, "warning", "The text is small.", string.Empty, false),
            new CatalogCode("PSL1302", "Gone", true, "info", "Gone.", "Nothing.", true),
        ]);

        string text = SkillReferencesWriter.WriteCodes(content);

        Assert.EndsWith("\n## Lint rules\n\n- `PSL1301` Small (warning): The text is small.\n\n## Operation errors\n\n- `PSA3801` Stale: Describe again.\n", text, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ generate and --check of the documents

    [TestMethod]
    public void Generate_WritesTheAgentDocuments_AndCheckPasses()
    {
        using var root = new TempDirectory();
        BuildRepository(root.Path);

        (int exit, string output, string error) = Run(root.Path, "generate");

        Assert.AreEqual(Cli.Success, exit, error);
        Assert.Contains("llms.txt\nllms-full.txt\nagents/schemas/README.md\n", output);
        string docs = Path.Combine(root.Path, "docs");
        string summary = File.ReadAllText(Path.Combine(docs, "llms.txt"));
        Assert.Contains("- [deck-view 1.0](" + DeckViewId + "): The JSON that DeckView.ToJson writes", summary);
        Assert.Contains("- [presentation-text 1.0](" + IdBase + "presentation-text/1.0/presentation-text.schema.json): Text of a deck.", summary);
        Assert.Contains("ElementRef, RefStep", summary);
        Assert.Contains("- `PSA3801` Stale: The deck version differs from IfMatchVersion.\n  Remediation: Describe the deck again and retry with its version.\n", File.ReadAllText(Path.Combine(docs, "llms-full.txt")));
        Assert.Contains("| `presentation-text` | 1.0 | written by hand |", File.ReadAllText(Path.Combine(docs, "agents", "schemas", "README.md")));

        string references = Path.Combine(root.Path, "agents", "skills", "powersharp", "references");
        Assert.Contains("- `PSA3801` Stale: Describe the deck again and retry with its version.\n", File.ReadAllText(Path.Combine(references, "lint-codes.md")));
        Assert.StartsWith("# Operations\n", File.ReadAllText(Path.Combine(references, "operations.md")), StringComparison.Ordinal);

        (int check, string checkOutput, string checkError) = Run(root.Path, "generate", "--check");

        Assert.AreEqual(Cli.Success, check, checkError);
        Assert.Contains("The agent documents in " + docs + " are up to date: 6 files.\n", checkOutput);
        Assert.AreEqual(string.Empty, checkError);
    }

    [TestMethod]
    public void Check_AStaleAgentDocument_FailsAndNamesTheFile()
    {
        using var root = new TempDirectory();
        BuildRepository(root.Path);
        _ = Run(root.Path, "generate");
        string docs = Path.Combine(root.Path, "docs");
        File.AppendAllText(Path.Combine(docs, "llms-full.txt"), "extra line\n");
        File.Delete(Path.Combine(docs, "agents", "schemas", "README.md"));

        (int exit, string output, string error) = Run(root.Path, "generate", "--check");

        Assert.AreEqual(Cli.Drift, exit);
        Assert.AreEqual(string.Empty, output);
        Assert.StartsWith("The agent documents in " + docs + " are out of date (FR-AIX-092):\n  agents/schemas/README.md: missing; the generator produces it.\n  llms-full.txt: differs from a fresh generation (", error, StringComparison.Ordinal);
        Assert.DoesNotContain("The schemas in", error);
        Assert.EndsWith("Regenerate them with: dotnet run --project tools/PowerSharp.SchemaGen -c Release -- generate\n", error, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Check_APublicApiOrCodeChange_MakesTheDocumentsStale()
    {
        using var root = new TempDirectory();
        BuildRepository(root.Path);
        _ = Run(root.Path, "generate");
        File.AppendAllText(Path.Combine(root.Path, "src", "PowerSharp", "PublicAPI.Unshipped.txt"), "PowerSharp.AgentInterface.NewType\n");

        (int exit, _, string error) = Run(root.Path, "generate", "--check");

        Assert.AreEqual(Cli.Drift, exit);
        Assert.Contains("  llms-full.txt: differs from a fresh generation (", error);
        Assert.Contains("  llms.txt: differs from a fresh generation (", error);
        Assert.DoesNotContain("README.md", error);
    }

    [TestMethod]
    public void Generate_WithOutButWithoutDocs_WritesNoAgentDocument()
    {
        using var root = new TempDirectory();
        BuildRepository(root.Path);

        (int exit, _, string error) = Run(root.Path, "generate", "--out", Path.Combine(root.Path, "elsewhere"));

        Assert.AreEqual(Cli.Success, exit, error);
        Assert.IsFalse(Directory.Exists(Path.Combine(root.Path, "docs")));
    }

    [TestMethod]
    public void Generate_WithDocs_WritesThemToTheGivenDirectory()
    {
        using var root = new TempDirectory();
        BuildRepository(root.Path);
        string target = Path.Combine(root.Path, "site");

        (int exit, string output, string error) = Run(root.Path, "generate", "--out", Path.Combine(root.Path, "elsewhere"), "--docs", target);

        Assert.AreEqual(Cli.Success, exit, error);
        Assert.IsTrue(File.Exists(Path.Combine(target, "llms.txt")));
        Assert.IsTrue(File.Exists(Path.Combine(target, "agents", "schemas", "README.md")));
        Assert.Contains("llms-full.txt", output);
    }

    [TestMethod]
    public void Generate_ACatalogThatCannotBeRead_FailsWithoutWritingAnything()
    {
        using var root = new TempDirectory();
        BuildRepository(root.Path);
        File.WriteAllText(Path.Combine(root.Path, "src", "PowerSharp", "Agent", "Catalog", "codes.json"), "{}");

        (int exit, _, string error) = Run(root.Path, "generate");

        Assert.AreEqual(Cli.Failed, exit);
        Assert.Contains("The schemas cannot be generated:", error);
        Assert.Contains("cannot be read", error);
        Assert.IsFalse(File.Exists(Path.Combine(root.Path, "docs", "llms.txt")));
    }

    [TestMethod]
    public void Generate_WithDocsButWithoutARepository_IsAUsageError()
    {
        using var root = new TempDirectory();
        var error = new StringWriter { NewLine = "\n" };

        int exit = Cli.Run(["generate", "--out", Path.Combine(root.Path, "out"), "--docs", Path.Combine(root.Path, "docs")], SchemaSources.Default, new StringWriter(), error, root.Path);

        Assert.AreEqual(Cli.UsageError, exit);
        Assert.Contains("generated from the repository", error.ToString());
    }

    // ------------------------------------------------------------------ the checked-in documents of this repository

    [TestMethod]
    public void CheckedInDocuments_EqualAFreshGeneration()
    {
        string root = RepositoryRoot();
        var output = new StringWriter { NewLine = "\n" };
        var error = new StringWriter { NewLine = "\n" };

        int exit = Cli.Run(["generate", "--check"], SchemaSources.Default, output, error, root);

        Assert.AreEqual(Cli.Success, exit, error.ToString());
        Assert.Contains("The agent documents in " + Path.Combine(root, "docs") + " are up to date: 6 files.", output.ToString());
    }

    [TestMethod]
    public void CheckedInDocuments_SummarizeTheExportRequestsFromTheSchemas()
    {
        string root = RepositoryRoot();
        string page = File.ReadAllText(Path.Combine(root, "docs", "ai", "export-requests.md"), Encoding.UTF8);
        string full = File.ReadAllText(Path.Combine(root, "docs", "llms-full.txt"), Encoding.UTF8);
        foreach (string name in new[] { "export-request", "pdf-export-request" })
        {
            var schema = JsonElement.Parse(File.ReadAllText(Path.Combine(root, "schemas", "agent", name + ".schema.json"), Encoding.UTF8));
            foreach (JsonProperty member in schema.GetProperty("properties").EnumerateObject())
            {
                Assert.Contains("| `" + member.Name + "`", page, name);
                Assert.Contains("| `" + member.Name + "`", full, name);
            }
        }

        foreach (string code in new[] { "PSA2701", "PSA2710", "PSL2701", "PSL2709", "PSL3001" })
        {
            Assert.Contains("| `" + code + "`", page);
            Assert.Contains("| `" + code + "`", full);
        }
    }

    [TestMethod]
    public void CheckedInDocuments_EveryCheckedInSchemaIsListedWithItsId()
    {
        string root = RepositoryRoot();
        string[] files = [.. Directory.EnumerateFiles(Path.Combine(root, "schemas", "agent"), "*.schema.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];
        string summary = File.ReadAllText(Path.Combine(root, "docs", "llms.txt"), Encoding.UTF8);
        string full = File.ReadAllText(Path.Combine(root, "docs", "llms-full.txt"), Encoding.UTF8);
        string page = File.ReadAllText(Path.Combine(root, "docs", "agents", "schemas", "README.md"), Encoding.UTF8);
        Assert.IsNotEmpty(files);

        foreach (string file in files)
        {
            string id = JsonElement.Parse(File.ReadAllText(file, Encoding.UTF8)).GetProperty("$id").GetString()!;

            Assert.Contains("(" + id + ")", summary, file);
            Assert.Contains("`" + id + "`", full, file);
            Assert.Contains("`" + id + "`", page, file);
        }
    }

    [TestMethod]
    public void CheckedInDocuments_EveryRelativeLinkResolvesToAFile()
    {
        string root = RepositoryRoot();
        string docs = Path.Combine(root, "docs");
        string[] files =
        [
            Path.Combine(docs, "llms.txt"),
            Path.Combine(docs, "llms-full.txt"),
            .. Directory.EnumerateFiles(Path.Combine(docs, "agents"), "*.md", SearchOption.AllDirectories).Order(StringComparer.Ordinal),
        ];
        int links = 0;

        foreach (string file in files)
        {
            bool fenced = false;
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                if (line.StartsWith("```", StringComparison.Ordinal))
                {
                    fenced = !fenced;
                    continue;
                }

                if (fenced)
                {
                    continue;
                }

                foreach (Match match in MarkdownLink().Matches(line))
                {
                    string target = match.Groups["target"].Value;
                    if (target.Contains("://", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    links++;
                    string path = target.Split('#')[0];
                    if (path.Length == 0)
                    {
                        continue;
                    }

                    string resolved = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, path.Replace('/', Path.DirectorySeparatorChar)));
                    Assert.IsTrue(File.Exists(resolved), Path.GetRelativePath(root, file) + " links " + target + ", which does not exist.");
                }
            }
        }

        Assert.IsGreaterThan(5, links);
    }

    [TestMethod]
    public void CheckedInDocuments_TheNavigationListsTheAgentPages()
    {
        string toc = File.ReadAllText(Path.Combine(RepositoryRoot(), "docs", "toc.yml"), Encoding.UTF8);

        Assert.Contains("href: agents/schema-versioning.md", toc);
        Assert.Contains("href: agents/schemas/README.md", toc);
    }

    // ------------------------------------------------------------------ helpers

    // Four schema documents (one of them the combined operation document, one hand-written), two types, three codes.
    private static AgentDocsContent SampleContent()
    {
        SchemaEntry[] schemas =
        [
            Entry("deck-operation", "1.0", "DeckOperation", "One operation of a batch.", handWritten: false),
            Entry("deck-view", "1.0", "DeckView", "The deck. Second sentence.", handWritten: false),
            Entry("operations/setText", "1.1", "setText", "The Text operation setText: idempotent.", handWritten: false),
            Entry("presentation-text", "2.0", "PresentationText", "Text of a deck.", handWritten: true),
        ];
        return new AgentDocsContent(
            schemas,
            [new ApiNamespace("PowerSharp.AgentInterface", [new ApiType("ElementRef", ["Parent { get; } -> ElementRef?", "static Parse(string text) -> ElementRef"]), new ApiType("RefStep", [])])],
            [
                new CatalogCode("PSA3801", "Stale", IsLintRule: false, null, "The deck version differs from IfMatchVersion.", "Describe the deck again and retry with its version.", IsRetired: false),
                new CatalogCode("PSA3999", "Old", IsLintRule: false, null, "Old.", string.Empty, IsRetired: true),
                new CatalogCode("PSL3802", "Overflow", IsLintRule: true, "warning", "Text overflows its box.", "Shrink the text or split the slide.", IsRetired: false),
            ]);
    }

    private static SchemaEntry Entry(string name, string version, string title, string description, bool handWritten)
    {
        string last = name[(name.LastIndexOf('/') + 1)..];
        string id = IdBase + name + "/" + version + "/" + last + ".schema.json";
        string text = "{\"$id\":\"" + id + "\",\"title\":\"" + title + "\",\"description\":\"" + description + "\",\"type\":\"object\"}\n";
        return SchemaEntry.FromText(name + ".schema.json", text, handWritten);
    }

    // A directory shaped like the repository: the solution file, a code catalog, a public API file and the hand-written schemas.
    private static void BuildRepository(string root)
    {
        Write(root, "PowerSharp.slnx", "<Solution />\n");
        Write(
            root,
            "src/PowerSharp/Agent/Catalog/codes.json",
            """
            {"codes":[
              {"code":"PSA3801","name":"Stale","kind":"operationError","severity":null,"message":"The deck version differs from IfMatchVersion.","remediation":"Describe the deck again and retry with its version.","status":"active"},
              {"code":"PSL3802","name":"Overflow","kind":"lintRule","severity":"warning","message":"Text overflows its box.","remediation":"Shrink the text.","status":"active"}
            ]}
            """);
        Write(root, "src/PowerSharp/PublicAPI.Unshipped.txt", "PowerSharp.AgentInterface.ElementRef\nPowerSharp.AgentInterface.RefStep\n");
        Write(
            root,
            "schemas/agent/presentation-text.schema.json",
            "{\"$schema\":\"https://json-schema.org/draft/2020-12/schema\",\"$id\":\"" + IdBase + "presentation-text/1.0/presentation-text.schema.json\",\"title\":\"PresentationText\",\"description\":\"Text of a deck.\"}\n");
        Write(
            root,
            "schemas/agent/operation-log-entry.schema.json",
            "{\"$schema\":\"https://json-schema.org/draft/2020-12/schema\",\"$id\":\"" + IdBase + "operation-log-entry/1.0/operation-log-entry.schema.json\",\"title\":\"OperationLogEntry\",\"description\":\"One line of an operation log.\"}\n");
        Write(
            root,
            "schemas/agent/primitives.schema.json",
            "{\"$schema\":\"https://json-schema.org/draft/2020-12/schema\",\"$id\":\"" + IdBase + "primitives/1.0/primitives.schema.json\",\"title\":\"Primitives\",\"description\":\"The literals.\"}\n");
    }

    private static (int Exit, string Output, string Error) Run(string workingDirectory, params string[] args)
    {
        var output = new StringWriter { NewLine = "\n" };
        var error = new StringWriter { NewLine = "\n" };
        int exit = Cli.Run(args, SchemaSources.Default, output, error, workingDirectory);
        return (exit, output.ToString(), error.ToString());
    }

    private static string Write(string directory, string path, string text)
    {
        string file = Path.Combine(directory, path.Replace('/', Path.DirectorySeparatorChar));
        _ = Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return file;
    }

    private static string RepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "powersharp-agentdocs-" + Guid.NewGuid().ToString("N"));
            _ = Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}
