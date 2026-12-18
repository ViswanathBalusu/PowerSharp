// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>
/// The schema-validation stage (T38.03.04, FR-AIX-135): every operation of a batch is checked against the schema of its descriptor and
/// each violation becomes an error under <c>/ops/{index}</c> with <c>PSA3805</c> or <c>PSA3806</c>. The pointers and codes below are
/// written by hand from the schemas and requests.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-135")]
public sealed class SchemaStageTests
{
    private static readonly OperationRegistry s_registry = new OperationRegistryBuilder().Add(new SchemaStageModule()).Build();

    // ------------------------------------------------------------------ typed operations

    [TestMethod]
    public void Validate_ValidBatch_HasNoErrors()
    {
        SchemaStageResult result = SchemaStage.Validate(
            [new ResizeStageOperation { Width = 10, Name = "ok", Tags = ["a"] }, new RenameStageOperation { Title = "Q3", Id = "1", As = "t" }],
            s_registry);

        Assert.IsTrue(result.IsValid, Summarize(result));
        Assert.IsFalse(result.HasMoreErrors);
    }

    [TestMethod]
    public void Validate_Violations_AreErrorsUnderTheOperationsIndex()
    {
        SchemaStageResult result = SchemaStage.Validate(
            [
                new ResizeStageOperation { Width = 10 },
                new ResizeStageOperation { Width = -5, Name = "toolong", Tags = ["a", string.Empty, "c"] },
                new RenameStageOperation { Title = "x" },
            ],
            s_registry);

        Assert.IsFalse(result.IsValid);
        Assert.AreEqual(
            "PSA3806 1 /ops/1/width|PSA3806 1 /ops/1/name|PSA3806 1 /ops/1/tags|PSA3806 1 /ops/1/tags/1",
            Summarize(result));
        ValidationError width = result.Errors[0];
        Assert.AreEqual("The value -5 at /ops/1/width is out of range; it must be at least 0 and at most 1000.", width.Message);
        AssertSequence(width.Expected, "0..1000");
        Assert.AreEqual("-5", width.Found);
        Assert.IsNull(width.Target);
        Assert.IsNotNull(width.Hint);
    }

    [TestMethod]
    public void Validate_NestedViolations_KeepTheirPointersBelowTheOperation()
    {
        SchemaStageResult result = SchemaStage.Validate(
            [new ResizeStageOperation { Width = 1, Tags = ["a", string.Empty], Mode = "stretch" }],
            s_registry);

        Assert.AreEqual("PSA3805 0 /ops/0/mode|PSA3806 0 /ops/0/tags/1", Summarize(result));
        AssertSequence(result.Errors[0].Expected, "fit", "fill");
        Assert.AreEqual("stretch", result.Errors[0].Found);
    }

    [TestMethod]
    public void Validate_EmptyBatch_IsValid()
    {
        Assert.IsTrue(SchemaStage.Validate([], s_registry).IsValid);
    }

    [TestMethod]
    public void Validate_MoreThanTheLimit_ListsTheFirstOnesAndSaysThereAreMore()
    {
        DeckOperation[] batch = [.. Enumerable.Range(0, 150).Select(static _ => (DeckOperation)new ResizeStageOperation { Width = -1 })];

        SchemaStageResult result = SchemaStage.Validate(batch, s_registry);

        Assert.HasCount(SchemaStage.MaxErrors, result.Errors);
        Assert.IsTrue(result.HasMoreErrors);
        Assert.AreEqual("/ops/0/width", result.Errors[0].JsonPointer);
        Assert.AreEqual("/ops/99/width", result.Errors[99].JsonPointer);
    }

    [TestMethod]
    public void Validate_UnregisteredOperationOrNullItem_IsAnArgumentError()
    {
        Assert.Throws<ArgumentException>(() => SchemaStage.Validate([new SetTitleOperation()], s_registry));
        Assert.Throws<ArgumentException>(() => SchemaStage.Validate([null!], s_registry));
        Assert.Throws<ArgumentNullException>(() => SchemaStage.Validate(null!, s_registry));
        Assert.Throws<ArgumentNullException>(() => SchemaStage.Validate([], null!));
    }

    [TestMethod]
    public void Validate_SchemaTheValidatorRefuses_IsAModuleDefectThatNamesTheOperation()
    {
        OperationRegistry registry = new OperationRegistryBuilder().Add(new BrokenSchemaModule()).Build();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => SchemaStage.Validate([new BrokenStageOperation()], registry));

        Assert.Contains("The schema of operation 'broken' cannot be used to validate requests", exception.Message);
        Assert.Contains("allOf", exception.Message);
        Assert.IsInstanceOfType<ArgumentException>(exception.InnerException);
    }

    // ------------------------------------------------------------------ JSON as the request has it

    [TestMethod]
    public void ValidateJson_ChecksEachOperationAndTheOpMember()
    {
        using var document = JsonDocument.Parse(
            """
            [
              { "op": "resize", "width": 5 },
              { "op": "resize", "width": "x" },
              { "op": "resise", "width": 5 },
              5,
              { "width": 1 },
              { "op": 4 },
              { "op": "resize", "width": 1, "colour": 2 },
              { "op": "rename", "title": "t", "width": 1 }
            ]
            """);

        SchemaStageResult result = SchemaStage.ValidateJson(document.RootElement, s_registry);

        Assert.AreEqual(
            "PSA3805 1 /ops/1/width|PSA3807 2 /ops/2/op|PSA3805 3 /ops/3|PSA3805 4 /ops/4/op|PSA3805 5 /ops/5/op|PSA3805 6 /ops/6/colour|PSA3805 7 /ops/7/width",
            Summarize(result));
        AssertSequence(result.Errors[1].Expected, "resize", "rename");
        Assert.AreEqual("resise", result.Errors[1].Found);
        Assert.AreEqual("The operation 'resise' is unknown. The closest known operations are 'resize' and 'rename'.", result.Errors[1].Message);
        Assert.AreEqual("The value at /ops/3 is a number; an object is expected.", result.Errors[2].Message);
        Assert.AreEqual("The operation at /ops/4 lacks the required member 'op'.", result.Errors[3].Message);
        Assert.AreEqual("The value at /ops/5/op is a number; a string is expected.", result.Errors[4].Message);
        Assert.AreEqual("colour", result.Errors[5].Found);
        Assert.StartsWith("The object at /ops/6 has no member 'colour'.", result.Errors[5].Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void ValidateJson_OpsThatIsNotAnArray_IsOneError()
    {
        using var document = JsonDocument.Parse("""{"a":1}""");

        SchemaStageResult result = SchemaStage.ValidateJson(document.RootElement, s_registry);

        Assert.AreEqual("PSA3805 -1 /ops", Summarize(result));
        Assert.AreEqual("The value at /ops is an object; an array is expected.", result.Errors[0].Message);
    }

    [TestMethod]
    public void TypedAndJsonForms_ReportTheSameViolationsForTheSameOperation()
    {
        using var document = JsonDocument.Parse("""[{"op":"resize","width":-5,"name":"toolong","tags":["a",""]}]""");

        SchemaStageResult fromJson = SchemaStage.ValidateJson(document.RootElement, s_registry);
        SchemaStageResult fromTyped = SchemaStage.Validate([new ResizeStageOperation { Width = -5, Name = "toolong", Tags = ["a", string.Empty] }], s_registry);

        Assert.AreEqual(Summarize(fromJson), Summarize(fromTyped));
        Assert.AreEqual(
            string.Join("|", fromJson.Errors.Select(static e => e.Message)),
            string.Join("|", fromTyped.Errors.Select(static e => e.Message)));
    }

    // ------------------------------------------------------------------ helpers

    private static void AssertSequence(IReadOnlyList<string> actual, params ReadOnlySpan<string> expected)
    {
        CollectionAssert.AreEqual(expected.ToArray(), actual.ToArray());
    }

    private static string Summarize(SchemaStageResult result)
    {
        return string.Join("|", result.Errors.Select(static e => e.Code + " " + e.OperationIndex + " " + e.JsonPointer));
    }
}

/// <summary>A fake operation with bounded members.</summary>
internal sealed record ResizeStageOperation() : DeckOperation("resize")
{
    /// <summary>Gets the width, 0 to 1,000.</summary>
    public int Width { get; init; }

    /// <summary>Gets the name, at most five characters.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the mode.</summary>
    public string Mode { get; init; } = "fit";

    /// <summary>Gets up to two non-empty tags.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];
}

/// <summary>A second fake operation, so that the <c>op</c> member has something to be mistaken for.</summary>
internal sealed record RenameStageOperation() : DeckOperation("rename")
{
    /// <summary>Gets the title.</summary>
    public string Title { get; init; } = string.Empty;
}

/// <summary>A fake operation whose schema uses a keyword that the validator refuses.</summary>
internal sealed record BrokenStageOperation() : DeckOperation("broken");

/// <summary>The module of the schema stage tests; the schemas are written the way the generator writes them.</summary>
internal sealed class SchemaStageModule : IOperationModule
{
    private static readonly OperationDescriptor[] s_operations =
    [
        new OperationDescriptor<ResizeStageOperation>(
            "resize",
            "Shapes",
            OperationFlags.None,
            SchemaStageJsonContext.Default.ResizeStageOperation,
            static () => JsonElement.Parse(
                """
                {
                  "type": "object", "additionalProperties": false, "required": ["op"],
                  "properties": {
                    "op": { "type": "string", "const": "resize" },
                    "id": { "type": "string" },
                    "as": { "type": "string" },
                    "width": { "type": "integer", "minimum": 0, "maximum": 1000 },
                    "name": { "type": "string", "maxLength": 5 },
                    "mode": { "enum": ["fit", "fill"] },
                    "tags": { "type": "array", "maxItems": 2, "items": { "type": "string", "minLength": 1 } }
                  }
                }
                """),
            static (_, _) => { },
            static (_, _) => { }),
        new OperationDescriptor<RenameStageOperation>(
            "rename",
            "Text",
            OperationFlags.None,
            SchemaStageJsonContext.Default.RenameStageOperation,
            static () => JsonElement.Parse(
                """
                {
                  "type": "object", "additionalProperties": false, "required": ["op"],
                  "properties": {
                    "op": { "type": "string", "const": "rename" },
                    "id": { "type": "string" },
                    "as": { "type": "string" },
                    "title": { "type": "string" }
                  }
                }
                """),
            static (_, _) => { },
            static (_, _) => { }),
    ];

    public string Name => "PowerSharp.Tests.SchemaStage";

    public IReadOnlyList<OperationDescriptor> Operations => s_operations;
}

/// <summary>The module of the operation with a schema that cannot be used.</summary>
internal sealed class BrokenSchemaModule : IOperationModule
{
    private static readonly OperationDescriptor[] s_operations =
    [
        new OperationDescriptor<BrokenStageOperation>(
            "broken",
            "Shapes",
            OperationFlags.None,
            SchemaStageJsonContext.Default.BrokenStageOperation,
            static () => JsonElement.Parse("""{"type":"object","allOf":[{"required":["op"]}]}"""),
            static (_, _) => { },
            static (_, _) => { }),
    ];

    public string Name => "PowerSharp.Tests.BrokenSchema";

    public IReadOnlyList<OperationDescriptor> Operations => s_operations;
}

/// <summary>The source-generated context of the schema stage test operations.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ResizeStageOperation))]
[JsonSerializable(typeof(RenameStageOperation))]
[JsonSerializable(typeof(BrokenStageOperation))]
internal sealed partial class SchemaStageJsonContext : JsonSerializerContext;
