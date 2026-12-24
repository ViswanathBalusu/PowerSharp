// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Ai;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Conformance;

/// <summary>What a client can add to the core: forms, subscriptions, progress, cancellation and tasks, and what the server does for a client without them (T39.17.03).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("TR-AIS-006")]
public sealed class ClientFeatureTests
{
    private const string UndoCall = """{"name":"undo","arguments":{}}""";

    private static readonly McpTestFeatures s_forms = new() { Elicitation = true };

    private static readonly McpTestFeatures s_tasks = new() { Tasks = true };

    [TestMethod]
    [DataRow(false, McpTestClient.Accept, true)]
    [DataRow(true, McpTestClient.Accept, true)]
    [DataRow(false, """{"action":"accept","content":{"approve":false}}""", false)]
    [DataRow(true, """{"action":"accept","content":{"approve":false}}""", false)]
    [DataRow(false, """{"action":"decline"}""", false)]
    [DataRow(true, """{"action":"decline"}""", false)]
    [DataRow(false, """{"action":"cancel"}""", false)]
    [DataRow(true, """{"action":"cancel"}""", false)]
    [Requirement("FR-AIS-114")]
    public async Task Approval_DoesWhatThePersonAnswers(bool isHttp, string answer, bool isApplied)
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp);
        await using McpTestClient client = await host.ConnectAsync(s_forms);
        _ = await McpTestHost.BuildAsync(client);
        JsonElement question = await client.CallOnceAsync("apply_operations", McpTestHost.DeleteSecond);
        McpTestQuestion form = McpTestClient.QuestionsOf(question).Single();
        Assert.AreEqual("approval", form.Key);
        Assert.AreEqual("boolean", form.Schema.GetProperty("properties").GetProperty("approve").GetProperty("type").GetString());
        Assert.AreEqual(2, await McpTestHost.SlidesAsync(client), "Nothing happens before the answer.");

        JsonElement result = await client.RetryAsync("apply_operations", McpTestHost.DeleteSecond, question, _ => answer);
        Assert.AreEqual(isApplied ? 1 : 2, await McpTestHost.SlidesAsync(client));
        if (isApplied)
        {
            Assert.IsFalse(McpTestClient.IsError(result), result.ToString());
        }
        else
        {
            Assert.AreEqual("PSA3901", McpTestClient.CodeOf(result));
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-AIS-114")]
    public async Task MissingArguments_AreAskedForInAForm(bool isHttp)
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp);
        await using McpTestClient client = await host.ConnectAsync(s_forms);
        _ = await McpTestHost.BuildAsync(client);
        JsonElement result = await client.CallAsync("describe_slide", "{}", static question =>
        {
            Assert.AreEqual("arguments", question.Key);
            Assert.AreEqual("string", question.Schema.GetProperty("properties").GetProperty("slide").GetProperty("type").GetString());
            return """{"action":"accept","content":{"slide":"slide#2"}}""";
        });
        Assert.Contains("Goals", McpTestClient.TextOf(result));
        Assert.AreEqual("PSA3901", McpTestClient.CodeOf(await client.CallAsync("describe_slide", "{}", static _ => """{"action":"cancel"}""")));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-AIS-128")]
    public async Task RequestState_ThatIsForgedReplayedOrForAnotherCall_ChangesNothing(bool isHttp)
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp);
        await using McpTestClient client = await host.ConnectAsync(s_forms);
        _ = await McpTestHost.BuildAsync(client);
        JsonElement question = await client.CallOnceAsync("apply_operations", McpTestHost.DeleteSecond);
        string state = question.GetProperty("requestState").GetString()!;

        // Another character in the middle of each part, a part that is missing, and a state of nobody.
        int point = state.IndexOf('.', StringComparison.Ordinal);
        foreach (string forged in new[] { Change(state, point / 2), Change(state, (point + state.Length) / 2), state[..point], state[..^4], "x.y", string.Empty })
        {
            await RefusedAsync(McpTestHost.DeleteSecond, forged);
        }

        // The answer was for these arguments and this tool.
        await RefusedAsync("""{"ops":[{"op":"deleteSlide","slides":["slide#1","slide#2"]}]}""", state);
        _ = await client.ErrorAsync("tools/call", McpTestClient.Retry("undo", "{}", question, static _ => McpTestClient.Accept), -32602);
        Assert.AreEqual(2, await McpTestHost.SlidesAsync(client));

        Assert.IsFalse(McpTestClient.IsError(await client.RetryAsync("apply_operations", McpTestHost.DeleteSecond, question, static _ => McpTestClient.Accept)));
        _ = await client.UseAsync("undo", answer: static _ => McpTestClient.Accept);
        await RefusedAsync(McpTestHost.DeleteSecond, state);

        async Task RefusedAsync(string arguments, string given)
        {
            _ = await client.ErrorAsync("tools/call", McpTestClient.Retry("apply_operations", arguments, question, static _ => McpTestClient.Accept, given), -32602);
            Assert.AreEqual(2, await McpTestHost.SlidesAsync(client), given);
        }

        static string Change(string text, int index)
        {
            return text[..index] + (text[index] == 'A' ? 'B' : 'A') + text[(index + 1)..];
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-AIS-128")]
    public async Task RequestState_ThatExpiredOrIsOfAnotherPrincipalOrAnOlderDeck_ChangesNothing(bool isHttp)
    {
        var clock = new TestClock();
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp, new PowerSharpMcpServerOptions { TimeProvider = clock, CallTimeout = Timeout.InfiniteTimeSpan });
        await using McpTestClient client = await host.ConnectAsync(s_forms);
        string deck = await McpTestHost.BuildAsync(client);

        JsonElement old = await client.CallOnceAsync("apply_operations", McpTestHost.DeleteSecond);
        clock.Advance(TimeSpan.FromMinutes(10));
        _ = await client.ErrorAsync("tools/call", McpTestClient.Retry("apply_operations", McpTestHost.DeleteSecond, old, static _ => McpTestClient.Accept), -32602);

        JsonElement question = await client.CallOnceAsync("apply_operations", McpTestHost.DeleteSecond);
        await using (McpTestClient stranger = await McpTestClient.OverStreamsAsync(host.Server, s_forms, "stranger"))
        {
            _ = await stranger.ErrorAsync("tools/call", McpTestClient.Retry("apply_operations", McpTestHost.DeleteSecond, question, static _ => McpTestClient.Accept), -32602);
        }

        // The person decided about a deck that has changed since.
        _ = await client.UseAsync("apply_operations", "{\"deck\":\"" + deck + "\",\"ops\":[{\"op\":\"setNotes\",\"slide\":\"slide#1\",\"text\":\"New\"}]}");
        JsonElement stale = await client.RetryAsync("apply_operations", McpTestHost.DeleteSecond, question, static _ => McpTestClient.Accept);
        Assert.IsTrue(McpTestClient.IsError(stale), stale.ToString());
        Assert.AreEqual(2, await McpTestHost.SlidesAsync(client));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-AIS-114")]
    public async Task ClientWithoutForms_IsNeverAsked_AndTheHostDecides(bool isHttp)
    {
        var approval = new HostApproval();
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp, new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { Approval = approval } });
        await using McpTestClient client = await host.ConnectAsync();
        _ = await McpTestHost.BuildAsync(client);
        approval.Decision = ApprovalDecision.Refuse("no");
        Assert.AreEqual("PSA3901", McpTestClient.CodeOf(await client.CallOnceAsync("apply_operations", McpTestHost.DeleteSecond)));
        Assert.AreEqual(2, await McpTestHost.SlidesAsync(client));
        approval.Decision = ApprovalDecision.Approved;
        Assert.IsFalse(McpTestClient.IsError(await client.CallOnceAsync("apply_operations", McpTestHost.DeleteSecond)));
        Assert.AreEqual(2, approval.Count);

        // A missing argument is the model's own business then.
        Assert.AreEqual("PSA3805", McpTestClient.CodeOf(await client.CallOnceAsync("describe_slide")));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-AIS-221")]
    public async Task Subscription_TellsOfItsDecksAndEndsWithItsRequest(bool isHttp)
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp);
        await using McpTestClient client = await host.ConnectAsync();
        await using McpTestClient stranger = await McpTestClient.OverStreamsAsync(host.Server, principal: "stranger");
        string view = "powersharp://decks/" + await McpTestHost.BuildAsync(client) + "/view";
        string foreign = "powersharp://decks/" + await McpTestHost.BuildAsync(stranger) + "/view";
        (McpTestCall subscription, JsonElement accepted) = await client.ListenAsync("{\"resourcesListChanged\":true,\"resourceSubscriptions\":[\"" + view + "\",\"" + foreign + "\"]}");
        CollectionAssert.AreEqual(new[] { view }, accepted.GetProperty("resourceSubscriptions").EnumerateArray().Select(static item => item.GetString()).ToArray());

        _ = await stranger.UseAsync("undo");
        _ = await client.UseAsync("apply_operations", McpTestHost.DeleteSecond);
        JsonElement update = await subscription.NextAsync();
        Assert.AreEqual("notifications/resources/updated", update.GetProperty("method").GetString());
        Assert.AreEqual(view, update.GetProperty("params").GetProperty("uri").GetString());
        AssertTagged(update, subscription);
        _ = await client.UseAsync("create_presentation");
        JsonElement list = await subscription.NextAsync();
        Assert.AreEqual("notifications/resources/list_changed", list.GetProperty("method").GetString());
        AssertTagged(list, subscription);

        // The end of the request is the end of the subscription, and there is no answer. A new one works.
        await subscription.CancelAsync();
        Assert.IsFalse(subscription.IsAnswered);
        (McpTestCall second, _) = await client.ListenAsync("{\"resourceSubscriptions\":[\"" + view + "\"]}");
        _ = await client.UseAsync("apply_operations", "{\"deck\":\"" + view["powersharp://decks/".Length..^"/view".Length] + "\",\"ops\":[{\"op\":\"setNotes\",\"slide\":\"slide#1\",\"text\":\"New\"}]}");
        AssertTagged(await second.NextAsync(), second);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-AIS-116")]
    public async Task Progress_RisesToTheEnd_AndOnlyWithAToken(bool isHttp)
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp);
        await using McpTestClient client = await host.ConnectAsync();
        _ = await McpTestHost.BuildAsync(client);
        McpTestCall call = await client.StartAsync("tools/call", """{"name":"render_contact_sheet","arguments":{}}""", reportsProgress: true);
        JsonElement[] reports = await call.Notifications.ReadAllAsync().ToArrayAsync();
        Assert.IsFalse(McpTestClient.IsError(await call.ResultAsync()));
        double last = -1;
        foreach (JsonElement report in reports)
        {
            Assert.AreEqual("notifications/progress", report.GetProperty("method").GetString());
            JsonElement parameters = report.GetProperty("params");
            Assert.AreEqual(call.ProgressToken, parameters.GetProperty("progressToken").GetString());
            Assert.IsGreaterThan(last, parameters.GetProperty("progress").GetDouble());
            last = parameters.GetProperty("progress").GetDouble();
        }

        Assert.AreEqual(1, last);

        McpTestCall silent = await client.StartAsync("tools/call", UndoCall);
        Assert.IsEmpty(await silent.Notifications.ReadAllAsync().ToArrayAsync());
        _ = await silent.ResultAsync();
        Assert.IsFalse(client.Unsolicited.TryRead(out _));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-AIS-116")]
    public async Task Cancellation_ByEitherSignal_StopsTheToolAndTakesTheChangeBack(bool isHttp)
    {
        // The batch waits for the approval of the host when the signal comes, so it is in progress and nothing depends on how fast the computer is.
        var approval = new HostApproval { Waits = true };
        var slow = new SlowTool();
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp, new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { Approval = approval, AdditionalTools = [slow.Function] } });
        await using McpTestClient client = await host.ConnectAsync();
        _ = await McpTestHost.BuildAsync(client);

        McpTestCall tool = await client.StartAsync("tools/call", """{"name":"slow","arguments":{}}""", reportsProgress: true);
        await slow.Started;
        await tool.CancelAsync();
        await slow.Stopped;

        McpTestCall batch = await client.StartAsync("tools/call", "{\"name\":\"apply_operations\",\"arguments\":" + McpTestHost.DeleteSecond + "}");
        await approval.Asked;
        await batch.CancelAsync();
        await approval.Stopped;
        Assert.AreEqual(2, await McpTestHost.SlidesAsync(client));
        Assert.IsFalse(tool.IsAnswered);
        Assert.IsFalse(batch.IsAnswered);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-AIS-117")]
    public async Task Tasks_RunAreAskedForAndCancelled(bool isHttp)
    {
        var clock = new TestClock();
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp, new PowerSharpMcpServerOptions { TimeProvider = clock, CallTimeout = Timeout.InfiniteTimeSpan });
        await using McpTestClient client = await host.ConnectAsync(s_tasks);
        _ = await McpTestHost.BuildAsync(client);
        JsonElement created = await client.CallOnceAsync("render_contact_sheet");
        Assert.AreEqual("task", McpTestClient.TypeOf(created));
        Assert.AreEqual("working", created.GetProperty("status").GetString());
        Assert.IsGreaterThan(0, created.GetProperty("pollIntervalMs").GetInt64());
        string id = created.GetProperty("taskId").GetString()!;
        JsonElement result = await client.FinishAsync(created);
        Assert.AreEqual("image", result.GetProperty("content")[0].GetProperty("type").GetString());
        Assert.AreEqual("complete", McpTestClient.TypeOf(await client.RequestAsync("tasks/update", "{\"taskId\":\"" + id + "\",\"inputResponses\":{}}")));

        // A task that is over stays what it is. A stranger learns nothing about it.
        Assert.AreEqual("complete", McpTestClient.TypeOf(await client.RequestAsync("tasks/cancel", McpTestClient.TaskParameters(id))));
        Assert.AreEqual("completed", (await client.WaitForTaskAsync(id)).GetProperty("status").GetString());
        await using (McpTestClient stranger = await McpTestClient.OverStreamsAsync(host.Server, s_tasks, "stranger"))
        {
            foreach (string method in new[] { "tasks/get", "tasks/update", "tasks/cancel" })
            {
                string unknown = (await stranger.ErrorAsync(method, McpTestClient.TaskParameters("task-0"), -32602)).ToString();
                Assert.AreEqual(unknown, (await stranger.ErrorAsync(method, McpTestClient.TaskParameters(id), -32602)).ToString());
            }
        }

        clock.Advance(TimeSpan.FromMilliseconds(created.GetProperty("ttlMs").GetInt64()));
        _ = await client.ErrorAsync("tasks/get", McpTestClient.TaskParameters(id), -32602);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-AIS-117")]
    public async Task Tasks_WithoutTheExtension_AreOrdinaryCalls(bool isHttp)
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp);
        await using McpTestClient client = await host.ConnectAsync();
        _ = await McpTestHost.BuildAsync(client);
        Assert.AreEqual("complete", McpTestClient.TypeOf(await client.CallOnceAsync("render_contact_sheet")));
        foreach (string method in new[] { "tasks/get", "tasks/update", "tasks/cancel" })
        {
            _ = await client.ErrorAsync(method, """{"taskId":"task-0"}""", -32021);
        }
    }

    [TestMethod]
    [DataRow(false, "2025-11-25")]
    [DataRow(true, "2025-11-25")]
    [DataRow(false, "2025-06-18")]
    [DataRow(true, "2025-06-18")]
    [DataRow(false, "2025-03-26")]
    [DataRow(true, "2025-03-26")]
    [Requirement("FR-AIS-126")]
    public async Task OldClient_IsServedAfterItsHandshake_AndTheHostApproves(bool isHttp, string revision)
    {
        var approval = new HostApproval { Decision = ApprovalDecision.Refuse("no") };
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp, new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { Approval = approval } });

        // The client says that it has forms and tasks. Those of the old revisions are others, so nothing of the new one may come back.
        await using McpTestClient client = await host.ConnectAsync(new McpTestFeatures { LegacyRevision = revision, Elicitation = true, Tasks = true });
        Assert.AreEqual(revision, client.Handshake.GetProperty("protocolVersion").GetString());
        Assert.AreEqual("powersharp", client.Handshake.GetProperty("serverInfo").GetProperty("name").GetString());
        Assert.AreEqual(!isHttp, client.Handshake.GetProperty("capabilities").GetProperty("resources").TryGetProperty("subscribe", out _), "Only a connection can carry changes.");
        Assert.AreEqual(JsonValueKind.Object, (await client.RequestAsync("ping")).ValueKind);
        _ = await McpTestHost.BuildAsync(client);
        JsonElement sheet = await client.CallOnceAsync("render_contact_sheet");
        Assert.IsNull(McpTestClient.TypeOf(sheet), "Old revisions have no result type.");
        Assert.AreEqual("image", sheet.GetProperty("content")[0].GetProperty("type").GetString());
        Assert.AreEqual(0, approval.Count);
        Assert.AreEqual("PSA3901", McpTestClient.CodeOf(await client.CallOnceAsync("apply_operations", McpTestHost.DeleteSecond)));
        Assert.AreEqual(1, approval.Count);
        _ = await client.ErrorAsync("server/no-such-method", "{}", -32601);
        _ = await client.ErrorAsync("resources/read", """{"uri":"powersharp://schemas/none"}""", -32002);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-AIS-126")]
    public async Task OldClient_ThatIsNotAccepted_HearsTheVersions(bool isHttp)
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp, new PowerSharpMcpServerOptions { AcceptLegacyClients = false });
        AssertFailedException failure = await Assert.ThrowsExactlyAsync<AssertFailedException>(() => host.ConnectAsync(new McpTestFeatures { LegacyRevision = "2025-11-25" }));
        Assert.Contains("-32022", failure.Message);
        Assert.Contains(McpTestClient.Revision, failure.Message);
    }

    private static void AssertTagged(JsonElement notification, McpTestCall subscription)
    {
        Assert.AreEqual(subscription.Id, notification.GetProperty("params").GetProperty("_meta").GetProperty("io.modelcontextprotocol/subscriptionId").GetInt32());
    }

    /// <summary>The approver of a host.</summary>
    private sealed class HostApproval : IApprovalHandler
    {
        private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _count;

        internal int Count => Volatile.Read(ref _count);

        internal ApprovalDecision Decision { get; set; } = ApprovalDecision.Approved;

        /// <summary>Gets whether the approver answers only when the call is cancelled, and then not either.</summary>
        internal bool Waits { get; init; }

        internal Task Asked => _asked.Task.WaitAsync(TimeSpan.FromSeconds(60));

        internal Task Stopped => _stopped.Task.WaitAsync(TimeSpan.FromSeconds(60));

        public async ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            _ = Interlocked.Increment(ref _count);
            _ = _asked.TrySetResult();
            if (Waits)
            {
                try
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }
                finally
                {
                    _ = _stopped.TrySetResult();
                }
            }

            return Decision;
        }
    }
}
