// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Http;
using PowerSharp.Ai.TestKit;

namespace PowerSharp.AgentServer.Tests;

/// <summary>The endpoints of the server as its route table has them, and a world with one resource of every kind.</summary>
internal static class EndpointCases
{
    /// <summary>Gets every endpoint with its method. "GET /x" is one.</summary>
    internal static SortedDictionary<string, EndpointRules> Of(TestServer server)
    {
        var result = new SortedDictionary<string, EndpointRules>(StringComparer.Ordinal);
        foreach (RouteEndpoint endpoint in server.Http.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
        {
            EndpointRules? rules = endpoint.Metadata.GetMetadata<EndpointRules>();
            Assert.IsNotNull(rules, endpoint.DisplayName);
            foreach (string method in endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["*"])
            {
                result.Add(method + " /" + endpoint.RoutePattern.RawText!.TrimStart('/'), rules);
            }
        }

        return result;
    }

    internal static ChatScript AskScript()
    {
        return new ChatScript().Turn(turn => turn.RespondWithFunctionCall(
            "apply_operations", new Dictionary<string, object?> { ["ops"] = JsonElement.Parse("""[{"op":"deleteSlide","slides":["slide:256"]}]""") }, "call-1"));
    }
}

/// <summary>A workspace of Ann with a slide, a thread, a run that waits for an approval, an artifact and an upload.</summary>
internal sealed record World(string Workspace, string Slide, string Thread, string Run, string Interaction, string Artifact, string Upload)
{
    internal static async Task<World> CreateAsync(TestServer server)
    {
        string workspace = await server.CreateWorkspaceAsync();
        string slide = await server.AddSlideAsync(workspace);
        Assert.AreEqual("256", slide);
        _ = await server.AddSlideAsync(workspace, "Two");
        string path = "/api/v1/workspaces/" + workspace;
        JsonElement export = await server.CallAsync(HttpMethod.Post, path + "/exports", """{"format":"markdown","output":{"target":"deck.md"}}""", HttpStatusCode.Created);
        using HttpResponseMessage file = await server.SendAsync(HttpMethod.Post, path + "/files", TestServer.File("Notes"u8.ToArray(), "notes.txt"));
        JsonElement upload = await TestServer.ReadAsync(file, HttpStatusCode.Created);
        string thread = await server.CreateThreadAsync(workspace);
        using HttpResponseMessage run = await server.StartRunAsync(thread);
        _ = await run.Content.ReadAsStringAsync();
        AgentUiState state = await server.Host.GetStateAsync(new Principal("ann"), workspace);
        Assert.AreEqual(RunState.Waiting, state.Run?.State);
        return new World(
            workspace, slide, thread, state.Run!.Id, state.Interactions.Single().Id, export.GetProperty("artifact").GetProperty("id").GetString()!, upload.GetProperty("id").GetString()!);
    }

    /// <summary>Fills the parameters of a route.</summary>
    internal string Fill(string route)
    {
        return new StringBuilder(route)
            .Replace("{id}", Workspace).Replace("{slideId}", Slide).Replace("{threadId}", Thread).Replace("{runId}", Run)
            .Replace("{interactionId}", Interaction).Replace("{artifactId}", Artifact).Replace("{number}", "0").Replace("{snapshot}", "1").Replace("/diff", "/diff?snapshot=1").ToString();
    }

    /// <summary>Gives a body with which the owner's call of an endpoint succeeds.</summary>
    internal HttpContent? Body(string endpoint, long version)
    {
        string v = version.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return endpoint.Split('/')[^1] switch
        {
            _ when endpoint == "POST /agui" => TestServer.RunInput(Thread, run: "other", message: "other", workspace: Workspace),
            _ when endpoint.StartsWith("PATCH ", StringComparison.Ordinal) => TestServer.Json("""{"title":"Changed"}"""),
            "operations" => TestServer.Json(TestServer.Envelope(version, """{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"Foreign"}}""")),
            "undo" or "redo" or "restore" => TestServer.Json("{\"ifMatchVersion\":" + v + "}"),
            "checkpoints" => TestServer.Json("{\"ifMatchVersion\":" + v + ",\"name\":\"x\"}"),
            "exports" => TestServer.Json("""{"format":"markdown","output":{"target":"other.md"}}"""),
            "files" => TestServer.File("Other notes"u8.ToArray(), "other.txt"),
            "workspaces" when endpoint.StartsWith("POST ", StringComparison.Ordinal) => TestServer.Json("{}"),
            _ => null,
        };
    }
}
