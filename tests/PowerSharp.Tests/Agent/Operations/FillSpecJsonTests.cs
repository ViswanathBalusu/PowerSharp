// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>The JSON form <c>FillSpecJson</c> (T10.16.02 to T10.16.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-401")]
public sealed class FillSpecJsonTests
{
    [TestMethod]
    [DataRow("\"none\"")]
    [DataRow("\"inherit\"")]
    [DataRow("""{"type":"pattern","preset":"cross"}""")]
    public void TheValue_IsReadAsWritten_AndTheSchemaNamesTheDefinition(string json)
    {
        string batch = Formatting.FormatOps.Batch("{ \"op\": \"setFill\", \"targets\": [ \"@S\" ], \"fill\": " + json + " }");
        DeckOperation operation = Formatting.FormatOps.Read("{ \"op\": \"setFill\", \"targets\": [ \"@S\" ], \"fill\": " + json + " }")[0];

        using var document = JsonDocument.Parse(batch);
        JsonElement expected = document.RootElement.GetProperty("ops")[0].GetProperty("fill");
        FillSpecJson value = ((PowerSharp.AgentInterface.Operations.Formatting.SetFillOperation)operation).Fill;
        Assert.IsTrue(JsonElement.DeepEquals(expected, value.Value));
        Assert.IsTrue(OperationRegistry.Core.TryGetDescriptor("setFill", out OperationDescriptor? descriptor));
        StringAssert.Contains(descriptor.GetSchema().GetRawText(), "fillSpec", System.StringComparison.Ordinal);
    }
}
