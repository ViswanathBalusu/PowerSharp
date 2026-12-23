// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>The JSON form <c>LineSpecJson</c> (T10.16.02 to T10.16.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-402")]
public sealed class LineSpecJsonTests
{
    [TestMethod]
    [DataRow("\"none\"")]
    [DataRow("\"inherit\"")]
    [DataRow("""{"width":"1pt","dash":[4,2]}""")]
    public void TheValue_IsReadAsWritten_AndTheSchemaNamesTheDefinition(string json)
    {
        string batch = Formatting.FormatOps.Batch("{ \"op\": \"setLine\", \"targets\": [ \"@S\" ], \"line\": " + json + " }");
        DeckOperation operation = Formatting.FormatOps.Read("{ \"op\": \"setLine\", \"targets\": [ \"@S\" ], \"line\": " + json + " }")[0];

        using var document = JsonDocument.Parse(batch);
        JsonElement expected = document.RootElement.GetProperty("ops")[0].GetProperty("line");
        LineSpecJson value = ((PowerSharp.AgentInterface.Operations.Formatting.SetLineOperation)operation).Line;
        Assert.IsTrue(JsonElement.DeepEquals(expected, value.Value));
        Assert.IsTrue(OperationRegistry.Core.TryGetDescriptor("setLine", out OperationDescriptor? descriptor));
        StringAssert.Contains(descriptor.GetSchema().GetRawText(), "lineSpec", System.StringComparison.Ordinal);
    }
}
