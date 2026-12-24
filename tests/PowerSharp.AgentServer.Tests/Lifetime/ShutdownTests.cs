// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using PowerSharp.AgentServer.Http;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Lifetime;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-364")]
public sealed class ShutdownTests
{
    [TestMethod]
    public async Task Stop_DuringARun_WaitsThenCancelsSavesAndUnlocks()
    {
        using var root = new TestTempDirectory();
        string workspace;
        await using (TestServer server = await TestServer.StartAsync(new ChatScript().Turn(turn => turn.WaitForCancellation()).CreateClient(), dataRoot: root.GetPath("data")))
        {
            workspace = await server.CreateWorkspaceAsync();
            string other = await server.CreateThreadAsync(await server.CreateWorkspaceAsync());
            _ = await server.AddSlideAsync(workspace, "Not saved yet");
            using HttpResponseMessage run = await server.StartRunAsync(await server.CreateThreadAsync(workspace));
            using EventStreamClient events = await EventStreamClient.OpenAsync(server, workspace);
            RunLimiter limiter = server.Http.Services.GetRequiredService<RunLimiter>();

            Task stop = server.Application.StopAsync();
            await TestWait.UntilAsync(() => limiter.IsStopping);
            using (HttpResponseMessage late = await server.StartRunAsync(other, run: "late"))
            {
                _ = await TestServer.ProblemAsync(late, HttpStatusCode.ServiceUnavailable);
            }

            // Everything else still works until the deadline.
            _ = await server.CallAsync(HttpMethod.Get, "/api/v1/workspaces/" + workspace);
            Assert.AreEqual(1, limiter.Runs);
            Assert.IsFalse(stop.IsCompleted);
            await AdvanceUntilAsync(server, stop);
            await stop;
            _ = await run.Content.ReadAsStringAsync();
            while (await events.ReadAsync() is not null)
            {
            }
        }

        await using TestServer next = await TestServer.StartAsync(dataRoot: root.GetPath("data"));
        Assert.Contains("Not saved yet", (await next.StateAsync(workspace)).GetRawText());
    }

    [TestMethod]
    public async Task Stop_WithoutRuns_DoesNotWait()
    {
        await using TestServer server = await TestServer.StartAsync();
        string workspace = await server.CreateWorkspaceAsync();
        await server.Application.StopAsync().WaitAsync(TimeSpan.FromSeconds(30));
        using HttpResponseMessage after = await server.SendAsync(HttpMethod.Get, "/api/v1/workspaces/" + workspace);
        _ = await TestServer.ProblemAsync(after, HttpStatusCode.ServiceUnavailable);
        Assert.IsTrue(server.Log.Lines.Any(line => line.Contains("data root is free", StringComparison.Ordinal)));
    }

    private static async Task AdvanceUntilAsync(TestServer server, Task task)
    {
        server.Clock.Advance(TimeSpan.FromSeconds(20));
        for (int i = 0; i < 100 && !task.IsCompleted; i++)
        {
            await TestWait.ForAsync(task, 100);
            server.Clock.Advance(TimeSpan.FromSeconds(1));
        }
    }
}
