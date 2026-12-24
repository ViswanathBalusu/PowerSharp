// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.AgUi.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-201")]
[Requirement("FR-AGT-504")]
public sealed class RunAgentInputReaderTests
{
    private const string Prefix = "Fixtures.rejected/";

    public static IEnumerable<string> Rejected => typeof(RunAgentInputReaderTests).Assembly.GetManifestResourceNames()
        .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal))
        .Select(name => name[Prefix.Length..])
        .Order(StringComparer.Ordinal);

    [TestMethod]
    [DynamicData(nameof(Rejected))]
    public async Task Request_ThatIsWrong_IsAnHttpErrorAndLeavesNothing(string name)
    {
        var fixture = JsonElement.Parse(SpecSchema.ReadFixture(Prefix + name));
        string body = fixture.TryGetProperty("text", out JsonElement text) ? text.GetString()! : fixture.GetProperty("body").GetRawText();
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript());
        JsonElement problem = await test.RefuseAsync(body, (HttpStatusCode)fixture.GetProperty("status").GetInt32(), fixture.GetProperty("code").GetString());
        if (fixture.GetProperty("pointer").GetString() is { Length: > 0 } pointer)
        {
            Assert.AreEqual(pointer, problem.GetProperty("pointer").GetString());
        }

        Assert.HasCount(1, await test.Host.Workspaces.ListAsync(AgUiTest.Ann), "No workspace is left behind.");
        Assert.IsEmpty(await test.Host.Threads.ListAsync(AgUiTest.Ann, test.Workspace));
    }

    [TestMethod]
    public void Members_ThatTheProtocolDoesNotDefine_AreIgnored()
    {
        RunAgentInput input = Read("""
            {
              "threadId": "t", "runId": "r", "protocolVersion": "1.7", "later": null, "state": 7,
              "messages": [
                { "id": "a", "role": "user", "later": [], "content": [
                  { "type": "text", "text": "Hi", "later": 1 },
                  { "type": "hologram", "shape": {} },
                  { "type": "image", "source": { "type": "data", "value": "AA==", "mimeType": "image/png" } },
                  { "type": "document", "source": { "type": "file", "value": "elsewhere", "provider": "other" } },
                  { "type": "document", "source": { "type": "file", "value": "upload-1", "provider": "powersharp" } } ] },
                { "id": "b", "role": "prophet" },
                { "id": "c", "role": "reasoning", "content": "Hm" },
                { "id": "d", "role": "activity", "activityType": "x", "content": {} },
                { "id": "e", "role": "assistant" } ],
              "forwardedProps": { "other": null, "powersharp": { "later": true } }
            }
            """);
        CollectionAssert.AreEqual((string[])["a", "b", "e"], input.Messages.Select(message => message.Id).ToArray());
        CollectionAssert.AreEqual((UserInput[])[new TextInput("Hi"), new UploadInput("upload-1")], input.Messages[0].Content.ToArray());
        Assert.IsNull(input.Client);
        Assert.IsNull(input.WorkspaceId);
        Assert.IsEmpty(input.Resume);
    }

    [TestMethod]
    [DataRow("1.0")]
    [DataRow("1.12")]
    [DataRow("banana")]
    [DataRow("")]
    public void Version_OfTheSameMajorOrUnreadable_IsServed(string version)
    {
        Assert.AreEqual("t", Read($$"""{"threadId":"t","runId":"r","messages":[],"protocolVersion":"{{version}}"}""").ThreadId);
    }

    [TestMethod]
    [DataRow(null, true)]
    [DataRow("text/event-stream", true)]
    [DataRow("application/json, text/event-stream;q=0.1", true)]
    [DataRow("text/*", true)]
    [DataRow("*/*", true)]
    [DataRow("application/json", false)]
    [DataRow("application/vnd.ag-ui.event+proto", false)]
    [DataRow("text/event-stream;q=0, */*", false)]
    [DataRow("nonsense", false)]
    public async Task Accept_WithoutTheEventStream_Is406(string? accept, bool isServed)
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript().Respond("Hello."));
        using HttpResponseMessage response = await test.SendAsync(test.Input("Hi").ToJsonString(), AgUiTest.Ann, accept);
        if (isServed)
        {
            Assert.AreEqual("success", AgUiStream.Read(await response.Content.ReadAsStringAsync(), AgUiTest.Thread, "client-run-1").Outcome);
        }
        else
        {
            _ = await AgUiTest.ReadProblemAsync(response, HttpStatusCode.NotAcceptable);
        }
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("text/plain")]
    [DataRow("application/x-www-form-urlencoded")]
    public async Task Body_ThatIsNotSentAsJson_Is415(string? contentType)
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript());
        using HttpResponseMessage response = await test.SendAsync(test.Input("Hi").ToJsonString(), AgUiTest.Ann, contentType: contentType);
        _ = await AgUiTest.ReadProblemAsync(response, HttpStatusCode.UnsupportedMediaType);
    }

    [TestMethod]
    public async Task Request_OverALimit_Is413()
    {
        AgentHostLimits limits = AgentHostLimits.Default with { MaxRequestBytes = 20_000, MaxRequestMessages = 3, MaxClientContextBytes = 100, MaxJsonDepth = 16 };
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript(), options => options with { Limits = limits });
        JsonObject input = test.Input(new string('a', 20_000));
        _ = await test.RefuseAsync(input.ToJsonString(), HttpStatusCode.RequestEntityTooLarge, "PSA4110");

        input = test.Input("Hi");
        for (int i = 0; i < 3; i++)
        {
            input["messages"]!.AsArray().Add(AgUiTest.User("more-" + i, "Hi"));
        }

        JsonElement problem = await test.RefuseAsync(input.ToJsonString(), HttpStatusCode.RequestEntityTooLarge, "PSA4110");
        Assert.AreEqual("/messages", problem.GetProperty("pointer").GetString());

        input = test.Input("Hi");
        input["context"] = new JsonArray(new JsonObject { ["description"] = new string('ä', 25), ["value"] = new string('b', 51) });
        problem = await test.RefuseAsync(input.ToJsonString(), HttpStatusCode.RequestEntityTooLarge, "PSA4110");
        Assert.AreEqual("/context", problem.GetProperty("pointer").GetString());

        input = test.Input("Hi");
        input["state"] = JsonNode.Parse(new string('[', 16) + new string(']', 16));
        _ = await test.RefuseAsync(input.ToJsonString(), HttpStatusCode.RequestEntityTooLarge, "PSA4110");
        Assert.IsEmpty(await test.Host.Threads.ListAsync(AgUiTest.Ann, test.Workspace));
    }

    [TestMethod]
    [Requirement("FR-AGT-220")]
    public async Task Context_ReachesTheModelAsData()
    {
        ChatScript script = new ChatScript().Turn(turn => turn
            .Expect("The context is in the data and in no instruction", request =>
                request.Messages.Any(message => message.Role == Microsoft.Extensions.AI.ChatRole.User && message.Text.Contains("The page of the app", StringComparison.Ordinal))
                && !request.Messages.Any(message => message.Role == Microsoft.Extensions.AI.ChatRole.System && message.Text.Contains("The page of the app", StringComparison.Ordinal))
                && request.Options?.Instructions?.Contains("The page of the app", StringComparison.Ordinal) != true)
            .Respond("Hello."));
        await using AgUiTest test = await AgUiTest.CreateAsync(script);
        JsonObject input = test.Input("Hi");
        input["context"] = new JsonArray(new JsonObject { ["description"] = "The page of the app", ["value"] = "Pricing" });
        AgUiStream stream = await test.StreamAsync(input);
        Assert.IsEmpty(test.Kit.Failures, string.Join('\n', test.Kit.Failures));
        Assert.AreEqual("success", stream.Outcome);
    }

    private static RunAgentInput Read(string json)
    {
        return RunAgentInputReader.Read(new JsonInputGuard(AgentHostLimits.Default).Parse(Encoding.UTF8.GetBytes(json)), AgentHostLimits.Default);
    }
}
