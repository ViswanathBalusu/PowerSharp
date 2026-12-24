// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.Extensions.AI;
using PowerSharp.AgentServer.Models;
using PowerSharp.AgentServer.Tests.Auth;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-361")]
[Requirement("FR-AGT-366")]
[DoNotParallelize]
public sealed class LogContentTests
{
    private const string Canary = "CANARY";

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Scenarios_LeaveNoContentInLogsAndTelemetry(bool logContent)
    {
        var telemetry = new List<string>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name.StartsWith("PowerSharp", StringComparison.Ordinal) || source.Name.StartsWith("Microsoft", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                lock (telemetry)
                {
                    telemetry.Add(activity.DisplayName + " " + activity.StatusDescription + " " + string.Join(' ', activity.TagObjects.Select(tag => tag.Key + "=" + tag.Value))
                        + string.Join(' ', activity.Events.Select(item => item.Name + string.Join(' ', item.Tags.Select(tag => tag.Key + "=" + tag.Value)))));
                }
            },
        };
        ActivitySource.AddActivityListener(listener);

        using var issuer = new TestIssuer();
        var model = new ModelOptions(new Uri("https://models.example.com/v1"), "m", new ServerSecret(Canary + "-key"), null);
        using var client = new OpenAiCompatibleChatClient(model, new FailingService());
        await using TestServer server = await issuer.StartAsync(options => options with { Model = model, LogContent = logContent }, client);
        string token = issuer.Token(server.Clock.GetUtcNow(), change: claims => claims["note"] = Canary + "-claim");
        string workspace = await server.CreateWorkspaceAsync(Canary + "-title", token);
        string path = "/api/v1/workspaces/" + workspace;
        long version = await server.VersionAsync(workspace, token);
        using (HttpResponseMessage edit = await server.SendAsync(
            HttpMethod.Post, path + "/operations", TestServer.Json(TestServer.Envelope(version, """{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"CANARY-deck"}}""")), token))
        {
            Assert.AreEqual(HttpStatusCode.OK, edit.StatusCode);
        }

        using (HttpResponseMessage file = await server.SendAsync(HttpMethod.Post, path + "/files", TestServer.File([0, 1, 2], Canary + "-file.bin"), token))
        {
            Assert.AreEqual(HttpStatusCode.UnsupportedMediaType, file.StatusCode);
        }

        // The views of the deck, its changes and its snapshots carry its content too.
        long changed = await server.VersionAsync(workspace, token);
        string guard = "{\"ifMatchVersion\":" + changed.ToString(CultureInfo.InvariantCulture);
        foreach ((string call, HttpContent? body) in new (string, HttpContent?)[]
        {
            ("/checkpoints", TestServer.Json(guard + ",\"name\":\"CANARY-name\"}")), ("/snapshots", null), ("/changes", null), ("/lint", null), ("/slides/256/view", null),
            ("/slides/256/diff?snapshot=1", null), ("/slides/256/diff?snapshot=7", null), ("/snapshots/1/restore", TestServer.Json(guard + "}")), ("/snapshots/7/restore", TestServer.Json(guard + "}")),
        })
        {
            using HttpResponseMessage answer = await server.SendAsync(body is null ? HttpMethod.Get : HttpMethod.Post, path + call, body, token);
            Assert.AreEqual(!call.Contains('7', StringComparison.Ordinal), answer.IsSuccessStatusCode, call + " " + await answer.Content.ReadAsStringAsync());
        }

        string thread = await server.CreateThreadAsync(workspace, token);
        using (HttpRequestMessage request = TestServer.Request(HttpMethod.Post, "/agui", TestServer.RunInput(thread, Canary + "-prompt"), token))
        {
            // The host tries again after some time, which only passes when the clock of the test is moved.
            Task<HttpResponseMessage> answer = server.Client.SendAsync(request);
            for (int i = 0; i < 100 && !answer.IsCompleted; i++)
            {
                await TestWait.ForAsync(answer, 50);
                server.Clock.Advance(TimeSpan.FromSeconds(2));
            }

            using HttpResponseMessage run = await answer;
            string stream = await run.Content.ReadAsStringAsync();
            Assert.Contains("RUN_ERROR", stream);
            Assert.DoesNotContain(Canary + "-key", stream);
            Assert.DoesNotContain(Canary + "-service", stream);
        }

        foreach (string wrong in new[] { "/api/v1/" + Canary, path + "?" + Canary + "=1", "/api/v1/workspaces/" + Canary })
        {
            using HttpResponseMessage answer = await server.SendAsync(HttpMethod.Get, wrong, token: token);
            Assert.IsFalse(answer.IsSuccessStatusCode);
        }

        using (HttpResponseMessage answer = await server.SendAsync(HttpMethod.Get, path, token: token + Canary))
        {
            Assert.AreEqual(HttpStatusCode.Unauthorized, answer.StatusCode);
        }

        // The host tells the operator of a failure after the last event of the run, so the client can have its answer first.
        await TestWait.UntilAsync(() => server.Log.Lines.Any(line => line.Contains("failed because of", StringComparison.Ordinal)));
        string log = string.Join('\n', server.Log.Lines);
        Assert.Contains("failed because of HttpRequestException", log, "The failure of the run is there, by its type.");
        Assert.Contains(workspace, log);
        string all = log + "\n" + string.Join('\n', telemetry);
        Assert.DoesNotContain(token, all);
        Assert.DoesNotContain(Canary + "-key", all);
        if (!logContent)
        {
            Assert.DoesNotContain(Canary, all);
            Assert.DoesNotContain("models.example.com", all);
            Assert.DoesNotContain("   at ", log);
        }
    }

    [TestMethod]
    public void Secrets_ShowNothingOfThemselves()
    {
        var secret = new ServerSecret(Canary);
        Assert.DoesNotContain(Canary, secret.ToString());
        Assert.DoesNotContain(Canary, new ModelOptions(new Uri("https://models.example.com"), "m", secret, null).ToString());
        Assert.AreNotEqual(Canary, System.Text.Json.JsonSerializer.Serialize(secret).Trim('"'));
    }

    private sealed class FailingService : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual(Canary + "-key", request.Headers.Authorization?.Parameter);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent("{\"error\":{\"message\":\"CANARY-service rejected " + request.Headers.Authorization + "\"}}", Encoding.UTF8, "application/json"),
            });
        }
    }
}
