// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.A2A.Tests;

/// <summary>What a task and a context are in the host, and how the states of a run are told.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-253")]
[Requirement("FR-AGT-254")]
[Requirement("FR-AGT-256")]
[Requirement("SR-AGT-020")]
[Requirement("SR-AGT-021")]
[Requirement("SR-AGT-030")]
public sealed class TaskMappingTests
{
    [TestMethod]
    public async Task Message_WithoutAContext_BeginsAThreadInTheNamedWorkspace()
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript().Respond("One.").Respond("Two."));
        JsonElement first = await test.SendAsync(test.Message("First"));
        RunRecord run = test.Host.FindRun(A2ATest.Ann, A2ATest.IdOf(first))!;
        Assert.AreEqual(test.Workspace, run.WorkspaceId);
        Assert.AreEqual(run.ThreadId, A2ATest.ContextOf(first));
        Assert.AreEqual(ChangeChannel.A2A, run.Channel);

        // The next message in the context is another task in the same thread, and has only its own messages.
        JsonElement second = await test.SendAsync(test.Message("Second", A2ATest.ContextOf(first)), Way.Rpc);
        Assert.AreEqual(A2ATest.ContextOf(first), A2ATest.ContextOf(second));
        Assert.AreNotEqual(A2ATest.IdOf(first), A2ATest.IdOf(second));
        Assert.AreEqual("Second", Assert.ContainsSingle(second.GetProperty("history").EnumerateArray()).GetProperty("parts")[0].GetProperty("text").GetString());
        IReadOnlyList<ThreadMessage> messages = (await test.Host.Threads.GetAsync(A2ATest.Ann, test.Workspace, run.ThreadId)).Messages;
        CollectionAssert.AreEqual((string[])["client-message-1", messages[1].Id, "client-message-2", messages[3].Id], messages.Select(message => message.Id).ToArray());
        Assert.AreEqual(messages[3].Id, second.GetProperty("status").GetProperty("message").GetProperty("messageId").GetString());
        Assert.AreEqual("One.", A2ATest.TextOf(await test.GetAsync(A2ATest.IdOf(first))), "A task keeps its own end.");
    }

    [TestMethod]
    public async Task Message_WithoutAWorkspace_MakesAnEmptyOne()
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript().Respond("Hello."));
        JsonObject request = test.Message("Hi");
        _ = request["message"]!.AsObject().Remove("metadata");
        JsonElement task = await test.SendAsync(request);
        string workspace = task.GetProperty("metadata").GetProperty("powersharp").GetProperty("workspaceId").GetString()!;
        Assert.AreNotEqual(test.Workspace, workspace);
        Assert.IsEmpty(await test.TitlesAsync(workspace));
    }

    [TestMethod]
    public async Task ForeignWorkspaceOrContext_IsRefusedLikeOneThatIsNotThere()
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript().Respond("Hello."));
        string context = A2ATest.ContextOf(await test.SendAsync(test.Message("Hi")));
        foreach (Way way in Enum.GetValues<Way>())
        {
            (string foreign, JsonElement[] _) = await test.FailAsync(way, "SendMessage", test.Message("Hi"), A2AError.InvalidParams, A2ATest.Bob);
            (string missing, JsonElement[] _) = await test.FailAsync(way, "SendMessage", test.Message([A2ATest.Text("Hi")], workspaceId: "w_no"), A2AError.InvalidParams, A2ATest.Bob);
            Assert.AreEqual(missing, foreign);
            (foreign, _) = await test.FailAsync(way, "SendMessage", test.Message("Hi", context), A2AError.InvalidParams, A2ATest.Bob);
            (missing, _) = await test.FailAsync(way, "SendMessage", test.Message("Hi", "t_no"), A2AError.InvalidParams, A2ATest.Bob);
            Assert.AreEqual(missing, foreign);
        }

        // A context of the same person in another workspace is a mistake as well.
        string other = (await test.Host.Workspaces.CreateAsync(A2ATest.Ann)).Id;
        JsonObject request = test.Message("Hi", context);
        request["message"]!["metadata"] = new JsonObject { ["powersharp"] = new JsonObject { ["workspaceId"] = other } };
        _ = await test.FailAsync(Way.Http, "SendMessage", request, A2AError.InvalidParams);
        Assert.IsEmpty(await test.Host.Workspaces.ListAsync(A2ATest.Bob));
    }

    [TestMethod]
    public void EachState_OfARun_HasItsStateOfATask()
    {
        (RunState Run, string Task)[] table =
        [
            (RunState.Running, "TASK_STATE_WORKING"),
            (RunState.Waiting, "TASK_STATE_INPUT_REQUIRED"),
            (RunState.Completed, "TASK_STATE_COMPLETED"),
            (RunState.Failed, "TASK_STATE_FAILED"),
            (RunState.Cancelled, "TASK_STATE_CANCELED"),
        ];
        CollectionAssert.AreEquivalent(Enum.GetValues<RunState>(), table.Select(row => row.Run).ToArray());
        foreach ((RunState run, string task) in table)
        {
            Assert.AreEqual(task, TaskCatalog.StateOf(run));
        }

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TaskCatalog.StateOf((RunState)99));
    }

    [TestMethod]
    public async Task Continuation_WorksOnlyWhileTheTaskWaits()
    {
        var model = new PacedChatClient();
        await using A2ATest test = await A2ATest.CreateAsync(new AgentTestHost(model));
        JsonObject request = test.Message("Go");
        request["configuration"] = new JsonObject { ["returnImmediately"] = true };
        JsonElement working = await test.SendAsync(request);
        Assert.AreEqual(TaskStates.Working, A2ATest.StateOf(working));
        string id = A2ATest.IdOf(working);
        _ = await test.FailAsync(Way.Http, "SendMessage", test.Message("More", taskId: id), A2AError.UnsupportedOperation);
        _ = await test.FailAsync(Way.Http, "SendMessage", test.Message("More", contextId: "t_other", taskId: id), A2AError.InvalidParams);
        _ = await test.FailAsync(Way.Http, "SendMessage", test.Message("More", taskId: id), A2AError.TaskNotFound, A2ATest.Bob);

        model.Say("Done.");
        model.Finish();
        _ = await test.WaitForAsync(id, TaskStates.Completed);
        foreach (Way way in Enum.GetValues<Way>())
        {
            _ = await test.FailAsync(way, "SendMessage", test.Message("More", taskId: id), A2AError.UnsupportedOperation);
            _ = await test.FailAsync(way, "SendStreamingMessage", test.Message("More", taskId: id), A2AError.UnsupportedOperation);
            _ = await test.FailAsync(way, "SubscribeToTask", A2ATest.Task(id), A2AError.UnsupportedOperation);
        }
    }

    [TestMethod]
    public async Task Message_WhileAnotherTaskWorks_IsATaskThatIsRejected()
    {
        var model = new PacedChatClient();
        await using A2ATest test = await A2ATest.CreateAsync(new AgentTestHost(model));
        JsonObject request = test.Message("Go");
        request["configuration"] = new JsonObject { ["returnImmediately"] = true };
        JsonElement working = await test.SendAsync(request);
        foreach (Way way in Enum.GetValues<Way>())
        {
            JsonElement rejected = await test.SendAsync(test.Message("And this", A2ATest.ContextOf(working)), way);
            Assert.AreEqual(TaskStates.Rejected, A2ATest.StateOf(rejected));
            Assert.AreEqual(A2ATest.ContextOf(working), A2ATest.ContextOf(rejected));
            Assert.AreEqual("PSA4102", rejected.GetProperty("status").GetProperty("message").GetProperty("metadata").GetProperty("powersharp").GetProperty("code").GetString());
            Assert.AreNotEqual(A2ATest.IdOf(working), A2ATest.IdOf(rejected));

            // It is a task like the others: it can be asked for, and it has ended.
            Assert.IsTrue(JsonElement.DeepEquals(rejected, await test.GetAsync(A2ATest.IdOf(rejected), way)));
            _ = await test.FailAsync(way, "GetTask", A2ATest.Task(A2ATest.IdOf(rejected)), A2AError.TaskNotFound, A2ATest.Bob);
            _ = await test.FailAsync(way, "CancelTask", A2ATest.Task(A2ATest.IdOf(rejected)), A2AError.TaskNotCancelable);
        }

        JsonElement only = Assert.ContainsSingle(await test.StreamAsync(Way.Http, "SendStreamingMessage", test.Message("And this", A2ATest.ContextOf(working))));
        Assert.AreEqual(TaskStates.Rejected, A2AStream.StateOf(only));
        model.Finish();
    }

    [TestMethod]
    public async Task Message_BeyondALimit_IsATaskThatIsRejected_AndLeavesNothing()
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript(), options => options with { Limits = AgentHostLimits.Default with { MaxWorkspacesPerPrincipal = 1 } });
        JsonObject request = test.Message("Hi");
        _ = request["message"]!.AsObject().Remove("metadata");
        JsonElement task = await test.SendAsync(request);
        Assert.AreEqual(TaskStates.Rejected, A2ATest.StateOf(task));
        Assert.HasCount(1, await test.Host.Workspaces.ListAsync(A2ATest.Ann));
    }

    [TestMethod]
    public async Task RefusedRequests_AreKeptUpToABound_ForEachPrincipal()
    {
        await using var kit = new AgentTestHost(new ChatScript());
        var tasks = new TaskCatalog(kit.Host);
        var refusal = new AgentHostException("PSA4102");
        string bob = tasks.Refuse(A2ATest.Bob, null, TaskStates.Rejected, refusal).Id;
        string first = tasks.Refuse(A2ATest.Ann, null, TaskStates.Rejected, refusal).Id;
        for (int i = 0; i < TaskCatalog.MaxRefusedPerPrincipal; i++)
        {
            _ = tasks.Refuse(A2ATest.Ann, null, TaskStates.Rejected, refusal);
        }

        Assert.HasCount(TaskCatalog.MaxRefusedPerPrincipal, tasks.List(A2ATest.Ann));
        Assert.IsNull(tasks.Find(A2ATest.Ann, first));
        Assert.IsNotNull(tasks.Find(A2ATest.Bob, bob), "Nobody pushes out the tasks of others.");
    }

    [TestMethod]
    public async Task Failure_OfTheModel_IsATaskThatFailed_AndSaysNoSecret()
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript(), options => options with { ChatClientFactory = _ => throw new InvalidOperationException("key-123456") });
        foreach (Way way in Enum.GetValues<Way>())
        {
            JsonElement task = await test.SendAsync(test.Message("Hi"), way);
            Assert.AreEqual(TaskStates.Failed, A2ATest.StateOf(task));
            Assert.AreEqual("PSA4109", task.GetProperty("status").GetProperty("message").GetProperty("metadata").GetProperty("powersharp").GetProperty("code").GetString());
            Assert.DoesNotContain("123456", task.GetRawText());
        }
    }

    [TestMethod]
    [DataRow(Way.Http)]
    [DataRow(Way.Rpc)]
    public async Task ClientThatGoes_LeavesTheTaskAtWork(Way way)
    {
        var model = new PacedChatClient();
        await using A2ATest test = await A2ATest.CreateAsync(new AgentTestHost(model));

        // One waits for the whole answer and goes, and one reads a stream and goes.
        using (var gone = new CancellationTokenSource())
        {
            Task<HttpResponseMessage> sending = test.RequestAsync(way, "SendMessage", test.Message("Go"), cancellationToken: gone.Token);
            await WaitForRunsAsync(test, 1);
            await gone.CancelAsync();
            _ = await Assert.ThrowsAsync<OperationCanceledException>(() => sending);
        }

        string id = test.Host.GetRuns(A2ATest.Ann)[0].Id;
        await using (A2AStream stream = await test.OpenAsync(way, "SubscribeToTask", A2ATest.Task(id)))
        {
            Assert.AreEqual(TaskStates.Working, A2AStream.StateOf((await stream.NextAsync())!.Value));
        }

        Assert.AreEqual(TaskStates.Working, A2ATest.StateOf(await test.GetAsync(id)));
        model.Say("Done.");
        model.Finish();
        Assert.AreEqual("Done.", A2ATest.TextOf(await test.WaitForAsync(id, TaskStates.Completed)));
    }

    [TestMethod]
    public async Task TaskThatNobodyAsksFor_EndsAfterTheUnattendedTime()
    {
        var model = new PacedChatClient();

        // Shorter than the time that a run may take at all, which would end the task as a failure.
        await using A2ATest test = await A2ATest.CreateAsync(
            new AgentTestHost(model, options => options with { Limits = options.Limits with { SubscriberTimeout = TimeSpan.FromMinutes(2) } }));
        JsonObject request = test.Message("Go");
        request["configuration"] = new JsonObject { ["returnImmediately"] = true };
        string id = A2ATest.IdOf(await test.SendAsync(request));
        test.Kit.Clock.Advance(TimeSpan.FromSeconds(119));
        Assert.AreEqual(TaskStates.Working, A2ATest.StateOf(await test.GetAsync(id)));
        test.Kit.Clock.Advance(TimeSpan.FromSeconds(1));
        _ = await test.WaitForAsync(id, TaskStates.Canceled);
    }

    [TestMethod]
    [Requirement("FR-AGT-358")]
    public async Task Admission_CountsTheAgentUntilItRests_AndNotTheRequest()
    {
        var model = new PacedChatClient();
        var open = new List<A2AActivity>();
        int most = 1;
        A2AOptions options = A2ATest.Options with
        {
            Admission = (context, activity) =>
            {
                Assert.AreEqual(A2ATest.Ann.Id, context.User.Claims.Single().Value);
                lock (open)
                {
                    if (open.Count(item => item == activity) >= most)
                    {
                        throw new Microsoft.AspNetCore.Http.BadHttpRequestException("No.", most == 0 ? 503 : 429);
                    }

                    open.Add(activity);
                }

                return new Place(open, activity);
            },
        };
        await using A2ATest test = await A2ATest.CreateAsync(new AgentTestHost(model), options);
        JsonObject request = test.Message("Go");
        request["configuration"] = new JsonObject { ["returnImmediately"] = true };
        JsonElement task = await test.SendAsync(request);
        Assert.HasCount(1, open, "The request is over, and the agent works.");
        await using (A2AStream stream = await test.OpenAsync(Way.Http, "SubscribeToTask", A2ATest.Task(A2ATest.IdOf(task))))
        {
            _ = await stream.NextAsync();
            foreach (Way way in Enum.GetValues<Way>())
            {
                // Nothing of the second message is left, also not a workspace.
                JsonObject second = test.Message("And this");
                _ = second["message"]!.AsObject().Remove("metadata");
                foreach ((string method, JsonObject body) in ((string, JsonObject)[])[("SendMessage", second), ("SubscribeToTask", A2ATest.Task(A2ATest.IdOf(task)))])
                {
                    using HttpResponseMessage response = await test.RequestAsync(way, method, body);
                    Assert.AreEqual(System.Net.HttpStatusCode.TooManyRequests, response.StatusCode);
                    _ = await A2ATest.ReadErrorAsync(way, response, A2AError.Busy);
                }

                // What reads or cancels is never too much.
                _ = await test.GetAsync(A2ATest.IdOf(task), way);
            }
        }

        Assert.HasCount(1, await test.Host.Workspaces.ListAsync(A2ATest.Ann));
        _ = await test.CallAsync(Way.Http, "CancelTask", A2ATest.Task(A2ATest.IdOf(task)));
        Assert.IsTrue(SpinWait.SpinUntil(() => { lock (open) { return open.Count == 0; } }, A2ATest.Patience));
        most = 0;
        using HttpResponseMessage stopping = await test.RequestAsync(Way.Rpc, "SendMessage", test.Message("Go"));
        Assert.AreEqual(System.Net.HttpStatusCode.ServiceUnavailable, stopping.StatusCode);
    }

    [TestMethod]
    public async Task DeletedWorkspace_TakesItsTasksWithIt()
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript().Respond("Hello."));
        string id = A2ATest.IdOf(await test.SendAsync(test.Message("Hi")));
        await test.Host.Workspaces.DeleteAsync(A2ATest.Ann, test.Workspace);
        _ = await test.FailAsync(Way.Http, "GetTask", A2ATest.Task(id), A2AError.TaskNotFound);
        Assert.AreEqual(0, (await test.CallAsync(Way.Http, "ListTasks", [])).GetProperty("totalSize").GetInt32());
    }

    private sealed class Place(List<A2AActivity> open, A2AActivity activity) : IDisposable
    {
        public void Dispose()
        {
            lock (open)
            {
                Assert.IsTrue(open.Remove(activity));
            }
        }
    }

    private static async Task WaitForRunsAsync(A2ATest test, int count)
    {
        using var time = new CancellationTokenSource(A2ATest.Patience);
        while (test.Host.GetRuns(A2ATest.Ann).Count < count)
        {
            await Task.Delay(5, time.Token);
        }
    }
}
