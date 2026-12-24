// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Http;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Http;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-358")]
[Requirement("FR-AGT-504")]
public sealed class LimitTests
{
    [TestMethod]
    public async Task RunsOfOnePrincipal_AreBoundedAndThoseOfOthersGoOn()
    {
        ChatScript script = new();
        for (int i = 0; i < 4; i++)
        {
            _ = script.Turn(turn => turn.WaitForCancellation());
        }

        await using TestServer server = await TestServer.StartAsync(script.CreateClient(), options => options with { Limits = options.Limits with { Runs = 3 } });
        var runs = new List<HttpResponseMessage>();
        try
        {
            string first = await server.CreateWorkspaceAsync();
            runs.Add(await server.StartRunAsync(await server.CreateThreadAsync(first), run: "a"));
            runs.Add(await server.StartRunAsync(await server.CreateThreadAsync(await server.CreateWorkspaceAsync()), run: "b"));
            string third = await server.CreateThreadAsync(await server.CreateWorkspaceAsync());
            using (HttpResponseMessage refused = await server.StartRunAsync(third, run: "c"))
            {
                _ = await TestServer.ProblemAsync(refused, HttpStatusCode.TooManyRequests);
                Assert.IsNotNull(refused.Headers.RetryAfter?.Delta);
            }

            string bob = await server.CreateThreadAsync(await server.CreateWorkspaceAsync(token: TestServer.Bob), TestServer.Bob);
            runs.Add(await server.StartRunAsync(bob, TestServer.Bob, "d"));
            string bob2 = await server.CreateThreadAsync(await server.CreateWorkspaceAsync(token: TestServer.Bob), TestServer.Bob);
            using (HttpResponseMessage total = await server.StartRunAsync(bob2, TestServer.Bob, "e"))
            {
                _ = await TestServer.ProblemAsync(total, HttpStatusCode.TooManyRequests);
            }

            // A run that has ended gives its place back.
            string id = (await server.StateAsync(first)).GetProperty("run").GetProperty("id").GetString()!;
            _ = await server.SendAsync(HttpMethod.Post, "/api/v1/runs/" + id + "/cancel");
            _ = await runs[0].Content.ReadAsStringAsync();
            await TestWait.UntilAsync(() => server.Http.Services.GetRequiredService<RunLimiter>().Runs == 2);
            runs.Add(await server.StartRunAsync(third, run: "f"));
            Assert.AreEqual(HttpStatusCode.OK, runs[^1].StatusCode);
        }
        finally
        {
            runs.ForEach(run => run.Dispose());
        }
    }

    [TestMethod]
    public async Task EventStreams_AreBoundedAndAClosedOneGivesItsPlace()
    {
        await using TestServer server = await TestServer.StartAsync(configure: options => options with { Limits = options.Limits with { StreamsPerPrincipal = 2 } });
        string workspace = await server.CreateWorkspaceAsync();
        using EventStreamClient first = await EventStreamClient.OpenAsync(server, workspace);
        using (EventStreamClient second = await EventStreamClient.OpenAsync(server, workspace))
        {
            using HttpResponseMessage refused = await EventStreamClient.SendAsync(server, workspace);
            _ = await TestServer.ProblemAsync(refused, HttpStatusCode.TooManyRequests);
            Assert.IsNotNull(refused.Headers.RetryAfter);
        }

        RunLimiter limiter = server.Http.Services.GetRequiredService<RunLimiter>();
        await TestWait.UntilAsync(() => limiter.CountOpen(new Principal("ann"), OpenKind.Stream) == 1);
        using EventStreamClient third = await EventStreamClient.OpenAsync(server, workspace);
    }

    [TestMethod]
    public async Task RequestsOfAMinute_AreBoundedPerPrincipal()
    {
        await using TestServer server = await TestServer.StartAsync(configure: options => options with { Limits = options.Limits with { RequestsPerMinute = 6 } });
        for (int i = 0; i < 6; i++)
        {
            _ = await server.CallAsync(HttpMethod.Get, "/api/v1/workspaces");
        }

        using HttpResponseMessage refused = await server.SendAsync(HttpMethod.Get, "/api/v1/workspaces");
        _ = await TestServer.ProblemAsync(refused, HttpStatusCode.TooManyRequests);
        Assert.AreEqual(TimeSpan.FromSeconds(10), refused.Headers.RetryAfter?.Delta);
        _ = await server.CallAsync(HttpMethod.Get, "/api/v1/workspaces", token: TestServer.Bob);
        _ = await server.CallAsync(HttpMethod.Get, "/healthz");
        server.Clock.Advance(TimeSpan.FromSeconds(10));
        _ = await server.CallAsync(HttpMethod.Get, "/api/v1/workspaces");
        using HttpResponseMessage again = await server.SendAsync(HttpMethod.Get, "/api/v1/workspaces");
        Assert.AreEqual(HttpStatusCode.TooManyRequests, again.StatusCode);
    }

    [TestMethod]
    public async Task Workspaces_AreBoundedAlsoAtTheSameTime()
    {
        await using TestServer server = await TestServer.StartAsync(configure: options => options with { Limits = options.Limits with { WorkspacesPerPrincipal = 3 } });
        HttpResponseMessage[] answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => server.SendAsync(HttpMethod.Post, "/api/v1/workspaces", TestServer.Json("{}"))));
        Assert.IsLessThanOrEqualTo(3, answers.Count(answer => answer.StatusCode == HttpStatusCode.Created));
        Assert.IsTrue(answers.All(answer => answer.StatusCode is HttpStatusCode.Created or HttpStatusCode.TooManyRequests));
        while (true)
        {
            using HttpResponseMessage next = await server.SendAsync(HttpMethod.Post, "/api/v1/workspaces", TestServer.Json("{}"));
            if (next.StatusCode == HttpStatusCode.TooManyRequests)
            {
                break;
            }
        }

        Assert.AreEqual(3, (await server.CallAsync(HttpMethod.Get, "/api/v1/workspaces")).GetProperty("workspaces").GetArrayLength());
        _ = await server.CreateWorkspaceAsync(token: TestServer.Bob);
    }

    [TestMethod]
    [Requirement("FR-AGT-204")]
    public async Task Workspaces_ThatRunsMake_AreBoundedAsWell()
    {
        await using TestServer server = await TestServer.StartAsync(
            new ChatScript().Respond("One.").Respond("Two.").CreateClient(), options => options with { Limits = options.Limits with { WorkspacesPerPrincipal = 1 } });
        using (HttpResponseMessage first = await server.StartRunAsync("thread-1", run: "a"))
        {
            Assert.Contains("RUN_FINISHED", await first.Content.ReadAsStringAsync());
        }

        using (HttpResponseMessage second = await server.StartRunAsync("thread-2", run: "b"))
        {
            _ = await TestServer.ProblemAsync(second, HttpStatusCode.RequestEntityTooLarge, "PSA4110");
        }

        using HttpResponseMessage again = await server.StartRunAsync("thread-1", run: "c");
        Assert.Contains("RUN_FINISHED", await again.Content.ReadAsStringAsync());
        Assert.HasCount(1, await server.Host.Workspaces.ListAsync(new Principal("ann")));
    }

    [TestMethod]
    public async Task Body_AtAndOverItsLimit()
    {
        await using TestServer server = await TestServer.StartAsync(configure: options => options with { HostLimits = options.HostLimits with { MaxRequestBytes = 2000 } });
        string path = "/api/v1/workspaces/" + await server.CreateWorkspaceAsync();
        using HttpResponseMessage at = await server.SendAsync(HttpMethod.Patch, path, TestServer.Json(Padded(2000)));
        Assert.AreEqual(HttpStatusCode.OK, at.StatusCode);
        using HttpResponseMessage over = await server.SendAsync(HttpMethod.Patch, path, TestServer.Json(Padded(2001)));
        _ = await TestServer.ProblemAsync(over, HttpStatusCode.RequestEntityTooLarge);

        // Without a length the bytes are counted while they arrive.
        foreach (string target in new[] { path + "/operations", "/agui" })
        {
            var content = new StreamContent(new UnknownLengthStream(Padded(2001)));
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
            using HttpResponseMessage stream = await server.SendAsync(HttpMethod.Post, target, content);
            Assert.AreEqual(target == "/agui" ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.RequestEntityTooLarge, stream.StatusCode, target);
        }

        // An address that takes no body does not read one.
        using HttpResponseMessage none = await server.SendAsync(HttpMethod.Get, path, TestServer.Json("{}"));
        Assert.AreEqual(HttpStatusCode.RequestEntityTooLarge, none.StatusCode);
    }

    [TestMethod]
    [DataRow("depth")]
    [DataRow("string")]
    [DataRow("array")]
    public async Task Operations_PassTheGuard(string kind)
    {
        await using TestServer server = await TestServer.StartAsync(
            configure: options => options with { HostLimits = options.HostLimits with { MaxJsonDepth = 8, MaxJsonStringBytes = 100, MaxJsonArrayItems = 10 } });
        string path = "/api/v1/workspaces/" + await server.CreateWorkspaceAsync() + "/operations";
        string value = kind switch
        {
            "depth" => new string('[', 9) + new string(']', 9),
            "string" => "\"" + new string('x', 101) + "\"",
            _ => "[" + string.Join(',', Enumerable.Repeat("1", 11)) + "]",
        };
        using HttpResponseMessage refused = await server.SendAsync(HttpMethod.Post, path, TestServer.Json("{\"ops\":" + value + "}"));
        _ = await TestServer.ProblemAsync(refused, HttpStatusCode.RequestEntityTooLarge, "PSA4110");
    }

    [TestMethod]
    public void Limiter_ForgetsPeopleWhoAreGone()
    {
        var clock = new TestClock();
        var limiter = new RunLimiter(TestServer.OptionsFor("none"), clock);
        for (int i = 0; i < 1000; i++)
        {
            _ = limiter.TakeRequest(new Principal("p" + i));
        }

        using IDisposable? open = limiter.TryOpen(new Principal("p0"), OpenKind.Stream);
        clock.Advance(TimeSpan.FromMinutes(2));
        _ = limiter.TakeRequest(new Principal("other"));
        Assert.AreEqual(2, limiter.AccountCount);
    }

    private static string Padded(int length)
    {
        const string Body = """{"title":"x"}""";
        return Body + new string(' ', length - Body.Length);
    }

    private sealed class UnknownLengthStream(string text) : MemoryStream(System.Text.Encoding.UTF8.GetBytes(text))
    {
        public override bool CanSeek => false;
    }
}
