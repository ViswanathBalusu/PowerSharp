// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.A2A.Tests;

/// <summary>The operations on tasks, in both bindings.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-252")]
[Requirement("FR-AGT-262")]
[Requirement("FR-AGT-263")]
[Requirement("FR-AGT-265")]
public sealed class OperationTests
{
    [TestMethod]
    [DataRow(Way.Http)]
    [DataRow(Way.Rpc)]
    public async Task List_HasPages_NewestFirst_AndEachTaskOnce(Way way)
    {
        const int Count = 5;
        await using A2ATest test = await CreateAsync(Count);
        var sent = new List<string>();
        for (int i = 0; i < Count; i++)
        {
            // Two of them end at the same moment.
            test.Kit.Clock.Advance(TimeSpan.FromSeconds(i == 3 ? 0 : 1));
            sent.Add(A2ATest.IdOf(await test.SendAsync(test.Message("Task " + i))));
        }

        var listed = new List<string>();
        string token = string.Empty;
        do
        {
            var request = new JsonObject { ["pageSize"] = 2 };
            if (token.Length > 0)
            {
                request["pageToken"] = token;
            }

            JsonElement page = await test.CallAsync(way, "ListTasks", request);
            Assert.AreEqual(2, page.GetProperty("pageSize").GetInt32());
            Assert.AreEqual(Count, page.GetProperty("totalSize").GetInt32());
            listed.AddRange(page.GetProperty("tasks").EnumerateArray().Select(A2ATest.IdOf));
            token = page.GetProperty("nextPageToken").GetString()!;
        }
        while (token.Length > 0);

        CollectionAssert.AreEquivalent(sent, listed);
        Assert.AreEqual(sent[^1], listed[0]);
        Assert.AreEqual(sent[0], listed[^1]);
        JsonElement whole = await test.CallAsync(way, "ListTasks", []);
        Assert.AreEqual(50, whole.GetProperty("pageSize").GetInt32());
        Assert.AreEqual(string.Empty, whole.GetProperty("nextPageToken").GetString());
        JsonElement task = whole.GetProperty("tasks")[0];
        Assert.AreEqual("Answer.", A2ATest.TextOf(task));
        Assert.IsFalse(task.TryGetProperty("history", out _));
        Assert.IsFalse(task.TryGetProperty("artifacts", out _));
        Assert.AreEqual(1, (await test.CallAsync(way, "ListTasks", new JsonObject { ["historyLength"] = 1 })).GetProperty("tasks")[0].GetProperty("history").GetArrayLength());
    }

    [TestMethod]
    [DataRow(Way.Http)]
    [DataRow(Way.Rpc)]
    public async Task List_TakesItsFilters(Way way)
    {
        await using A2ATest test = await CreateAsync(3);
        JsonElement first = await test.SendAsync(test.Message("One"));
        test.Kit.Clock.Advance(TimeSpan.FromMinutes(1));
        JsonElement second = await test.SendAsync(test.Message("Two"));
        test.Kit.Clock.Advance(TimeSpan.FromMinutes(1));
        JsonElement third = await test.SendAsync(test.Message("Three", A2ATest.ContextOf(first)));
        await CheckAsync(new JsonObject { ["contextId"] = A2ATest.ContextOf(first) }, third, first);
        await CheckAsync(new JsonObject { ["contextId"] = "t_no" });
        await CheckAsync(new JsonObject { ["status"] = "TASK_STATE_COMPLETED" }, third, second, first);
        await CheckAsync(new JsonObject { ["status"] = "TASK_STATE_WORKING" });
        await CheckAsync(new JsonObject { ["statusTimestampAfter"] = "2026-01-01T00:01:00Z" }, third, second);
        await CheckAsync(new JsonObject { ["statusTimestampAfter"] = "2026-01-01T01:01:00.001+01:00" }, third);

        async Task CheckAsync(JsonObject request, params JsonElement[] expected)
        {
            JsonElement page = await test.CallAsync(way, "ListTasks", request);
            CollectionAssert.AreEqual(expected.Select(A2ATest.IdOf).ToArray(), page.GetProperty("tasks").EnumerateArray().Select(A2ATest.IdOf).ToArray(), request.ToJsonString());
            Assert.AreEqual(expected.Length, page.GetProperty("totalSize").GetInt32());
        }
    }

    [TestMethod]
    public async Task List_RefusesWhatIsOutOfBounds()
    {
        await using A2ATest test = await CreateAsync(0);
        foreach (Way way in Enum.GetValues<Way>())
        {
            _ = await test.CallAsync(way, "ListTasks", new JsonObject { ["pageSize"] = 1 });
            _ = await test.CallAsync(way, "ListTasks", new JsonObject { ["pageSize"] = 100 });
            foreach ((string name, JsonNode value) in ((string, JsonNode)[])
                [
                    ("pageSize", 0), ("pageSize", 101), ("pageSize", -1), ("historyLength", -1), ("status", "completed"), ("statusTimestampAfter", "yesterday"),
                    ("pageToken", "no token"), ("pageToken", "AAAA"), ("pageToken", "NDAwMDAwMDAwMDAwMDAwMDAwMDpy"), ("pageToken", "OTk5OTk5OTk5OTk5OTk5OTk5OTpy"), ("tenant", "acme"),
                ])
            {
                (_, JsonElement[] details) = await test.FailAsync(way, "ListTasks", new JsonObject { [name] = value }, A2AError.InvalidParams);
                Assert.AreEqual(name, A2ATest.FieldOf(details));
            }
        }
    }

    [TestMethod]
    public async Task TaskOfSomebodyElse_IsNotThere()
    {
        await using A2ATest test = await A2ATest.CreateAsync(A2ATest.Delete());
        string id = A2ATest.IdOf(await test.SendAsync(test.Message("Delete it.")));
        foreach (Way way in Enum.GetValues<Way>())
        {
            Assert.AreEqual(0, (await test.CallAsync(way, "ListTasks", [], A2ATest.Bob)).GetProperty("totalSize").GetInt32());
            foreach (string method in (string[])["GetTask", "CancelTask", "SubscribeToTask"])
            {
                (string foreign, JsonElement[] details) = await test.FailAsync(way, method, A2ATest.Task(id), A2AError.TaskNotFound, A2ATest.Bob);
                (string missing, JsonElement[] others) = await test.FailAsync(way, method, A2ATest.Task("r_no"), A2AError.TaskNotFound, A2ATest.Bob);
                Assert.AreEqual(missing, foreign);
                Assert.AreEqual(string.Join(',', others), string.Join(',', details), "Nothing tells that somebody has it.");
            }

            _ = await test.FailAsync(way, "SendMessage", test.Message("Yes", taskId: id), A2AError.TaskNotFound, A2ATest.Bob);
        }

        Assert.AreEqual(TaskStates.InputRequired, A2ATest.StateOf(await test.GetAsync(id)));
    }

    [TestMethod]
    public async Task RunOfAnotherDoor_IsNoTask()
    {
        await using A2ATest test = await CreateAsync(1);
        string thread = (await test.Host.Threads.CreateAsync(A2ATest.Ann, test.Workspace)).Id;
        string run = string.Empty;
        await foreach (AgentEvent item in test.Host.StartRunAsync(new RunRequest(A2ATest.Ann, test.Workspace, thread, [new TextInput("Hi")], Channel: ChangeChannel.AgUi)))
        {
            run = item.RunId;
        }

        _ = await test.FailAsync(Way.Http, "GetTask", A2ATest.Task(run), A2AError.TaskNotFound);
        Assert.AreEqual(0, (await test.CallAsync(Way.Http, "ListTasks", [])).GetProperty("totalSize").GetInt32());
    }

    [TestMethod]
    [DataRow(Way.Http)]
    [DataRow(Way.Rpc)]
    public async Task Cancel_EndsATaskAtWorkAndOneThatWaits_AndNoOther(Way way)
    {
        await using A2ATest test = await A2ATest.CreateAsync(A2ATest.Delete().Turn(turn => turn.WaitForCancellation()).Respond("Done."));
        JsonElement waiting = await test.SendAsync(test.Message("Delete it."), way);
        await CancelAsync(A2ATest.IdOf(waiting));
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());

        JsonObject request = test.Message("Go");
        request["configuration"] = new JsonObject { ["returnImmediately"] = true };
        string atWork = A2ATest.IdOf(await test.SendAsync(request, way));

        // Before the model is asked the script would keep its turn for the next task.
        while (test.Kit.Client.Requests.Count < 2)
        {
            await Task.Delay(5);
        }

        await CancelAsync(atWork);

        string completed = A2ATest.IdOf(await test.SendAsync(test.Message("Go"), way));
        _ = await test.FailAsync(way, "CancelTask", A2ATest.Task(completed), A2AError.TaskNotCancelable);

        async Task CancelAsync(string id)
        {
            JsonElement cancelled = await test.CallAsync(way, "CancelTask", A2ATest.Task(id));
            Assert.AreEqual(TaskStates.Canceled, A2ATest.StateOf(cancelled));
            _ = await test.FailAsync(way, "CancelTask", A2ATest.Task(id), A2AError.TaskNotCancelable);
        }
    }

    [TestMethod]
    public async Task OperationsThatTheCardDoesNotOffer_SaySo()
    {
        await using A2ATest test = await CreateAsync(0);
        foreach (Way way in Enum.GetValues<Way>())
        {
            var request = new JsonObject { ["taskId"] = "r_1", ["id"] = "c", ["url"] = "https://example.com/hook" };
            foreach (string method in (string[])
                ["CreateTaskPushNotificationConfig", "GetTaskPushNotificationConfig", "ListTaskPushNotificationConfigs", "DeleteTaskPushNotificationConfig"])
            {
                _ = await test.FailAsync(way, method, request, A2AError.PushNotificationNotSupported);
            }

            _ = await test.FailAsync(way, "GetExtendedAgentCard", [], A2AError.UnsupportedOperation);
            JsonObject message = test.Message("Hi");
            message["configuration"] = new JsonObject { ["taskPushNotificationConfig"] = new JsonObject { ["url"] = "https://example.com/hook" } };
            _ = await test.FailAsync(way, "SendMessage", message, A2AError.PushNotificationNotSupported);
        }

        Assert.IsEmpty(test.Host.GetRuns(A2ATest.Ann));
    }

    [TestMethod]
    public async Task Tenant_IsAnInvalidRequest()
    {
        await using A2ATest test = await CreateAsync(1);
        string id = A2ATest.IdOf(await test.SendAsync(test.Message("Hi")));
        foreach (Way way in Enum.GetValues<Way>())
        {
            foreach (string method in (string[])["SendMessage", "SendStreamingMessage", "GetTask", "ListTasks", "CancelTask", "SubscribeToTask"])
            {
                JsonObject request = method.StartsWith("Send", StringComparison.Ordinal) ? test.Message("Hi") : method == "ListTasks" ? [] : A2ATest.Task(id);
                request["tenant"] = "acme";
                (_, JsonElement[] details) = await test.FailAsync(way, method, request, A2AError.InvalidParams);
                Assert.AreEqual("tenant", A2ATest.FieldOf(details), method);
            }
        }
    }

    [TestMethod]
    public async Task Cancel_OverHttp_TakesABodyAndNone()
    {
        await using A2ATest test = await A2ATest.CreateAsync(A2ATest.Delete().Turn(turn => turn.RespondWithFunctionCalls(A2ATest.Call("call-2", "ask_user", """{"title":"Who?","options":[{"id":"a","label":"A"},{"id":"b","label":"B"}]}"""))));
        string first = A2ATest.IdOf(await test.SendAsync(test.Message("Delete it.")));
        string path = A2ATest.BasePath + "/tasks/" + first + ":cancel?A2A-Version=1.0";
        using (HttpResponseMessage wrong = await test.RequestAsync(new HttpRequestMessage(HttpMethod.Post, path) { Content = A2ATest.Json("""{"tenant":"acme"}""", "application/json") }, A2ATest.Ann))
        {
            _ = await A2ATest.ReadErrorAsync(Way.Http, wrong, A2AError.InvalidParams);
        }

        using HttpResponseMessage right = await test.RequestAsync(
            new HttpRequestMessage(HttpMethod.Post, path) { Content = A2ATest.Json("""{"metadata":{"reason":"none"}}""", "application/a2a+json") }, A2ATest.Ann);
        Assert.AreEqual(System.Net.HttpStatusCode.OK, right.StatusCode);
        string second = A2ATest.IdOf(await test.SendAsync(test.Message("Ask me.")));
        Assert.AreEqual(TaskStates.Canceled, A2ATest.StateOf(await test.CallAsync(Way.Http, "CancelTask", A2ATest.Task(second))));
    }

    private static Task<A2ATest> CreateAsync(int answers)
    {
        var script = new ChatScript();
        for (int i = 0; i < answers; i++)
        {
            _ = script.Respond("Answer.");
        }

        return A2ATest.CreateAsync(script);
    }
}
