// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Smoke.Scenarios.Steps;

/// <summary>
/// The <c>operations</c> step (T38.03.02, FR-AIX-131, NFR-AIX-003): an operation registry built from a module with a source-generated
/// context reads and writes its operations polymorphically on <c>op</c>, which must work in a NativeAOT image with full trimming, where
/// reflection-based serialization is not available; an unknown <c>op</c> gives <c>PSA3807</c> with the closest names.
/// </summary>
internal static class OperationSteps
{
    private const string Batch = """[{"op":"smokeSetTitle","title":"Plan","id":"1"},{"as":"d","op":"smokeReadDeck"}]""";

    private const string Written = """[{"op":"smokeSetTitle","title":"Plan","id":"1"},{"op":"smokeReadDeck","as":"d"}]""";

    /// <summary>Creates the step.</summary>
    /// <returns>The step.</returns>
    internal static SmokeStep Create()
    {
        return new SmokeStep("operations", Run);
    }

    private static void Run(ISmokeHost host)
    {
        OperationRegistry registry = new OperationRegistryBuilder().Add(new SmokeOperationModule()).Build();
        SmokeFailureException.ThrowUnless(registry.Count == 2, "The registry of the smoke module does not have its two operations.");

        IReadOnlyList<DeckOperation>? operations = JsonSerializer.Deserialize(Batch, registry.OperationListTypeInfo);
        SmokeFailureException.ThrowUnless(operations is { Count: 2 }, "The smoke batch did not read as two operations.");
        SmokeFailureException.ThrowUnless(
            operations![0] is SmokeSetTitleOperation { Title: "Plan", Id: "1", As: null },
            "The first operation did not read as smokeSetTitle with title 'Plan' and id '1'.");
        SmokeFailureException.ThrowUnless(
            operations[1] is SmokeReadDeckOperation { As: "d", Id: null },
            "The second operation did not read as smokeReadDeck with alias 'd'.");
        SmokeFailureException.ThrowUnless(
            ReferenceEquals(registry.GetDescriptor(operations[1]), registry.Operations[0]),
            "The registry did not dispatch smokeReadDeck to its descriptor.");

        string json = JsonSerializer.Serialize(operations, registry.OperationListTypeInfo);
        SmokeFailureException.ThrowUnless(json == Written, "The smoke batch was written as " + json + ".");

        SmokeFailureException.ThrowUnless(!registry.TryGetDescriptor("smokeSetTitel", out _), "An unknown op was found in the registry.");
        UnknownOperationError error = registry.GetUnknownOperationError("smokeSetTitel");
        SmokeFailureException.ThrowUnless(
            error.Code == "PSA3807" && error.Expected.Count == 2 && error.Expected[0] == "smokeSetTitle",
            "The unknown op did not give PSA3807 with smokeSetTitle first: " + error.Message);
    }
}

/// <summary>An operation of the smoke module with one parameter.</summary>
internal sealed record SmokeSetTitleOperation() : DeckOperation("smokeSetTitle")
{
    /// <summary>Gets the title.</summary>
    public string Title { get; init; } = string.Empty;
}

/// <summary>A read-only operation of the smoke module.</summary>
internal sealed record SmokeReadDeckOperation() : DeckOperation("smokeReadDeck");

/// <summary>The module of the smoke operations, registered explicitly.</summary>
internal sealed class SmokeOperationModule : IOperationModule
{
    private static readonly OperationDescriptor[] s_operations =
    [
        new OperationDescriptor<SmokeSetTitleOperation>(
            "smokeSetTitle",
            "Text",
            OperationFlags.Idempotent,
            SmokeOperationJsonContext.Default.SmokeSetTitleOperation,
            Schema,
            static (_, _) => { },
            static (_, _) => { }),
        new OperationDescriptor<SmokeReadDeckOperation>(
            "smokeReadDeck",
            "Deck",
            OperationFlags.ReadOnly | OperationFlags.Idempotent,
            SmokeOperationJsonContext.Default.SmokeReadDeckOperation,
            Schema,
            static (_, _) => { },
            static (_, _) => { }),
    ];

    public string Name => "PowerSharp.Smoke";

    public IReadOnlyList<OperationDescriptor> Operations => s_operations;

    private static JsonElement Schema()
    {
        return JsonElement.Parse("""{"type":"object"}""");
    }
}

/// <summary>The source-generated context of the smoke operations.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SmokeSetTitleOperation))]
[JsonSerializable(typeof(SmokeReadDeckOperation))]
internal sealed partial class SmokeOperationJsonContext : JsonSerializerContext;
