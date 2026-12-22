// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>A fake operation: it names the first slide, refuses the name <c>no</c> and fails on <c>boom</c>.</summary>
internal sealed record NameSlideOperation() : DeckOperation("nameSlide")
{
    public required string Name { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(NameSlideOperation))]
internal sealed partial class NameSlideJsonContext : JsonSerializerContext;

/// <summary>Tests of the typed-API bridge (T38.11.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-144")]
public sealed class TypedApiBridgeTests
{
    private static readonly OperationEngine s_engine = new(new OperationRegistryBuilder().Add(new Module()).Build());

    [TestMethod]
    public void Run_AppliesTheOperationThroughTheEngine()
    {
        var deck = new ShapeDeck();

        OperationResult result = TypedApiBridge.Run(deck.Presentation, new NameSlideOperation { Name = "Title" }, s_engine);

        Assert.AreEqual(OperationStatus.Applied, result.Status);
        Assert.AreEqual("Title", deck.Slide.Name);
        Assert.IsNotNull(deck.Presentation.History!.Undo());
        Assert.IsNull(deck.Slide.Name);
    }

    [TestMethod]
    public void Run_Rejected_ThrowsWithTheCode()
    {
        var deck = new ShapeDeck();

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(
            () => TypedApiBridge.Run(deck.Presentation, new NameSlideOperation { Name = "no" }, s_engine));

        StringAssert.StartsWith(error.Message, "PSA3806: ", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Run_UnexpectedException_IsRethrownAndNothingChanges()
    {
        var deck = new ShapeDeck();

        NotSupportedException error = Assert.ThrowsExactly<NotSupportedException>(
            () => TypedApiBridge.Run(deck.Presentation, new NameSlideOperation { Name = "boom" }, s_engine));

        Assert.AreEqual("boom", error.Message);
        Assert.IsNull(deck.Slide.Name);
    }

    private sealed class Module : IOperationModule
    {
        public string Name => "Test.NameSlide";

        public IReadOnlyList<OperationDescriptor> Operations { get; } =
        [
            new OperationDescriptor<NameSlideOperation>(
                "nameSlide", "Slides", OperationFlags.None, NameSlideJsonContext.Default.NameSlideOperation,
                static () => JsonElement.Parse("""{ "type": "object" }"""),
                static (operation, context) =>
                {
                    if (operation.Name == "no")
                    {
                        context.Report(PsaCodes.ValueOutOfRange, "/name", "Refused.");
                    }
                },
                static (operation, context) =>
                {
                    context.Presentation.Slides[0].Name = operation.Name;
                    if (operation.Name == "boom")
                    {
                        throw new NotSupportedException("boom");
                    }
                }),
        ];
    }
}
