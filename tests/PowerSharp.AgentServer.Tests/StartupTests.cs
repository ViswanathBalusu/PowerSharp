// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-350")]
[Requirement("FR-AGT-005")]
public sealed class StartupTests
{
    [TestMethod]
    [Requirement("FR-AGT-360")]
    public async Task NoWebAppAndNoModel_ServesTheApiAndRefusesRuns()
    {
        using var root = new TestTempDirectory();
        _ = Directory.CreateDirectory(root.GetPath("web"));
        await using TestServer server = await TestServer.StartAsync(configure: options => options with { WebRoot = root.GetPath("web") });

        string workspace = await server.CreateWorkspaceAsync();
        string slide = await server.AddSlideAsync(workspace);
        using HttpResponseMessage image = await server.SendAsync(HttpMethod.Get, $"/api/v1/workspaces/{workspace}/slides/{slide}/image");
        Assert.AreEqual(HttpStatusCode.OK, image.StatusCode);
        _ = await server.CallAsync(HttpMethod.Post, $"/api/v1/workspaces/{workspace}/exports", """{"format":"markdown","output":{"target":"deck.md"}}""", HttpStatusCode.Created);
        using HttpResponseMessage page = await server.SendAsync(HttpMethod.Get, "/", token: string.Empty);
        _ = await TestServer.ProblemAsync(page, HttpStatusCode.NotFound);

        using HttpResponseMessage run = await server.StartRunAsync(await server.CreateThreadAsync(workspace));
        _ = await TestServer.ProblemAsync(run, HttpStatusCode.ServiceUnavailable, "PSA4109");
    }

    [TestMethod]
    public async Task Doors_ThatNobodyEnabled_AreNotThere()
    {
        await using TestServer server = await TestServer.StartAsync();
        foreach (string path in new[] { "/mcp", "/a2a", "/.well-known/agent-card.json" })
        {
            using HttpResponseMessage answer = await server.SendAsync(HttpMethod.Post, path, TestServer.Json("{}"));
            Assert.AreEqual(HttpStatusCode.NotFound, answer.StatusCode, path);
        }

        JsonElement doors = (await server.CallAsync(HttpMethod.Get, "/api/v1/config")).GetProperty("doors");
        Assert.IsTrue(doors.GetProperty("agUi").GetBoolean());
        Assert.IsFalse(doors.GetProperty("mcp").GetBoolean());
        Assert.IsFalse(doors.GetProperty("a2A").GetBoolean());
    }

    [TestMethod]
    public async Task Run_WithAModel_StreamsItsEventsAndChangesTheDeck()
    {
        ChatScript script = new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCall(
                "apply_operations",
                new Dictionary<string, object?> { ["ops"] = JsonElement.Parse("""[{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"From the agent"}}]""") },
                "call"))
            .Respond("Done.");
        await using TestServer server = await TestServer.StartAsync(script.CreateClient());
        string workspace = await server.CreateWorkspaceAsync();
        using HttpResponseMessage run = await server.StartRunAsync(await server.CreateThreadAsync(workspace));
        Assert.AreEqual(HttpStatusCode.OK, run.StatusCode);
        Assert.AreEqual("text/event-stream", run.Content.Headers.ContentType?.MediaType);
        string stream = await run.Content.ReadAsStringAsync();
        Assert.Contains("RUN_STARTED", stream);
        Assert.Contains("RUN_FINISHED", stream);
        Assert.Contains("From the agent", (await server.StateAsync(workspace)).GetRawText());
    }

    [TestMethod]
    public async Task Log_SaysThatTheServerHasStarted_OnlyWhenItTakesRequests()
    {
        using var root = new TestTempDirectory();
        var log = new LineLog();
        await using WebApplication server = AgentServerApplication.Build(
            TestServer.OptionsFor(root.GetPath("data")) with { Addresses = [new ListenAddress(IPAddress.Loopback, false, 0, false)] },
            services => services.AddSingleton<ILoggerFactory>(log));
        Assert.IsFalse(log.Lines.Any(line => line.Contains("has started", StringComparison.Ordinal)));

        await server.StartAsync();
        Assert.AreEqual(1, log.Lines.Count(line => line.Contains("has started", StringComparison.Ordinal)));
        await server.StopAsync();
    }

    [TestMethod]
    public async Task SecondServer_OnTheSameDataRoot_DoesNotStart()
    {
        using var root = new TestTempDirectory();
        await using (TestServer first = await TestServer.StartAsync(dataRoot: root.GetPath("data")))
        {
            ServerConfigurationException exception = Assert.ThrowsExactly<ServerConfigurationException>(() => AgentServerApplication.Build(TestServer.OptionsFor(root.GetPath("data"))));
            Assert.DoesNotContain(root.Path, exception.Message);
        }

        // The lock went with the first server, and a start that failed leaves none behind.
        await using WebApplication second = AgentServerApplication.Build(TestServer.OptionsFor(root.GetPath("data")));
    }

    [TestMethod]
    public async Task Restart_KeepsWorkspacesOfTheSamePrincipal()
    {
        using var root = new TestTempDirectory();
        string workspace;
        await using (TestServer first = await TestServer.StartAsync(dataRoot: root.GetPath("data")))
        {
            workspace = await first.CreateWorkspaceAsync("Kept");
        }

        await using TestServer second = await TestServer.StartAsync(dataRoot: root.GetPath("data"));
        Assert.AreEqual("Kept", (await second.CallAsync(HttpMethod.Get, "/api/v1/workspaces/" + workspace)).GetProperty("title").GetString());
    }

    [TestMethod]
    public async Task WebApp_IsServedWithoutATokenAndItsViewsGiveThePage()
    {
        using var root = new TestTempDirectory();
        _ = root.WriteAllText("web/index.html", "<!doctype html><title>App</title>");
        _ = root.WriteAllText("web/assets/app-1.js", "export {};");
        _ = root.WriteAllText("web/.hidden.js", "secret");
        _ = root.WriteAllText("outside.js", "secret");
        await using TestServer server = await TestServer.StartAsync(configure: options => options with { WebRoot = root.GetPath("web") });
        foreach (string path in new[] { "/", "/index.html", "/workspaces/w_1" })
        {
            using HttpResponseMessage page = await server.SendAsync(HttpMethod.Get, path, token: string.Empty);
            Assert.AreEqual(HttpStatusCode.OK, page.StatusCode, path);
            Assert.AreEqual("text/html", page.Content.Headers.ContentType?.MediaType);
            Assert.IsTrue(page.Headers.CacheControl!.NoCache);
        }

        using HttpResponseMessage asset = await server.SendAsync(HttpMethod.Get, "/assets/app-1.js", token: string.Empty);
        Assert.Contains("immutable", asset.Headers.CacheControl!.ToString());
        foreach (string path in new[] { "/assets/other.js", "/.hidden.js", "/..%2foutside.js", "/%2e%2e/outside.js" })
        {
            using HttpResponseMessage nothing = await server.SendAsync(HttpMethod.Get, path, token: string.Empty);
            Assert.AreEqual(HttpStatusCode.NotFound, nothing.StatusCode, path);
        }

        // An address of the API is never a view of the app.
        using HttpResponseMessage api = await server.SendAsync(HttpMethod.Get, "/api/v1/nothing");
        _ = await TestServer.ProblemAsync(api, HttpStatusCode.NotFound);
    }

    [TestMethod]
    public async Task RealServer_OnLoopback_AnswersWithItsPrintedToken()
    {
        using var root = new TestTempDirectory();
        ServerOptions options = TestServer.OptionsFor(root.GetPath("data")) with { Addresses = [new ListenAddress(IPAddress.Loopback, false, 0, false)] };
        await using WebApplication app = AgentServerApplication.Build(options);
        await app.StartAsync();
        var output = new StringWriter();
        Program.Announce(app, output);
        string line = output.ToString().Trim();
        Assert.StartsWith("Open http://127.0.0.1:", line);
        var address = new Uri(line["Open ".Length..]);
        string token = address.Fragment["#token=".Length..];
        using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri(address.GetLeftPart(UriPartial.Authority)) };
        using HttpRequestMessage request = TestServer.Request(HttpMethod.Get, "/api/v1/workspaces", token: token);
        using HttpResponseMessage answer = await client.SendAsync(request);
        Assert.AreEqual(HttpStatusCode.OK, answer.StatusCode);
        Assert.IsFalse(answer.Headers.Contains("Server"));

        // The body is counted while it arrives, whatever the client says about its length.
        using HttpRequestMessage large = TestServer.Request(HttpMethod.Get, "/api/v1/workspaces", new StreamContent(new EndlessStream()), token);
        large.Headers.TransferEncodingChunked = true;
        using HttpResponseMessage refused = await client.SendAsync(large);
        Assert.IsTrue(refused.StatusCode is HttpStatusCode.OK or HttpStatusCode.RequestEntityTooLarge, "Nothing of it was read, or it was refused.");
        await app.StopAsync();
    }

    private sealed class EndlessStream : MemoryStream
    {
        private long _left = 64 * 1024;

        public override int Read(Span<byte> buffer)
        {
            int count = (int)Math.Min(buffer.Length, _left);
            _left -= count;
            return count;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(Read(buffer.Span));
        }
    }
}
