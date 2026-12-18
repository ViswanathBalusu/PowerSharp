using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.SchemaGen.Tests;

/// <summary>A shared value type with a single definition in the test tables, standing for Bounds of spec 38 section 6.6.</summary>
internal sealed record TestBounds(double X, double Y, double Width, double Height);

/// <summary>A recursive type, so that the exporter writes a pointer into the document.</summary>
internal sealed record TestNode
{
    public required string Name { get; init; }

    public IReadOnlyList<TestNode>? Children { get; init; }
}

internal sealed record SetTitleOperation() : DeckOperation("setTitle")
{
    public required ElementRef Target { get; init; }

    public required string Text { get; init; }

    public int? Level { get; init; }

    public TestBounds? Frame { get; init; }
}

internal sealed record AddTreeOperation() : DeckOperation("addTree")
{
    public required TestNode Root { get; init; }
}

internal sealed record ReadDeckOperation() : DeckOperation("readDeck");

internal sealed record RemoveSlideOperation() : DeckOperation("removeSlide")
{
    public required ElementRef Slide { get; init; }
}

internal sealed record RivalSetTitleOperation() : DeckOperation("setTitle");

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SetTitleOperation))]
[JsonSerializable(typeof(AddTreeOperation))]
[JsonSerializable(typeof(ReadDeckOperation))]
[JsonSerializable(typeof(RemoveSlideOperation))]
[JsonSerializable(typeof(RivalSetTitleOperation))]
internal sealed partial class TestJsonContext : JsonSerializerContext;

internal sealed class TestModule(string name, params OperationDescriptor[] operations) : IOperationModule
{
    public string Name { get; } = name;

    public IReadOnlyList<OperationDescriptor> Operations { get; } = operations;

    /// <summary>The text module of the tests: <c>setTitle</c> and <c>addTree</c>.</summary>
    public static TestModule Text()
    {
        return new TestModule(
            "Tests.Text",
            Describe<SetTitleOperation>("setTitle", "Text", OperationFlags.Idempotent, TestJsonContext.Default.SetTitleOperation),
            Describe<AddTreeOperation>("addTree", "Text", OperationFlags.None, TestJsonContext.Default.AddTreeOperation));
    }

    /// <summary>The slide module of the tests: <c>readDeck</c> and <c>removeSlide</c>.</summary>
    public static TestModule Slides()
    {
        return new TestModule(
            "Tests.Slides",
            Describe<ReadDeckOperation>("readDeck", "Deck", OperationFlags.ReadOnly | OperationFlags.Idempotent, TestJsonContext.Default.ReadDeckOperation),
            Describe<RemoveSlideOperation>("removeSlide", "Slides", OperationFlags.Destructive, TestJsonContext.Default.RemoveSlideOperation));
    }

    /// <summary>A module that registers a second operation with the name <c>setTitle</c>.</summary>
    public static TestModule Rival()
    {
        return new TestModule(
            "Tests.Rival",
            Describe<RivalSetTitleOperation>("setTitle", "Text", OperationFlags.None, TestJsonContext.Default.RivalSetTitleOperation));
    }

    /// <summary>The constraint tables of the tests: the core table, the shared Bounds definition and two parameter constraints.</summary>
    public static SchemaConstraints Constraints()
    {
        var own = SchemaConstraints.Create(
            [
                new SharedSchemaDefinition(
                    "testBounds",
                    typeof(TestBounds),
                    """
                    {
                      "type": "object",
                      "required": [ "x", "y", "width", "height" ],
                      "properties": {
                        "x": { "type": "number" },
                        "y": { "type": "number" },
                        "width": { "type": "number", "minimum": 0 },
                        "height": { "type": "number", "minimum": 0 }
                      },
                      "additionalProperties": false
                    }
                    """),
            ],
            [
                new SchemaConstraint(typeof(SetTitleOperation), "text", """{ "maxLength": 200, "description": "The new title." }"""),
                new SchemaConstraint(typeof(SetTitleOperation), "level", """{ "minimum": 0, "maximum": 8 }"""),
                new SchemaConstraint(typeof(TestNode), null, """{ "description": "A node of a test tree." }"""),
            ]);
        return SchemaConstraints.Core.Combine(own);
    }

    private static OperationDescriptor<TOperation> Describe<TOperation>(
        string name,
        string group,
        OperationFlags flags,
        System.Text.Json.Serialization.Metadata.JsonTypeInfo<TOperation> typeInfo)
        where TOperation : DeckOperation
    {
        return new OperationDescriptor<TOperation>(
            name,
            group,
            flags,
            typeInfo,
            static () => JsonElement.Parse("""{"type":"object"}"""),
            static (_, _) => { },
            static (_, _) => { });
    }
}
