// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Api;
using PowerSharp.AgentServer.Auth;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Api;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-363")]
[Requirement("FR-AGT-510")]
public sealed class EventStreamApiTests
{
    [TestMethod]
    public async Task Stream_BeginsWithTheStateAndHasEveryChange()
    {
        await using TestServer server = await TestServer.StartAsync();
        string workspace = await server.CreateWorkspaceAsync();
        using EventStreamClient stream = await EventStreamClient.OpenAsync(server, workspace);
        (string id, string name, JsonElement data) = (await stream.ReadAsync())!.Value;
        Assert.AreEqual("reset", name);
        Assert.AreEqual(id, data.GetProperty("sequence").GetRawText());
        Assert.AreEqual(workspace, data.GetProperty("state").GetProperty("workspace").GetProperty("id").GetString());

        _ = await server.AddSlideAsync(workspace);
        JsonElement change = await ChangeAsync(stream);
        Assert.AreEqual("apply", change.GetProperty("kind").GetString());
        Assert.AreEqual("user", change.GetProperty("origin").GetProperty("kind").GetString());
        Assert.AreEqual("web", change.GetProperty("origin").GetProperty("channel").GetString());
        Assert.AreEqual(1, change.GetProperty("slides").GetArrayLength());
        Assert.IsFalse(change.GetProperty("origin").TryGetProperty("principal", out _));
    }

    [TestMethod]
    public async Task LastEvent_KnownOrUnknown_IsReplayOrReset()
    {
        await using TestServer server = await TestServer.StartAsync();
        string workspace = await server.CreateWorkspaceAsync();
        string first;
        using (EventStreamClient stream = await EventStreamClient.OpenAsync(server, workspace))
        {
            first = (await stream.ReadAsync())!.Value.Id;
        }

        _ = await server.AddSlideAsync(workspace, "Missed");
        using (EventStreamClient again = await EventStreamClient.OpenAsync(server, workspace, first))
        {
            (string id, string name, JsonElement data) = (await again.ReadAsync())!.Value;
            Assert.AreEqual("update", name);
            Assert.AreEqual(long.Parse(first, System.Globalization.CultureInfo.InvariantCulture) + 1, long.Parse(id, System.Globalization.CultureInfo.InvariantCulture));
            Assert.IsTrue(data.TryGetProperty("patch", out _) || data.TryGetProperty("state", out _));
        }

        using EventStreamClient unknown = await EventStreamClient.OpenAsync(server, workspace, "1");
        Assert.AreEqual("reset", (await unknown.ReadAsync())!.Value.Name);
        using HttpResponseMessage wrong = await EventStreamClient.SendAsync(server, workspace, "x");
        _ = await TestServer.ProblemAsync(wrong, HttpStatusCode.BadRequest, "PSA4110");
    }

    [TestMethod]
    public async Task Idle_SendsCommentsAndNothingIsHeldBack()
    {
        await using TestServer server = await TestServer.StartAsync();
        string workspace = await server.CreateWorkspaceAsync();
        using EventStreamClient stream = await EventStreamClient.OpenAsync(server, workspace);
        _ = await stream.ReadAsync();
        for (int i = 0; i < 3; i++)
        {
            Task<string?> next = stream.LineAsync();
            await AdvanceUntilAsync(server, next, EventStreamEndpoint.HeartbeatInterval);
            Assert.AreEqual(": keep-alive", await next);
            Assert.AreEqual(string.Empty, await stream.LineAsync());
        }
    }

    [TestMethod]
    public async Task SlowReader_IsDisconnectedAndOthersAreNot()
    {
        await using TestServer server = await TestServer.StartAsync(
            configure: options => options with { HostLimits = options.HostLimits with { MaxQueuedEvents = 3 } }, bufferSize: 512);
        string workspace = await server.CreateWorkspaceAsync();
        using HttpResponseMessage slow = await EventStreamClient.SendAsync(server, workspace);
        for (int i = 0; i < 12; i++)
        {
            _ = await server.ApplyAsync(workspace, """{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"One"}}""");
        }

        // It reads what there is and then finds the end, without the last change.
        string all = await slow.Content.ReadAsStringAsync().WaitAsync(TimeSpan.FromSeconds(30));
        Assert.IsLessThan(12, all.Split("event: update").Length - 1);
        using EventStreamClient other = await EventStreamClient.OpenAsync(server, workspace);
        Assert.AreEqual(12, (await other.ReadAsync())!.Value.Data.GetProperty("state").GetProperty("slides").GetArrayLength());
    }

    [TestMethod]
    public async Task ForeignWorkspace_IsNotFound()
    {
        await using TestServer server = await TestServer.StartAsync();
        string workspace = await server.CreateWorkspaceAsync();
        using HttpResponseMessage foreign = await EventStreamClient.SendAsync(server, workspace, token: TestServer.Bob);
        _ = await TestServer.ProblemAsync(foreign, HttpStatusCode.NotFound, "PSA4101");
    }

    [TestMethod]
    [Requirement("FR-AGT-353")]
    public async Task Token_ThatEnds_EndsTheStream()
    {
        var tokens = new TestServer.NamedTokens();
        await using TestServer server = await TestServer.StartAsync(services: services => services.AddSingleton<ITokenAuthentication>(tokens));
        string workspace = await server.CreateWorkspaceAsync();
        tokens.People["short"] = new ServerIdentity(new Principal("ann"), [], server.Clock.GetUtcNow().AddMinutes(1));
        using EventStreamClient stream = await EventStreamClient.OpenAsync(server, workspace, token: "short");
        _ = await stream.ReadAsync();
        Task<(string Id, string Name, JsonElement Data)?> next = stream.ReadAsync();
        server.Clock.Advance(TimeSpan.FromSeconds(61));
        Assert.IsNull(await next);
    }

    [TestMethod]
    public async Task DeletedWorkspace_EndsTheStream()
    {
        await using TestServer server = await TestServer.StartAsync();
        string workspace = await server.CreateWorkspaceAsync();
        using EventStreamClient stream = await EventStreamClient.OpenAsync(server, workspace);
        _ = await stream.ReadAsync();
        using HttpResponseMessage deleted = await server.SendAsync(HttpMethod.Delete, "/api/v1/workspaces/" + workspace);
        while (await stream.ReadAsync() is not null)
        {
        }
    }

    // The endpoint sets its timer after it has sent the last line, so the time may have to pass more than once.
    private static async Task AdvanceUntilAsync(TestServer server, Task task, TimeSpan step)
    {
        for (int i = 0; i < 200 && !task.IsCompleted; i++)
        {
            server.Clock.Advance(step);
            await TestWait.ForAsync(task, 50);
        }
    }

    private static async Task<JsonElement> ChangeAsync(EventStreamClient stream)
    {
        while (await stream.ReadAsync() is { } item)
        {
            if (item.Data.TryGetProperty("change", out JsonElement change))
            {
                return change;
            }
        }

        throw new AssertFailedException("The stream ended without the change.");
    }
}
