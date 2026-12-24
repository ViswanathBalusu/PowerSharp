// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.AgUi.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-203")]
[Requirement("FR-AGT-204")]
public sealed class SegmentTests
{
    [TestMethod]
    public async Task UnknownThread_IsMadeInTheNamedWorkspace()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript().Respond("Hello."));
        AgUiStream stream = await test.StreamAsync(test.Input("Hi", "label of the client"));
        Assert.AreEqual(AgUiTest.Thread, Assert.ContainsSingle(await test.Host.Threads.ListAsync(AgUiTest.Ann, test.Workspace)).Id);
        JsonElement run = stream.State!.Value.GetProperty("run");
        Assert.AreNotEqual("label of the client", run.GetProperty("id").GetString(), "The run of the host has an ID of its own.");
        Assert.AreEqual((await test.StateAsync()).Run!.Id, run.GetProperty("id").GetString());
        Assert.AreEqual(ChangeChannel.AgUi, (await FirstAsync(test, run.GetProperty("id").GetString()!)).Channel);
    }

    [TestMethod]
    public async Task UnknownThread_WithoutAWorkspace_GetsANewOne()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript().Respond("Hello.").Respond("Hello again."));
        JsonObject input = test.Input("Hi");
        _ = input.Remove("forwardedProps");
        AgUiStream stream = await test.StreamAsync(input);
        string workspace = stream.State!.Value.GetProperty("workspace").GetProperty("id").GetString()!;
        Assert.AreNotEqual(test.Workspace, workspace);
        Assert.HasCount(2, await test.Host.Workspaces.ListAsync(AgUiTest.Ann));
        Assert.IsEmpty(stream.State.Value.GetProperty("slides").EnumerateArray());

        // The thread is found again without the name of its workspace.
        input = test.Input("And?", "client-run-2", messageId: "message-2");
        _ = input.Remove("forwardedProps");
        stream = await test.StreamAsync(input);
        Assert.AreEqual(workspace, stream.State!.Value.GetProperty("workspace").GetProperty("id").GetString());
        Assert.HasCount(2, await test.Host.Workspaces.ListAsync(AgUiTest.Ann));
    }

    [TestMethod]
    [Requirement("FR-AGT-020")]
    public async Task ForeignWorkspace_Is404AndLooksLikeNone()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript());
        string body = test.Input("Hi").ToJsonString();
        JsonElement foreign = await test.RefuseAsync(body, HttpStatusCode.NotFound, "PSA4101", AgUiTest.Bob);
        JsonElement none = await test.RefuseAsync(body.Replace(test.Workspace, "no-such-workspace", StringComparison.Ordinal), HttpStatusCode.NotFound, "PSA4101", AgUiTest.Bob);
        Assert.AreEqual(none.GetRawText(), foreign.GetRawText());
        Assert.IsEmpty(await test.Host.Workspaces.ListAsync(AgUiTest.Bob));
        Assert.IsEmpty(await test.Host.Threads.ListAsync(AgUiTest.Ann, test.Workspace));
    }

    [TestMethod]
    [Requirement("FR-AGT-020")]
    public async Task ThreadIdOfSomebodyElse_IsAThreadOfOnesOwn()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript().Respond("For Ann.").Respond("For Bob."));
        _ = await test.StreamAsync(test.Input("I am Ann"));
        JsonObject input = test.Input("I am Bob");
        _ = input.Remove("forwardedProps");
        AgUiStream stream = await test.StreamAsync(input, AgUiTest.Bob);
        Assert.DoesNotContain("Ann", stream.Text);
        Assert.HasCount(2, await test.MessagesAsync());
        Assert.HasCount(1, await test.Host.Workspaces.ListAsync(AgUiTest.Bob));
    }

    [TestMethod]
    public async Task KnownThread_WithAnotherWorkspace_IsRefused()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript().Respond("Hello."));
        _ = await test.StreamAsync(test.Input("Hi"));
        string other = (await test.Host.Workspaces.CreateAsync(AgUiTest.Ann)).Id;
        JsonObject input = test.Input("Hi", "client-run-2", await test.HistoryAsync(), "message-2");
        input["forwardedProps"]!["powersharp"]!["workspaceId"] = other;
        JsonElement problem = await test.RefuseAsync(input.ToJsonString(), HttpStatusCode.BadRequest, "PSA4110");
        Assert.AreEqual("/forwardedProps/powersharp/workspaceId", problem.GetProperty("pointer").GetString());
        Assert.IsEmpty(await test.Host.Threads.ListAsync(AgUiTest.Ann, other));
    }

    [TestMethod]
    public async Task Upload_IsSentWithTheMessageAndComesBackInTheSnapshot()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript().Respond("I have read it."));
        using var file = new MemoryStream(Encoding.UTF8.GetBytes("Revenue grew by 12 percent.\n"));
        UploadRecord upload = await test.Host.Artifacts.UploadAsync(AgUiTest.Ann, test.Workspace, file, "notes.txt");
        JsonObject input = test.Input(null, history:
        [
            new JsonObject
            {
                ["id"] = "message-1",
                ["role"] = "user",
                ["content"] = new JsonArray(
                    new JsonObject { ["type"] = "text", ["text"] = "Use this." },
                    Document(upload.Id, "powersharp"),
                    Document("no-such-upload", "powersharp"),
                    Document(upload.Id, "somebody-else")),
            },
        ]);

        // A message that the server does not take makes the two differ, so the client gets the thread.
        input["messages"]!.AsArray().Add(new JsonObject { ["id"] = "x", ["role"] = "system", ["content"] = "Be nice." });
        AgUiStream stream = await test.StreamAsync(input);
        var message = (UserMessage)(await test.MessagesAsync())[0];
        CollectionAssert.AreEqual((string[])[upload.Id], message.Uploads.ToArray());
        JsonElement content = Assert.ContainsSingle(stream.Of("MESSAGES_SNAPSHOT")).GetProperty("messages")[0].GetProperty("content");
        Assert.AreEqual("Use this.", content[0].GetProperty("text").GetString());
        Assert.AreEqual(upload.Id, content[1].GetProperty("source").GetProperty("value").GetString());
        Assert.AreEqual(2, content.GetArrayLength());
    }

    private static JsonObject Document(string value, string provider)
    {
        return new JsonObject { ["type"] = "document", ["source"] = new JsonObject { ["type"] = "file", ["value"] = value, ["provider"] = provider } };
    }

    private static async Task<RunStarted> FirstAsync(AgUiTest test, string run)
    {
        await foreach (AgentEvent item in test.Host.AttachAsync(AgUiTest.Ann, run))
        {
            return (RunStarted)item;
        }

        throw new AssertFailedException("The run has no events.");
    }
}
