// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Schema;

/// <summary>
/// The constraint tables of the schema export (T38.10.01, FR-AIX-090, FR-AIX-200, FR-AIX-211): shared definitions are self-contained and
/// unique per type and name, constraints use the allowed keywords and a target once, and joining tables fails on a parallel grammar.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-090")]
[Requirement("FR-AIX-200")]
[Requirement("FR-AIX-211")]
public sealed class SchemaConstraintsTests
{
    private const string Simple = """{ "type": "string" }""";

    private static readonly string[] s_nodeReferences = ["deckViewValue", "elementRef"];

    private static readonly string[] s_treeReferences = ["tag", "tree"];

    private static readonly string[] s_coreNames = ["elementRef", "deckViewValue", "deckViewObject", "deckViewNode", "lengthValue", "pointValue", "boundsValue", "colorValue", "guardValue"];

    [TestMethod]
    public void Core_HoldsTheDefinitionsOfTheChapterAndTheDeckViewConstraints()
    {
        SchemaConstraints core = SchemaConstraints.Core;

        CollectionAssert.AreEqual(s_coreNames, core.Definitions.Select(static d => d.Name).ToArray());
        Assert.IsTrue(core.TryGetDefinition(typeof(ElementRef), out SharedSchemaDefinition? elementRef));
        Assert.AreEqual("elementRef", elementRef.Name);
        Assert.AreEqual("string", elementRef.Schema.GetProperty("type").GetString());
        Assert.IsTrue(core.TryGetDefinition("deckViewNode", out SharedSchemaDefinition? node));
        Assert.AreEqual(typeof(DeckViewNode), node.Type);
        CollectionAssert.AreEqual(s_nodeReferences, node.References.ToArray());
        Assert.IsTrue(core.TryGetConstraint(typeof(DeckView), "version", out SchemaConstraint? version));
        Assert.AreEqual(0, version.Keywords.GetProperty("minimum").GetInt32());
        Assert.IsTrue(core.TryGetConstraint(typeof(DeckView), null, out SchemaConstraint? required));
        Assert.AreEqual(5, required.Keywords.GetProperty("required").GetArrayLength());
        Assert.IsFalse(core.TryGetDefinition(typeof(string), out _));
        Assert.IsFalse(core.TryGetDefinition("missing", out _));
        Assert.IsFalse(core.TryGetConstraint(typeof(DeckView), "missing", out _));
    }

    [TestMethod]
    public void Core_EveryReferenceOfADefinitionIsDefined()
    {
        foreach (SharedSchemaDefinition definition in SchemaConstraints.Core.Definitions)
        {
            foreach (string reference in definition.References)
            {
                Assert.IsTrue(SchemaConstraints.Core.TryGetDefinition(reference, out _), definition.Name + " -> " + reference);
            }
        }
    }

    [TestMethod]
    public void Empty_HasNothing()
    {
        Assert.IsEmpty(SchemaConstraints.Empty.Definitions);
        Assert.IsEmpty(SchemaConstraints.Empty.Constraints);
        Assert.IsEmpty(SchemaConstraints.Create(null, null).Definitions);
    }

    [TestMethod]
    public void Create_TwoDefinitionsForOneType_FailsAsAParallelGrammar()
    {
        var first = new SharedSchemaDefinition("lengthA", typeof(Marker), Simple);
        var second = new SharedSchemaDefinition("lengthB", typeof(Marker), Simple);

        ArgumentException exception = Assert.Throws<ArgumentException>(() => SchemaConstraints.Create([first, second], null));

        Assert.AreEqual(
            "The schema constraint tables do not combine:\n"
                + "The type Marker has two shared definitions, 'lengthA' and 'lengthB'; a shared type has one definition and one grammar (FR-AIX-211).",
            exception.Message);
    }

    [TestMethod]
    public void Create_TwoDefinitionsWithOneName_Fails()
    {
        var first = new SharedSchemaDefinition("length", typeof(Marker), Simple);
        var second = new SharedSchemaDefinition("length", typeof(OtherMarker), Simple);

        ArgumentException exception = Assert.Throws<ArgumentException>(() => SchemaConstraints.Create([first, second], null));

        Assert.AreEqual("The schema constraint tables do not combine:\nThe definition name 'length' is defined twice: for Marker and for OtherMarker.", exception.Message);
    }

    [TestMethod]
    public void Create_ADanglingReference_Fails()
    {
        var definition = new SharedSchemaDefinition("box", typeof(Marker), """{ "items": { "$ref": "#/$defs/missing" } }""");

        ArgumentException exception = Assert.Throws<ArgumentException>(() => SchemaConstraints.Create([definition], null));

        Assert.AreEqual("The schema constraint tables do not combine:\nThe definition 'box' refers to #/$defs/missing, which the table does not define.", exception.Message);
    }

    [TestMethod]
    public void Create_ReferencesBetweenDefinitionsAndToThemselves_Work()
    {
        var node = new SharedSchemaDefinition("tree", typeof(Marker), """{ "type": "object", "properties": { "kids": { "type": "array", "items": { "$ref": "#/$defs/tree" } }, "tag": { "$ref": "#/$defs/tag" } } }""");
        var tag = new SharedSchemaDefinition("tag", typeof(OtherMarker), Simple);

        var table = SchemaConstraints.Create([node, tag], null);

        CollectionAssert.AreEqual(s_treeReferences, node.References.ToArray());
        Assert.HasCount(2, table.Definitions);
    }

    [TestMethod]
    public void Create_TwoConstraintsForOneTarget_FailsAndOneForTheTypeAndOneForAPropertyDoNot()
    {
        var typeLevel = new SchemaConstraint(typeof(Marker), null, """{ "description": "a" }""");
        var again = new SchemaConstraint(typeof(Marker), null, """{ "description": "b" }""");
        var property = new SchemaConstraint(typeof(Marker), "name", """{ "maxLength": 5 }""");

        ArgumentException exception = Assert.Throws<ArgumentException>(() => SchemaConstraints.Create(null, [typeLevel, again]));
        var ok = SchemaConstraints.Create(null, [typeLevel, property]);

        Assert.AreEqual("The schema constraint tables do not combine:\nThe target 'Marker' has two constraints; give all its keywords in one.", exception.Message);
        Assert.HasCount(2, ok.Constraints);
        Assert.IsTrue(ok.TryGetConstraint(typeof(Marker), "name", out SchemaConstraint? found));
        Assert.AreEqual("Marker.name", found.ToString());
    }

    [TestMethod]
    public void Combine_JoinsTablesAndRejectsAChapterThatRedefinesASharedType()
    {
        var length = new SharedSchemaDefinition("length", typeof(Marker), """{ "type": [ "integer", "string" ] }""");
        var area = SchemaConstraints.Create([length], null);

        SchemaConstraints joined = SchemaConstraints.Core.Combine(area);
        ArgumentException duplicate = Assert.Throws<ArgumentException>(
            () => joined.Combine(SchemaConstraints.Create([new SharedSchemaDefinition("lengthToo", typeof(Marker), Simple)], null)));

        Assert.HasCount(10, joined.Definitions);
        Assert.IsTrue(joined.TryGetDefinition(typeof(Marker), out SharedSchemaDefinition? found));
        Assert.AreEqual("length", found.Name);
        Assert.Contains("The type Marker has two shared definitions, 'length' and 'lengthToo'", duplicate.Message);
        Assert.AreEqual("other", Assert.Throws<ArgumentNullException>(() => joined.Combine(null!)).ParamName);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("Length")]
    [DataRow("1length")]
    [DataRow("len-gth")]
    [DataRow("länge")]
    public void Definition_InvalidName_IsRejected(string name)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => new SharedSchemaDefinition(name, typeof(Marker), Simple));

        Assert.AreEqual("name", exception.ParamName);
    }

    [TestMethod]
    [DataRow("[]")]
    [DataRow("true")]
    [DataRow("{")]
    [DataRow("""{ "$id": "https://example.test/x" }""")]
    [DataRow("""{ "$schema": "https://json-schema.org/draft/2020-12/schema" }""")]
    [DataRow("""{ "$defs": { "a": {} } }""")]
    [DataRow("""{ "$dynamicRef": "#meta" }""")]
    [DataRow("""{ "$anchor": "a" }""")]
    [DataRow("""{ "properties": { "a": { "$ref": "other.schema.json" } } }""")]
    [DataRow("""{ "$ref": "#/properties/a" }""")]
    [DataRow("""{ "$ref": 3 }""")]
    [DataRow("""{ "items": [ { "$ref": "#/$defs/Bad" } ] }""")]
    public void Definition_InvalidSchema_IsRejected(string json)
    {
        _ = Assert.Throws<ArgumentException>(() => new SharedSchemaDefinition("box", typeof(Marker), json));
    }

    [TestMethod]
    public void Definition_TooDeeplyNested_IsRejected()
    {
        string deep = string.Concat(Enumerable.Repeat("{ \"not\": ", 40)) + "{}" + new string('}', 40);

        _ = Assert.Throws<ArgumentException>(() => new SharedSchemaDefinition("box", typeof(Marker), deep));
    }

    [TestMethod]
    public void Definition_NullArguments_AreRejected()
    {
        Assert.AreEqual("name", Assert.Throws<ArgumentNullException>(() => new SharedSchemaDefinition(null!, typeof(Marker), Simple)).ParamName);
        Assert.AreEqual("type", Assert.Throws<ArgumentNullException>(() => new SharedSchemaDefinition("box", null!, Simple)).ParamName);
        Assert.AreEqual("schemaJson", Assert.Throws<ArgumentNullException>(() => new SharedSchemaDefinition("box", typeof(Marker), null!)).ParamName);
    }

    [TestMethod]
    public void Definition_KeepsTheSchemaAfterTheSourceIsGone()
    {
        var definition = new SharedSchemaDefinition("box", typeof(Marker), """{ "type": "object", "title": "Box" }""");

        Assert.AreEqual("Box", definition.Schema.GetProperty("title").GetString());
        Assert.AreEqual("box", definition.ToString());
        Assert.AreEqual(JsonValueKind.Object, definition.Schema.ValueKind);
    }

    [TestMethod]
    public void Constraint_AllowsTheValidationKeywordsOnly()
    {
        var accepted = new SchemaConstraint(typeof(Marker), "n", """{ "type": "integer", "minimum": 0, "maximum": 9, "description": "d", "default": 1 }""");

        Assert.AreEqual(5, accepted.Keywords.EnumerateObject().Count());
        Assert.AreEqual("n", accepted.Property);
        Assert.AreEqual(typeof(Marker), accepted.Type);
        Assert.AreEqual("keywordsJson", Assert.Throws<ArgumentException>(() => new SchemaConstraint(typeof(Marker), "n", """{ "$ref": "#/$defs/x" }""")).ParamName);
        Assert.AreEqual("keywordsJson", Assert.Throws<ArgumentException>(() => new SchemaConstraint(typeof(Marker), "n", """{ "properties": {} }""")).ParamName);
        Assert.AreEqual("keywordsJson", Assert.Throws<ArgumentException>(() => new SchemaConstraint(typeof(Marker), "n", "{}")).ParamName);
        Assert.AreEqual("keywordsJson", Assert.Throws<ArgumentException>(() => new SchemaConstraint(typeof(Marker), "n", "[]")).ParamName);
        Assert.AreEqual("property", Assert.Throws<ArgumentException>(() => new SchemaConstraint(typeof(Marker), string.Empty, """{ "minimum": 1 }""")).ParamName);
        Assert.AreEqual("type", Assert.Throws<ArgumentNullException>(() => new SchemaConstraint(null!, null, """{ "minimum": 1 }""")).ParamName);
    }

    private sealed class Marker;

    private sealed class OtherMarker;
}
