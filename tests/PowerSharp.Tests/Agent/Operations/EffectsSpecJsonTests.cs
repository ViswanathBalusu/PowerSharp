// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>The JSON form <c>EffectsSpecJson</c> (T10.16.02 to T10.16.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-403")]
public sealed class EffectsSpecJsonTests
{
    [TestMethod]
    [DataRow("\"none\"")]
    [DataRow("\"inherit\"")]
    [DataRow("""{"glow":null,"blur":{"radius":12700}}""")]
    public void TheValue_IsReadAsWritten_AndTheSchemaNamesTheDefinition(string json)
    {
        string batch = Formatting.FormatOps.Batch("{ \"op\": \"setEffects\", \"targets\": [ \"@S\" ], \"effects\": " + json + " }");
        DeckOperation operation = Formatting.FormatOps.Read("{ \"op\": \"setEffects\", \"targets\": [ \"@S\" ], \"effects\": " + json + " }")[0];

        using var document = JsonDocument.Parse(batch);
        JsonElement expected = document.RootElement.GetProperty("ops")[0].GetProperty("effects");
        EffectsSpecJson value = ((PowerSharp.AgentInterface.Operations.Formatting.SetEffectsOperation)operation).Effects;
        Assert.IsTrue(JsonElement.DeepEquals(expected, value.Value));
        Assert.IsTrue(OperationRegistry.Core.TryGetDescriptor("setEffects", out OperationDescriptor? descriptor));
        StringAssert.Contains(descriptor.GetSchema().GetRawText(), "effectsSpec", System.StringComparison.Ordinal);
    }
}
