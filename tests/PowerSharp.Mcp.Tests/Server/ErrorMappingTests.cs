// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Server;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-118")]
public sealed class ErrorMappingTests
{
    [TestMethod]
    public async Task Call_MistakesOfTheModel_AreResultsWithTheErrorJson()
    {
        await using var client = TestClient.Create();
        _ = await client.FailAsync("describe_presentation", "{}", "PSA4010");
        _ = await client.BuildAsync();
        JsonElement error = await client.FailAsync("describe_slide", """{"slide":"slide:99999"}""", "PSA3803");
        Assert.AreEqual("/slide", error.GetProperty("jsonPointer").GetString());
        Assert.IsGreaterThan(0, error.GetProperty("hint").GetString()!.Length);
        error = await client.FailAsync("describe_slide", """{"slide":7}""", "PSA3805");
        Assert.AreEqual("/slide", error.GetProperty("jsonPointer").GetString());
        _ = await client.FailAsync("describe_slide", """{"slide":"slide#1","surprise":true}""", "PSA3805");
    }

    [TestMethod]
    public async Task Call_RejectedBatch_IsAnErrorWithItsReport()
    {
        await using var client = TestClient.Create();
        _ = await client.BuildAsync();
        JsonElement result = await client.CallAsync("apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide:99999"]}]}""");
        Assert.IsTrue(result.GetProperty("isError").GetBoolean());
        Assert.IsTrue(result.TryGetProperty("structuredContent", out JsonElement report), "The report has the form of the output schema.");
        Assert.Contains("PSA3803", report.ToString());
    }

    [TestMethod]
    [DataRow("\"name\":\"delete_all\",\"arguments\":{}")]
    [DataRow("\"arguments\":{}")]
    [DataRow("\"name\":\"Describe_Presentation\",\"arguments\":{}")]
    public async Task Call_ToolThatDoesNotExist_IsAProtocolError(string parameters)
    {
        await using var client = TestClient.Create();
        _ = await client.ErrorAsync("tools/call", parameters, -32602);
    }

    [TestMethod]
    [DataRow("tools/call", "\"name\":7,\"arguments\":{}")]
    [DataRow("tools/call", "\"name\":\"describe_slide\",\"arguments\":[1]")]
    [DataRow("prompts/get", "\"name\":null")]
    [DataRow("resources/read", "")]
    [DataRow("resources/read", "\"uri\":{}")]
    [DataRow("tools/list", "\"cursor\":7")]
    [DataRow("subscriptions/listen", "")]
    [DataRow("subscriptions/listen", "\"notifications\":7")]
    public async Task Request_ParametersOfTheWrongForm_AreInvalidParamsAndTheServerGoesOn(string method, string parameters)
    {
        await using var client = TestClient.Create();
        _ = await client.ErrorAsync(method, parameters, -32602);
        _ = await client.RequestAsync("tools/list");
    }
}
