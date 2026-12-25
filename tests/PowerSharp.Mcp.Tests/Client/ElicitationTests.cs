// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Ai;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Client;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-114")]
[Requirement("FR-AIS-011")]
public sealed class ElicitationTests
{
    private const string Delete = """{"ops":[{"op":"deleteSlide","slides":["slide#2"]}]}""";

    [TestMethod]
    [DataRow("""{"action":"accept","content":{"approve":true}}""", true)]
    [DataRow("""{"action":"accept","content":{"approve":false}}""", false)]
    [DataRow("""{"action":"accept"}""", false)]
    [DataRow("""{"action":"decline"}""", false)]
    [DataRow("""{"action":"cancel"}""", false)]
    public async Task DestructiveTool_AsksFirst_AndDoesWhatThePersonSays(string answer, bool isApplied)
    {
        await using TestClient client = Asking();
        _ = await client.BuildAsync();
        JsonElement question = await client.CallAsync("apply_operations", Delete);
        Assert.AreEqual("input_required", question.GetProperty("resultType").GetString());
        JsonElement request = question.GetProperty("inputRequests").GetProperty("approval");
        Assert.AreEqual("elicitation/create", request.GetProperty("method").GetString());
        JsonElement form = request.GetProperty("params");
        Assert.AreEqual("form", form.GetProperty("mode").GetString());
        Assert.Contains("deleteSlide", form.GetProperty("message").GetString()!);
        Assert.AreEqual("boolean", form.GetProperty("requestedSchema").GetProperty("properties").GetProperty("approve").GetProperty("type").GetString());
        Assert.AreEqual(2, await SlidesAsync(client));

        JsonElement result = await RetryAsync(client, "apply_operations", Delete, question, "approval", answer);
        Assert.AreEqual(isApplied ? 1 : 2, await SlidesAsync(client));
        Assert.AreEqual(!isApplied, result.TryGetProperty("isError", out JsonElement failed) && failed.GetBoolean(), result.ToString());
        if (!isApplied)
        {
            Assert.Contains("PSA3901", TestClient.TextOf(result));
        }
    }

    [TestMethod]
    public async Task Request_WithoutTheCapability_AsksTheHandlerOfTheHost()
    {
        var handler = new Recorder();
        foreach (string capabilities in new[] { "{}", """{"elicitation":{"url":{}}}""", """{"sampling":{},"roots":{}}""" })
        {
            await using var client = new TestClient(new PowerSharpMcpServer(new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { Approval = handler } })) { Capabilities = capabilities };
            _ = await client.BuildAsync();
            int before = handler.Count;
            _ = await client.UseAsync("apply_operations", Delete);
            Assert.AreEqual(before + 1, handler.Count, capabilities);
            Assert.IsEmpty(await client.NotificationsSoFarAsync());
        }
    }

    [TestMethod]
    public async Task Request_WithTheCapability_AsksThePersonAndNotTheHandler()
    {
        var handler = new Recorder();
        await using TestClient client = Asking(new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { Approval = handler } });
        _ = await client.BuildAsync();
        Assert.AreEqual("input_required", (await client.CallAsync("apply_operations", Delete)).GetProperty("resultType").GetString());
        Assert.AreEqual(0, handler.Count);
    }

    [TestMethod]
    public async Task HarmlessOrInvalidCalls_AskNobody()
    {
        await using TestClient client = Asking();
        _ = await client.BuildAsync();
        _ = await client.UseAsync("apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide#2"]}],"dryRun":true}""");
        Assert.AreEqual("complete", (await client.CallAsync("apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide#9"]}]}""")).GetProperty("resultType").GetString());
        _ = await client.UseAsync("describe_presentation");
    }

    [TestMethod]
    public async Task MissingArgument_IsAskedFor()
    {
        await using TestClient client = Asking();
        _ = await client.BuildAsync();
        JsonElement question = await client.CallAsync("describe_slide");
        Assert.AreEqual("input_required", question.GetProperty("resultType").GetString());
        JsonElement schema = question.GetProperty("inputRequests").GetProperty("arguments").GetProperty("params").GetProperty("requestedSchema");
        Assert.AreEqual("string", schema.GetProperty("properties").GetProperty("slide").GetProperty("type").GetString());
        Assert.AreEqual("slide", schema.GetProperty("required")[0].GetString());

        JsonElement result = await RetryAsync(client, "describe_slide", "{}", question, "arguments", """{"action":"accept","content":{"slide":"slide#2","deck":"deck-0"}}""");
        Assert.Contains("Goals", TestClient.TextOf(result));

        JsonElement again = await client.CallAsync("describe_slide");
        JsonElement refused = await RetryAsync(client, "describe_slide", "{}", again, "arguments", """{"action":"decline"}""");
        Assert.Contains("PSA3901", TestClient.TextOf(refused));
    }

    [TestMethod]
    public async Task MissingArgument_AndThenAnApproval_AreTwoRounds()
    {
        using var folder = new TestFolder();
        await File.WriteAllTextAsync(folder.File("old.pptx"), "old");
        await using TestClient client = Asking(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        _ = await client.BuildAsync();
        const string Arguments = """{"overwrite":true}""";
        JsonElement first = await client.CallAsync("save_presentation", Arguments);
        JsonElement second = await RetryAsync(client, "save_presentation", Arguments, first, "arguments", """{"action":"accept","content":{"path":"old.pptx"}}""");
        Assert.AreEqual("input_required", second.GetProperty("resultType").GetString(), second.ToString());
        Assert.Contains("old.pptx", second.GetProperty("inputRequests").GetProperty("approval").GetProperty("params").GetProperty("message").GetString()!);
        Assert.AreEqual("old", await File.ReadAllTextAsync(folder.File("old.pptx")));
        JsonElement saved = await RetryAsync(client, "save_presentation", Arguments, second, "approval", """{"action":"accept","content":{"approve":true}}""");
        Assert.IsTrue(saved.GetProperty("structuredContent").GetProperty("replaced").GetBoolean());
    }

    [TestMethod]
    public async Task MissingArgument_WithoutTheCapability_IsAnErrorForTheModel()
    {
        await using var client = TestClient.Create();
        _ = await client.BuildAsync();
        _ = await client.FailAsync("describe_slide", "{}", "PSA3805");
    }

    [TestMethod]
    public async Task Tools_NeverAskForSecrets()
    {
        // No tool takes one today. This keeps a later one from being asked for in a form.
        await using var client = TestClient.Create();
        foreach (JsonElement tool in (await client.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray())
        {
            foreach (JsonProperty property in tool.GetProperty("inputSchema").GetProperty("properties").EnumerateObject())
            {
                Assert.IsFalse(property.Name.Contains("password", StringComparison.OrdinalIgnoreCase) || property.Name.EndsWith("token", StringComparison.OrdinalIgnoreCase), property.Name);
            }
        }

        var protector = new PowerSharp.Mcp.Client.RequestStateProtector(TimeProvider.System);
        var handler = new PowerSharp.Mcp.Client.ElicitationApprovalHandler(protector, new PowerSharp.Mcp.Client.ProposalStore(TimeProvider.System), new PowerSharp.Mcp.Hosting.McpCaller("p", "2026-07-28") { CanElicit = true }, "t", new Dictionary<string, JsonElement>());
        foreach (string name in new[] { "password", "apiKey", "access_token", "clientSecret" })
        {
            var schema = JsonElement.Parse("{\"properties\":{\"" + name + "\":{\"type\":\"string\"}},\"required\":[\"" + name + "\"]}");
            Assert.IsEmpty(handler.Complete(new Dictionary<string, JsonElement>(), schema), name);
        }
    }

    internal static TestClient Asking(PowerSharpMcpServerOptions? options = null)
    {
        return new TestClient(new PowerSharpMcpServer(options)) { Capabilities = """{"elicitation":{"form":{}}}""" };
    }

    internal static Task<JsonElement> RetryAsync(TestClient client, string tool, string arguments, JsonElement question, string key, string answer)
    {
        return client.RequestAsync("tools/call", Retry(tool, arguments, question.GetProperty("requestState").GetString()!, key, answer));
    }

    internal static string Retry(string tool, string arguments, string state, string key, string answer)
    {
        return "\"name\":\"" + tool + "\",\"arguments\":" + arguments + ",\"requestState\":" + JsonSerializer.Serialize(state) + ",\"inputResponses\":{\"" + key + "\":" + answer + "}";
    }

    internal static async Task<int> SlidesAsync(TestClient client)
    {
        return (await client.UseAsync("list_open_presentations")).GetProperty("decks")[0].GetProperty("slideCount").GetInt32();
    }

    private sealed class Recorder : IApprovalHandler
    {
        internal int Count { get; private set; }

        public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            Count++;
            return ValueTask.FromResult(ApprovalDecision.Approved);
        }
    }
}
