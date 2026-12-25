// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Ai.TestKit;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Hosting;

/// <summary>The model that the feature tools run on (FR-AIS-113, T39.04.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-113")]
public sealed class ModelSourceTests
{
    private const string Name = "ask_the_model";

    // A stand-in for the feature tools: it asks the configured model and gives its answer.
    private static readonly FeatureTool s_feature = new(
        Name,
        static (model, _) => AIFunctionFactory.Create(
            async (string question) => (await model.Client.GetResponseAsync(question)).Text,
            new AIFunctionFactoryOptions { Name = Name, Description = "Asks the model of the server." }));

    [TestMethod]
    public async Task ToolsList_WithoutAModel_HasNoFeatureTool_AndACallExplainsHowToConfigureOne()
    {
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { FeatureTools = [s_feature] });

        JsonElement tools = (await client.RequestAsync("tools/list")).GetProperty("tools");
        JsonElement error = await client.FailAsync(Name, """{"question":"Why?"}""", "PSA3903");

        Assert.DoesNotContain(Name, tools.EnumerateArray().Select(static tool => tool.GetProperty("name").GetString()).ToArray());
        StringAssert.Contains(error.GetProperty("hint").GetString(), "UseModel");
    }

    [TestMethod]
    public async Task ToolsList_WithAModel_HasTheFeatureTool_WhichRunsOnThatModelAndSendsNoSamplingRequest()
    {
        using ScriptedChatClient model = new ChatScript().Respond("Because.").CreateClient();
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { FeatureTools = [s_feature], Model = new McpModelOptions { Client = model } });

        JsonElement tools = (await client.RequestAsync("tools/list")).GetProperty("tools");
        JsonElement result = await client.CallAsync(Name, """{"question":"Why?"}""");

        CollectionAssert.Contains(tools.EnumerateArray().Select(static tool => tool.GetProperty("name").GetString()).ToArray(), Name);
        Assert.AreEqual("Because.", TestClient.TextOf(result));
        model.VerifyAllConsumed();

        // Whatever the server sent besides its answers is here; a sampling request would have a method.
        Assert.IsEmpty(await client.NotificationsSoFarAsync());
    }

    [TestMethod]
    public async Task Call_UnknownNameWithoutAModel_IsStillAProtocolError()
    {
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { FeatureTools = [s_feature] });

        _ = await client.ErrorAsync("tools/call", "\"name\":\"no_such_tool\",\"arguments\":{}", -32602);
    }
}
