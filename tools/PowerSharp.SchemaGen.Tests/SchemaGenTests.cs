using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.SchemaGen.Tests;

/// <summary>
/// The schema generator (T38.10.01, FR-AIX-090, FR-AIX-200, FR-AIX-211): every generated document is a valid JSON Schema 2020-12
/// document with a versioned <c>$id</c>, is self-contained, accepts what the contract reads and rejects what it does not, and is
/// byte-identical across runs.
/// </summary>
[TestClass]
public sealed class SchemaGenTests
{
    private static readonly string[] s_allDocuments =
    [
        "deck-operation.schema.json",
        "deck-view.schema.json",
        "operations/addTree.schema.json",
        "operations/readDeck.schema.json",
        "operations/removeSlide.schema.json",
        "operations/setTitle.schema.json",
    ];

    private static readonly string[] s_setTitleDefinitions = ["elementRef", "testBounds"];

    private static readonly string[] s_setTitleRequired = ["op", "target", "text"];

    // ------------------------------------------------------------------ documents and ids

    [TestMethod]
    public void Generate_Default_WritesTheDeckViewDocumentWithAVersionedId()
    {
        IReadOnlyList<SchemaDocument> documents = SchemaGenerator.Generate(SchemaSources.Default);

        // The two contracts, the operations with a contract and the combined operation document.
        Assert.HasCount(CheckedInSchemas.GeneratedCount, documents);
        SchemaDocument view = Find(documents, "deck-view");
        Assert.AreEqual("deck-view.schema.json", view.Path);
        Assert.AreEqual("https://schemas.powersharp.dev/agent/deck-view/1.0/deck-view.schema.json", view.Id);
        JsonElement root = Parse(view.Text);
        Assert.AreEqual("https://json-schema.org/draft/2020-12/schema", root.GetProperty("$schema").GetString());
        Assert.AreEqual(view.Id, root.GetProperty("$id").GetString());
    }

    [TestMethod]
    public void Generate_WithModules_AddsOneDocumentPerOperationAndTheCombinedDocument()
    {
        IReadOnlyList<SchemaDocument> documents = SchemaGenerator.Generate(FullInput());

        CollectionAssert.AreEqual(s_allDocuments, documents.Select(static d => d.Path).ToArray());
        Assert.AreEqual(
            "https://schemas.powersharp.dev/agent/operations/setTitle/1.0/setTitle.schema.json",
            Find(documents, "operations/setTitle").Id);
        Assert.AreEqual("https://schemas.powersharp.dev/agent/deck-operation/1.0/deck-operation.schema.json", Find(documents, "deck-operation").Id);
    }

    [TestMethod]
    public void Generate_ConfiguredVersion_IsPartOfTheId()
    {
        var versions = new Dictionary<string, SchemaVersion> { ["operations/setTitle"] = new(2, 3), ["deck-view"] = new(1, 4) };
        SchemaInput input = FullInput(versions);

        IReadOnlyList<SchemaDocument> documents = SchemaGenerator.Generate(input);

        Assert.AreEqual("https://schemas.powersharp.dev/agent/operations/setTitle/2.3/setTitle.schema.json", Find(documents, "operations/setTitle").Id);
        Assert.AreEqual("https://schemas.powersharp.dev/agent/deck-view/1.4/deck-view.schema.json", Find(documents, "deck-view").Id);
        Assert.AreEqual("https://schemas.powersharp.dev/agent/operations/readDeck/1.0/readDeck.schema.json", Find(documents, "operations/readDeck").Id);
        Assert.AreEqual(new SchemaVersion(2, 3), Find(documents, "operations/setTitle").Version);
    }

    [TestMethod]
    public void Generate_TheExistingHandWrittenSchema_UsesTheSameIdScheme()
    {
        // schemas/agent/presentation-text.schema.json (T34.07.05) was written with this scheme before the generator existed.
        Assert.AreEqual(
            "https://schemas.powersharp.dev/agent/presentation-text/1.0/presentation-text.schema.json",
            SchemaGenerator.CreateId("presentation-text", SchemaVersion.Initial));
    }

    // ------------------------------------------------------------------ meta-schema and self-containment

    [TestMethod]
    public void Generate_EveryDocument_IsValidAgainstTheMetaSchema()
    {
        var check = JsonSchemaCheck.WithMetaSchemas();

        foreach (SchemaDocument document in SchemaGenerator.Generate(FullInput()))
        {
            IReadOnlyList<string> errors = check.ValidateAgainstMetaSchema(Parse(document.Text));
            Assert.IsEmpty(errors, document.Path + ": " + string.Join("; ", errors));
        }
    }

    [TestMethod]
    public void MetaSchemaCheck_RejectsInvalidSchemas()
    {
        var check = JsonSchemaCheck.WithMetaSchemas();

        // Expected messages follow from the meta-schema documents: type takes the seven simple types, minLength a non-negative integer.
        Assert.IsNotEmpty(check.ValidateAgainstMetaSchema(Parse("""{ "type": "text" }""")));
        Assert.IsNotEmpty(check.ValidateAgainstMetaSchema(Parse("""{ "minLength": -1 }""")));
        Assert.IsNotEmpty(check.ValidateAgainstMetaSchema(Parse("""{ "properties": { "a": { "type": "nope" } } }""")));
        Assert.IsNotEmpty(check.ValidateAgainstMetaSchema(Parse("""{ "required": [ "a", "a" ] }""")));
        Assert.IsNotEmpty(check.ValidateAgainstMetaSchema(Parse("""{ "$defs": { "x": { "enum": 3 } } }""")));
        Assert.IsEmpty(check.ValidateAgainstMetaSchema(Parse("""{ "type": [ "string", "null" ], "properties": { "a": true } }""")));
    }

    [TestMethod]
    public void SchemaCheck_UnsupportedKeyword_Throws()
    {
        var check = JsonSchemaCheck.WithMetaSchemas();

        NotSupportedException exception = Assert.Throws<NotSupportedException>(
            () => check.Validate(Parse("""{ "$id": "https://schemas.test/u", "unevaluatedProperties": false }"""), Parse("{}")));

        Assert.Contains("unevaluatedProperties", exception.Message);
    }

    [TestMethod]
    public void Generate_EveryDocument_IsSelfContained()
    {
        foreach (SchemaDocument document in SchemaGenerator.Generate(FullInput()))
        {
            JsonElement root = Parse(document.Text);
            Walk(
                root,
                (name, value) =>
                {
                    Assert.AreNotEqual("$dynamicRef", name, document.Path);
                    Assert.AreNotEqual("$anchor", name, document.Path);
                    if (name == "$ref")
                    {
                        string reference = value.GetString()!;
                        Assert.IsTrue(reference.StartsWith('#'), document.Path + ": the reference " + reference + " leaves the document");
                        Assert.IsTrue(Resolves(root, reference), document.Path + ": the reference " + reference + " does not resolve");
                    }
                });
        }
    }

    [TestMethod]
    public void Generate_Documents_DeclareTheirSharedDefinitionsOnce()
    {
        IReadOnlyList<SchemaDocument> documents = SchemaGenerator.Generate(FullInput());

        JsonElement setTitle = Parse(Find(documents, "operations/setTitle").Text);
        CollectionAssert.AreEqual(s_setTitleDefinitions, setTitle.GetProperty("$defs").EnumerateObject().Select(static p => p.Name).ToArray());
        Assert.IsFalse(Parse(Find(documents, "operations/readDeck").Text).TryGetProperty("$defs", out _));

        // The deck view needs the node, its value types and the ref, and nothing of the tests' tables.
        JsonElement view = Parse(Find(documents, "deck-view").Text);
        CollectionAssert.AreEqual(
            new[] { "deckViewNode", "deckViewObject", "deckViewValue", "elementRef" },
            view.GetProperty("$defs").EnumerateObject().Select(static p => p.Name).ToArray());
    }

    // ------------------------------------------------------------------ operation documents

    [TestMethod]
    public void OperationDocument_StatesTheOperationNameAndTheContract()
    {
        JsonElement setTitle = Parse(Find(SchemaGenerator.Generate(FullInput()), "operations/setTitle").Text);

        Assert.AreEqual("setTitle", setTitle.GetProperty("title").GetString());
        Assert.AreEqual("The Text operation setTitle: idempotent.", setTitle.GetProperty("description").GetString());
        Assert.AreEqual("object", setTitle.GetProperty("type").GetString());
        Assert.IsFalse(setTitle.GetProperty("additionalProperties").GetBoolean());
        JsonElement properties = setTitle.GetProperty("properties");
        Assert.AreEqual("setTitle", properties.GetProperty("op").GetProperty("const").GetString());
        Assert.AreEqual("string", properties.GetProperty("op").GetProperty("type").GetString());
        Assert.AreEqual("op", properties.EnumerateObject().First().Name);
        CollectionAssert.AreEquivalent(new[] { "op", "id", "as", "target", "text", "level", "frame" }, properties.EnumerateObject().Select(static p => p.Name).ToArray());
        CollectionAssert.AreEqual(s_setTitleRequired, setTitle.GetProperty("required").EnumerateArray().Select(static e => e.GetString()).ToArray());
        Assert.AreEqual("#/$defs/elementRef", properties.GetProperty("target").GetProperty("$ref").GetString());
    }

    [TestMethod]
    public void OperationDocument_AppliesTheConstraintTables()
    {
        JsonElement properties = Parse(Find(SchemaGenerator.Generate(FullInput()), "operations/setTitle").Text).GetProperty("properties");

        JsonElement text = properties.GetProperty("text");
        Assert.AreEqual(200, text.GetProperty("maxLength").GetInt32());
        Assert.AreEqual("The new title.", text.GetProperty("description").GetString());
        Assert.AreEqual("string", text.GetProperty("type").GetString());
        JsonElement level = properties.GetProperty("level");
        Assert.AreEqual(0, level.GetProperty("minimum").GetInt32());
        Assert.AreEqual(8, level.GetProperty("maximum").GetInt32());
        Assert.AreEqual("A node of a test tree.", Parse(Find(SchemaGenerator.Generate(FullInput()), "operations/addTree").Text).GetProperty("properties").GetProperty("root").GetProperty("description").GetString());
    }

    [TestMethod]
    public void OperationDocument_ASharedTypeIsReplacedByItsDefinitionAndStaysNullable()
    {
        JsonElement frame = Parse(Find(SchemaGenerator.Generate(FullInput()), "operations/setTitle").Text).GetProperty("properties").GetProperty("frame");

        JsonElement[] alternatives = [.. frame.GetProperty("anyOf").EnumerateArray()];
        Assert.HasCount(2, alternatives);
        Assert.AreEqual("#/$defs/testBounds", alternatives[0].GetProperty("$ref").GetString());
        Assert.AreEqual("null", alternatives[1].GetProperty("type").GetString());
    }

    [TestMethod]
    [DataRow("""{ "op": "setTitle", "target": "slide:256/shape:4", "text": "Hello" }""", true)]
    [DataRow("""{ "op": "setTitle", "id": "a", "as": "title", "target": "slide:256/shape:4", "text": "Hello", "level": 2, "frame": { "x": 0, "y": 1.5, "width": 10, "height": 4 } }""", true)]
    [DataRow("""{ "op": "setTitle", "target": "deck", "text": "Hello", "frame": null }""", true)]
    [DataRow("""{ "op": "setTitle", "target": "slide:256", "text": "Hello", "extra": 1 }""", false)]
    [DataRow("""{ "op": "setTitle", "target": "slide:256" }""", false)]
    [DataRow("""{ "target": "slide:256", "text": "Hello" }""", false)]
    [DataRow("""{ "op": "setText", "target": "slide:256", "text": "Hello" }""", false)]
    [DataRow("""{ "op": "setTitle", "target": "", "text": "Hello" }""", false)]
    [DataRow("""{ "op": "setTitle", "target": 5, "text": "Hello" }""", false)]
    [DataRow("""{ "op": "setTitle", "target": "deck", "text": "Hello", "level": 9 }""", false)]
    [DataRow("""{ "op": "setTitle", "target": "deck", "text": "Hello", "level": 1.5 }""", false)]
    [DataRow("""{ "op": "setTitle", "target": "deck", "text": "Hello", "frame": { "x": 0, "y": 0, "width": -1, "height": 1 } }""", false)]
    [DataRow("""{ "op": "setTitle", "target": "deck", "text": "Hello", "frame": { "x": 0, "y": 0, "width": 1 } }""", false)]
    public void OperationDocument_AcceptsWhatTheContractReadsAndRejectsTheRest(string instance, bool valid)
    {
        JsonElement schema = Parse(Find(SchemaGenerator.Generate(FullInput()), "operations/setTitle").Text);

        IReadOnlyList<string> errors = JsonSchemaCheck.WithMetaSchemas().Validate(schema, Parse(instance));

        Assert.AreEqual(valid, errors.Count == 0, string.Join("; ", errors));
    }

    [TestMethod]
    public void OperationDocument_TextLongerThanTheConstraint_IsRejected()
    {
        JsonElement schema = Parse(Find(SchemaGenerator.Generate(FullInput()), "operations/setTitle").Text);
        string longText = new('x', 201);

        IReadOnlyList<string> errors = JsonSchemaCheck.WithMetaSchemas().Validate(schema, Parse("{\"op\":\"setTitle\",\"target\":\"deck\",\"text\":\"" + longText + "\"}"));

        Assert.HasCount(1, errors);
        Assert.StartsWith("/text: the string has 201 characters", errors[0]);
    }

    // ------------------------------------------------------------------ the combined document and recursion

    [TestMethod]
    [DataRow("""{ "op": "setTitle", "target": "deck", "text": "Hello" }""", true)]
    [DataRow("""{ "op": "readDeck" }""", true)]
    [DataRow("""{ "op": "removeSlide", "slide": "slide:257" }""", true)]
    [DataRow("""{ "op": "addTree", "root": { "name": "a", "children": [ { "name": "b", "children": [ { "name": "c" } ] } ] } }""", true)]
    [DataRow("""{ "op": "addTree", "root": { "name": "a", "children": [ { "name": "b", "children": [ { "name": 3 } ] } ] } }""", false)]
    [DataRow("""{ "op": "addTree", "root": { "name": "a", "children": [ { "children": [] } ] } }""", false)]
    [DataRow("""{ "op": "readDeck", "target": "deck" }""", false)]
    [DataRow("""{ "op": "unknownOp" }""", false)]
    [DataRow("""{ "text": "Hello" }""", false)]
    public void CombinedDocument_MatchesExactlyTheRegisteredOperations(string instance, bool valid)
    {
        JsonElement schema = Parse(Find(SchemaGenerator.Generate(FullInput()), "deck-operation").Text);

        IReadOnlyList<string> errors = JsonSchemaCheck.WithMetaSchemas().Validate(schema, Parse(instance));

        Assert.AreEqual(valid, errors.Count == 0, string.Join("; ", errors));
    }

    [TestMethod]
    public void CombinedDocument_EmbedsEachOperationWithItsOwnPointersAndTheSharedDefinitionsOnce()
    {
        JsonElement schema = Parse(Find(SchemaGenerator.Generate(FullInput()), "deck-operation").Text);

        string[] names = [.. schema.GetProperty("$defs").EnumerateObject().Select(static p => p.Name)];
        CollectionAssert.AreEqual(
            new[] { "elementRef", "operation-addTree", "operation-readDeck", "operation-removeSlide", "operation-setTitle", "testBounds" },
            names);
        string[] alternatives = [.. schema.GetProperty("oneOf").EnumerateArray().Select(static e => e.GetProperty("$ref").GetString()!)];
        CollectionAssert.AreEqual(
            new[] { "#/$defs/operation-addTree", "#/$defs/operation-readDeck", "#/$defs/operation-removeSlide", "#/$defs/operation-setTitle" },
            alternatives);

        // The recursive node points below its own entry, not at the root of the combined document.
        var recursive = new List<string>();
        Walk(schema.GetProperty("$defs").GetProperty("operation-addTree"), (name, value) =>
        {
            if (name == "$ref")
            {
                recursive.Add(value.GetString()!);
            }
        });
        Assert.IsNotEmpty(recursive);
        Assert.IsTrue(recursive.All(static r => r.StartsWith("#/$defs/operation-addTree/", StringComparison.Ordinal)), string.Join(", ", recursive));
    }

    // ------------------------------------------------------------------ the deck view

    [TestMethod]
    [DataRow("""{ "detail": "outline", "layout": "unavailable", "deck": { "ref": "deck", "title": "T", "slideCount": 1, "slides": [ { "ref": "slide:256", "index": 0, "hidden": false, "extra": null } ] }, "version": 42, "etag": "W/\"p-42\"" }""", true)]
    [DataRow("""{ "detail": "full", "layout": "available", "deck": { "ref": "deck" }, "version": 0, "etag": "e" }""", true)]
    [DataRow("""{ "detail": "outline", "layout": "unavailable", "deck": { "ref": "deck" }, "version": 1 }""", false)]
    [DataRow("""{ "detail": "huge", "layout": "unavailable", "deck": { "ref": "deck" }, "version": 1, "etag": "e" }""", false)]
    [DataRow("""{ "detail": "outline", "layout": "maybe", "deck": { "ref": "deck" }, "version": 1, "etag": "e" }""", false)]
    [DataRow("""{ "detail": "outline", "layout": "available", "deck": { "title": "no ref" }, "version": 1, "etag": "e" }""", false)]
    [DataRow("""{ "detail": "outline", "layout": "available", "deck": { "ref": "" }, "version": 1, "etag": "e" }""", false)]
    [DataRow("""{ "detail": "outline", "layout": "available", "deck": { "ref": "deck" }, "version": -1, "etag": "e" }""", false)]
    [DataRow("""{ "detail": "outline", "layout": "available", "deck": { "ref": "deck" }, "version": 1, "etag": "" }""", false)]
    public void DeckViewDocument_AcceptsTheJsonOfAViewAndRejectsTheRest(string instance, bool valid)
    {
        JsonElement schema = Parse(Find(SchemaGenerator.Generate(SchemaSources.Default), "deck-view").Text);

        IReadOnlyList<string> errors = JsonSchemaCheck.WithMetaSchemas().Validate(schema, Parse(instance));

        Assert.AreEqual(valid, errors.Count == 0, string.Join("; ", errors));
    }

    // ------------------------------------------------------------------ failures

    [TestMethod]
    public void Generate_ConstraintThatMatchesNothing_Fails()
    {
        SchemaConstraints typo = SchemaConstraints.Core.Combine(
            SchemaConstraints.Create(null, [new SchemaConstraint(typeof(SetTitleOperation), "txet", """{ "maxLength": 3 }""")]));
        SchemaInput input = new() { Contracts = [SchemaSources.DeckView], Modules = [TestModule.Text()], Constraints = typo };

        SchemaGenException exception = Assert.Throws<SchemaGenException>(() => SchemaGenerator.Generate(input));

        Assert.AreEqual(
            "The constraint on 'SetTitleOperation.txet' matched nothing: the type or property is not part of any generated contract (a typo, or a contract that is not registered).",
            exception.Message);
    }

    [TestMethod]
    public void Generate_TheSameOperationNameInTwoModules_Fails()
    {
        SchemaInput input = new() { Contracts = [SchemaSources.DeckView], Modules = [TestModule.Text(), TestModule.Rival()], Constraints = SchemaConstraints.Core };

        SchemaGenException exception = Assert.Throws<SchemaGenException>(() => SchemaGenerator.Generate(input));

        Assert.Contains("The operation name 'setTitle' is registered twice: by the module 'Tests.Text' (#0) for SetTitleOperation and by the module 'Tests.Rival' (#1) for RivalSetTitleOperation.", exception.Message);
    }

    [TestMethod]
    public void Generate_TwoContractsWithOneName_Fails()
    {
        SchemaInput input = new() { Contracts = [SchemaSources.DeckView, SchemaSources.DeckView], Constraints = SchemaConstraints.Core };

        SchemaGenException exception = Assert.Throws<SchemaGenException>(() => SchemaGenerator.Generate(input));

        Assert.AreEqual("The document name 'deck-view' is used by two contracts.", exception.Message);
    }

    // ------------------------------------------------------------------ determinism and output

    [TestMethod]
    public void Generate_IsByteIdenticalWhateverTheOrderOfTheModules()
    {
        SchemaInput forward = FullInput();
        SchemaInput backward = new()
        {
            Contracts = forward.Contracts,
            Modules = [TestModule.Slides(), TestModule.Text()],
            Constraints = forward.Constraints,
        };

        IReadOnlyList<SchemaDocument> first = SchemaGenerator.Generate(forward);
        IReadOnlyList<SchemaDocument> second = SchemaGenerator.Generate(backward);
        IReadOnlyList<SchemaDocument> third = SchemaGenerator.Generate(forward);

        Assert.AreEqual(first.Count, second.Count);
        for (int i = 0; i < first.Count; i++)
        {
            Assert.AreEqual(first[i].Text, second[i].Text, first[i].Path);
            Assert.AreEqual(first[i].Text, third[i].Text, first[i].Path);
        }
    }

    [TestMethod]
    public void Generate_Text_UsesLfTwoSpaceIndentationAndAFinalLineEnd()
    {
        foreach (SchemaDocument document in SchemaGenerator.Generate(FullInput()))
        {
            Assert.DoesNotContain("\r", document.Text, document.Path);
            Assert.EndsWith("}\n", document.Text, StringComparison.Ordinal);
            Assert.StartsWith("{\n  \"$schema\": \"https://json-schema.org/draft/2020-12/schema\",\n  \"$id\": \"", document.Text, StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void Cli_Generate_WritesTheDocumentsAndListsThem()
    {
        using var directory = new TempDirectory();
        var output = new StringWriter { NewLine = "\n" };
        var error = new StringWriter { NewLine = "\n" };

        int exit = Cli.Run(["generate", "--out", Path.Combine(directory.Path, "out")], SchemaSources.Default, output, error, directory.Path);

        Assert.AreEqual(Cli.Success, exit, error.ToString());
        string file = Path.Combine(directory.Path, "out", "deck-view.schema.json");
        byte[] bytes = File.ReadAllBytes(file);
        Assert.AreNotEqual(0xEF, bytes[0], "no byte order mark");
        Assert.AreEqual(Find(SchemaGenerator.Generate(SchemaSources.Default), "deck-view").Text, Encoding.UTF8.GetString(bytes));
        Assert.Contains("deck-view.schema.json  https://schemas.powersharp.dev/agent/deck-view/1.0/deck-view.schema.json\n", output.ToString());
    }

    [TestMethod]
    public void Cli_Generate_WritesOperationDocumentsInASubdirectory()
    {
        using var directory = new TempDirectory();
        var error = new StringWriter();

        int exit = Cli.Run(["generate", "--out", directory.Path], FullInput(), new StringWriter(), error, directory.Path);

        Assert.AreEqual(Cli.Success, exit, error.ToString());
        foreach (string expected in s_allDocuments)
        {
            Assert.IsTrue(File.Exists(Path.Combine(directory.Path, expected.Replace('/', Path.DirectorySeparatorChar))), expected);
        }
    }

    [TestMethod]
    public void Cli_Generate_LeavesOtherFilesAlone()
    {
        using var directory = new TempDirectory();
        string other = Path.Combine(directory.Path, "presentation-text.schema.json");
        File.WriteAllText(other, "hand-written");

        _ = Cli.Run(["generate", "--out", directory.Path], SchemaSources.Default, new StringWriter(), new StringWriter(), directory.Path);

        Assert.AreEqual("hand-written", File.ReadAllText(other));
    }

    [TestMethod]
    public void Cli_Generate_ProblemsWriteNothingAndExitWithOne()
    {
        using var directory = new TempDirectory();
        var error = new StringWriter { NewLine = "\n" };
        SchemaInput input = new() { Contracts = [SchemaSources.DeckView, SchemaSources.DeckView], Constraints = SchemaConstraints.Core };

        int exit = Cli.Run(["generate", "--out", Path.Combine(directory.Path, "out")], input, new StringWriter(), error, directory.Path);

        Assert.AreEqual(Cli.Failed, exit);
        Assert.IsFalse(Directory.Exists(Path.Combine(directory.Path, "out")));
        Assert.Contains("The document name 'deck-view' is used by two contracts.", error.ToString());
    }

    [TestMethod]
    [DataRow(new string[0], Cli.UsageError)]
    [DataRow(new[] { "help" }, Cli.Success)]
    [DataRow(new[] { "publish" }, Cli.UsageError)]
    [DataRow(new[] { "generate", "--out" }, Cli.UsageError)]
    [DataRow(new[] { "generate", "--dir", "x" }, Cli.UsageError)]
    public void Cli_Usage_ExitCodes(string[] args, int expected)
    {
        using var directory = new TempDirectory();

        int exit = Cli.Run(args, SchemaSources.Default, new StringWriter(), new StringWriter(), directory.Path);

        Assert.AreEqual(expected, exit);
    }

    // ------------------------------------------------------------------ helpers

    private static SchemaInput FullInput(IReadOnlyDictionary<string, SchemaVersion>? versions = null)
    {
        return new SchemaInput
        {
            Contracts = [SchemaSources.DeckView],
            Modules = [TestModule.Text(), TestModule.Slides()],
            Constraints = TestModule.Constraints(),
            Versions = versions ?? new Dictionary<string, SchemaVersion>(),
        };
    }

    private static JsonElement Parse(string text)
    {
        return JsonElement.Parse(text);
    }

    private static SchemaDocument Find(IReadOnlyList<SchemaDocument> documents, string name)
    {
        return documents.Single(d => d.Name == name);
    }

    private static void Walk(JsonElement element, Action<string, JsonElement> onKeyword)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    onKeyword(property.Name, property.Value);
                    Walk(property.Value, onKeyword);
                }

                break;
            case JsonValueKind.Array:
                foreach (JsonElement item in element.EnumerateArray())
                {
                    Walk(item, onKeyword);
                }

                break;
            default:
                break;
        }
    }

    private static bool Resolves(JsonElement root, string reference)
    {
        JsonElement current = root;
        string pointer = reference[1..];
        if (pointer.Length == 0)
        {
            return true;
        }

        foreach (string raw in pointer[1..].Split('/'))
        {
            string segment = raw.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
            if (current.ValueKind == JsonValueKind.Object && current.TryGetProperty(segment, out JsonElement next))
            {
                current = next;
            }
            else if (current.ValueKind == JsonValueKind.Array && int.TryParse(segment, out int index) && index >= 0 && index < current.GetArrayLength())
            {
                current = current[index];
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "powersharp-schemagen-" + Guid.NewGuid().ToString("N"));
            _ = Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}
