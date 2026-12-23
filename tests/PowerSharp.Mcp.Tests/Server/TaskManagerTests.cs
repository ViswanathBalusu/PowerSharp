// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Mcp.Server;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Server;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-117")]
public sealed class TaskManagerTests
{
    private const string Tasks = """{"extensions":{"io.modelcontextprotocol/tasks":{}}}""";

    [TestMethod]
    public async Task LongTool_WithTheExtension_IsATask()
    {
        await using var client = new TestClient(new PowerSharpMcpServer()) { Capabilities = Tasks };
        JsonElement discovered = await client.RequestAsync("server/discover");
        Assert.IsTrue(discovered.GetProperty("capabilities").GetProperty("extensions").TryGetProperty("io.modelcontextprotocol/tasks", out _));

        JsonElement created = await client.CallAsync("build_from_outline", "{\"outline\":" + TestClient.Outline.ReplaceLineEndings(" ") + "}");
        Assert.AreEqual("task", created.GetProperty("resultType").GetString());
        Assert.AreEqual("working", created.GetProperty("status").GetString());
        Assert.AreEqual(1_800_000, created.GetProperty("ttlMs").GetInt64());
        Assert.IsGreaterThan(0, created.GetProperty("pollIntervalMs").GetInt64());
        JsonElement done = await PollAsync(client, created.GetProperty("taskId").GetString()!);
        Assert.AreEqual("completed", done.GetProperty("status").GetString());
        Assert.AreEqual("complete", done.GetProperty("resultType").GetString());
        JsonElement result = done.GetProperty("result");
        Assert.AreEqual("complete", result.GetProperty("resultType").GetString());
        string deck = result.GetProperty("structuredContent").GetProperty("deck").GetString()!;

        JsonElement sheet = await PollAsync(client, (await client.CallAsync("render_contact_sheet", "{\"deck\":\"" + deck + "\"}")).GetProperty("taskId").GetString()!);
        Assert.AreEqual("image", sheet.GetProperty("result").GetProperty("content")[0].GetProperty("type").GetString());

        // A mistake of the model is a result, and not a failure of the task.
        JsonElement wrong = await PollAsync(client, (await client.CallAsync("render_contact_sheet", """{"first":99}""")).GetProperty("taskId").GetString()!);
        Assert.AreEqual("completed", wrong.GetProperty("status").GetString());
        Assert.IsTrue(wrong.GetProperty("result").GetProperty("isError").GetBoolean());

        // Short tools answer at once.
        Assert.AreEqual("complete", (await client.CallAsync("list_open_presentations")).GetProperty("resultType").GetString());
    }

    [TestMethod]
    public async Task Request_WithoutTheExtension_HasNoTasks()
    {
        await using var client = TestClient.Create();
        _ = await client.BuildAsync();
        foreach (string method in new[] { "tasks/get", "tasks/update", "tasks/cancel" })
        {
            JsonElement error = await client.ErrorAsync(method, "\"taskId\":\"task-0\"", -32021);
            Assert.Contains("io.modelcontextprotocol/tasks", error.GetProperty("data").ToString());
        }
    }

    [TestMethod]
    public async Task Task_OfAnotherPrincipalOrUnknown_IsNotFound()
    {
        using var server = new PowerSharpMcpServer();
        await using var ann = new TestClient(server, owns: false, "ann") { Capabilities = Tasks };
        await using var bob = new TestClient(server, owns: false, "bob") { Capabilities = Tasks };
        string id = (await ann.CallAsync("render_contact_sheet")).GetProperty("taskId").GetString()!;
        Assert.HasCount(16, Convert.FromHexString(id["task-".Length..]));
        foreach (string method in new[] { "tasks/get", "tasks/update", "tasks/cancel" })
        {
            JsonElement stranger = await bob.ErrorAsync(method, "\"taskId\":\"" + id + "\"", -32602);
            JsonElement unknown = await bob.ErrorAsync(method, "\"taskId\":\"task-0\"", -32602);
            Assert.AreEqual(unknown.ToString(), stranger.ToString());
            _ = await bob.ErrorAsync(method, "\"x\":1", -32602);
        }

        Assert.AreEqual("complete", (await ann.RequestAsync("tasks/update", "\"taskId\":\"" + id + "\",\"inputResponses\":{}")).GetProperty("resultType").GetString());
    }

    [TestMethod]
    public async Task Http_TaskNeedsItsNameInTheHeader()
    {
        await using HttpTestServer server = await HttpTestServer.StartAsync();
        HttpRequestMessage Get(string id, string? header)
        {
            HttpRequestMessage plain = server.Request("tasks/get", "\"taskId\":\"" + id + "\"", header);
            string body = plain.Content!.ReadAsStringAsync().Result.Replace("Capabilities\":{}", "Capabilities\":" + Tasks, StringComparison.Ordinal);
            plain.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
            return plain;
        }

        Assert.AreEqual(-32020, (await server.SendAsync(Get("task-0", null), HttpStatusCode.BadRequest)).GetProperty("error").GetProperty("code").GetInt32());
        Assert.AreEqual(-32602, (await server.SendAsync(Get("task-0", "task-0"), HttpStatusCode.OK)).GetProperty("error").GetProperty("code").GetInt32());
    }

    [TestMethod]
    public async Task Results_AreReleasedAfterTheirTime()
    {
        var clock = new TestClock();
        using var manager = new TaskManager(clock, static _ => { });
        McpTask task = manager.TryStart("p", static _ => Task.FromResult(new McpToolResult("done")))!;
        await WaitAsync(() => manager.Get("p", task.Id).Status == McpTaskStatus.Completed);
        clock.Advance(TaskManager.TimeToLive - TimeSpan.FromSeconds(1));
        Assert.AreEqual("done", manager.Get("p", task.Id).Result!.Text);
        clock.Advance(TimeSpan.FromSeconds(1));
        _ = Assert.ThrowsExactly<McpFailureException>(() => manager.Get("p", task.Id));
        Assert.AreEqual(0, manager.Count);
    }

    [TestMethod]
    public async Task Cancel_StopsTheWork_AndSoDoesTheEndOfTheTime()
    {
        var clock = new TestClock();
        using var manager = new TaskManager(clock, static _ => { });
        McpTask cancelled = manager.TryStart("p", Forever)!;
        manager.Cancel("p", cancelled.Id);
        await WaitAsync(() => manager.Get("p", cancelled.Id).Status == McpTaskStatus.Cancelled);

        var started = new TaskCompletionSource();
        var stopped = new TaskCompletionSource();
        _ = manager.TryStart("p", async stop =>
        {
            _ = stop.Register(stopped.SetResult);
            started.SetResult();
            return await Forever(stop);
        });
        await started.Task.WaitAsync(TimeSpan.FromSeconds(30));
        clock.Advance(TaskManager.TimeToLive);
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }

    [TestMethod]
    public async Task Failures_OfTheProtocolAndDefects_AreFailed()
    {
        var reported = new List<Exception>();
        using var manager = new TaskManager(new TestClock(), reported.Add);
        McpTask protocol = manager.TryStart("p", static _ => throw new McpFailureException(McpFailureKind.InvalidParameters, "wrong"))!;
        await WaitAsync(() => manager.Get("p", protocol.Id).Status == McpTaskStatus.Failed);
        Assert.AreEqual("wrong", manager.Get("p", protocol.Id).Failure!.Message);
        Assert.IsEmpty(reported);
        McpTask defect = manager.TryStart("p", static _ => throw new InvalidOperationException("internals"))!;
        await WaitAsync(() => manager.Get("p", defect.Id).Status == McpTaskStatus.Failed);
        Assert.IsNull(manager.Get("p", defect.Id).Failure);
        Assert.HasCount(1, reported);
    }

    [TestMethod]
    public void TooManyTasks_OfOnePrincipal_LeaveRoomForOthers()
    {
        using var manager = new TaskManager(new TestClock(), static _ => { });
        for (int i = 0; i < TaskManager.MaxTasks; i++)
        {
            Assert.IsNotNull(manager.TryStart("greedy", Forever));
        }

        Assert.IsNull(manager.TryStart("greedy", Forever));
        Assert.IsNotNull(manager.TryStart("other", Forever));
    }

    private static async Task<McpToolResult> Forever(CancellationToken stop)
    {
        await Task.Delay(Timeout.Infinite, stop);
        return new McpToolResult(string.Empty);
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(30);
        while (!condition())
        {
            Assert.IsLessThan(end, DateTime.UtcNow);
            await Task.Delay(5);
        }
    }

    private static async Task<JsonElement> PollAsync(TestClient client, string id)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(60);
        while (true)
        {
            JsonElement state = await client.RequestAsync("tasks/get", "\"taskId\":\"" + id + "\"");
            Assert.AreEqual(id, state.GetProperty("taskId").GetString());
            if (!state.GetProperty("status").ValueEquals("working"))
            {
                return state;
            }

            Assert.IsLessThan(end, DateTime.UtcNow);
            await Task.Delay(20);
        }
    }
}
