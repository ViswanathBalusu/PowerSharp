// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using PowerSharp.AgentServer.Http;
using PowerSharp.Agents;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests;

/// <summary>Every endpoint either leaves the decks as they are or ends in a call of the host that changes one with its history (spec 41 §4.7).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AGT-019")]
[Requirement("FR-AGT-351")]
public sealed class EndpointMutationPathTests
{
    // The endpoints that change a deck, with the call of the host that does it. A new endpoint that does belongs here.
    private static readonly SortedDictionary<string, string> s_changing = new(StringComparer.Ordinal)
    {
        ["DELETE /api/v1/workspaces/{id}"] = "IWorkspaceCatalog.DeleteAsync",
        ["POST /agui"] = "AgentHost.StartRunAsync",
        ["POST /api/v1/workspaces"] = "IWorkspaceCatalog.CreateAsync",
        ["POST /api/v1/workspaces/{id}/operations"] = "AgentHost.ApplyUserEditAsync",
        ["POST /api/v1/workspaces/{id}/redo"] = "AgentHost.RedoAsync",
        ["POST /api/v1/workspaces/{id}/snapshots/{snapshot}/restore"] = "AgentHost.RestoreSnapshotAsync",
        ["POST /api/v1/workspaces/{id}/undo"] = "AgentHost.UndoAsync",
    };

    [TestMethod]
    public async Task EveryEndpoint_IsReadOnlyOrACallOfTheHost()
    {
        await using TestServer server = await TestServer.StartAsync(EndpointCases.AskScript().CreateClient());
        SortedDictionary<string, EndpointRules> endpoints = EndpointCases.Of(server);
        CollectionAssert.AreEqual(s_changing.Keys, endpoints.Where(item => item.Value.Effect == DeckEffect.Deck).Select(item => item.Key).ToArray());
        foreach ((string endpoint, EndpointRules rules) in endpoints)
        {
            bool isRead = endpoint.StartsWith("GET ", StringComparison.Ordinal);
            Assert.AreEqual(isRead, rules.Effect == DeckEffect.None, endpoint);
            Assert.IsTrue(isRead || rules.Access.HasFlag(AccessGroups.Write) || rules.Access.HasFlag(AccessGroups.Export), endpoint);
        }

        // The rest is called and the deck stays as it is, whatever the rules say.
        World world = await World.CreateAsync(server);
        var ann = new Principal("ann");
        AgentUiState before = await server.Host.GetStateAsync(ann, world.Workspace);
        foreach ((string endpoint, EndpointRules rules) in endpoints.Where(item => item.Value.Effect != DeckEffect.Deck))
        {
            string[] parts = endpoint.Split(' ');
            using HttpRequestMessage request = TestServer.Request(new HttpMethod(parts[0]), world.Fill(parts[1]), world.Body(endpoint, before.Workspace.Version));
            using HttpResponseMessage answer = await server.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            Assert.IsLessThan(500, (int)answer.StatusCode, endpoint);
            AgentUiState after = await server.Host.GetStateAsync(ann, world.Workspace);
            Assert.AreEqual(before.Workspace.Version, after.Workspace.Version, endpoint);
            Assert.AreEqual(before.Workspace.Etag, after.Workspace.Etag, endpoint);
        }
    }

    [TestMethod]
    public async Task Edits_AreChangesOfAPersonInTheHistory()
    {
        await using TestServer server = await TestServer.StartAsync();
        string workspace = await server.CreateWorkspaceAsync();
        var kinds = new List<string>();
        using EventStreamClient stream = await EventStreamClient.OpenAsync(server, workspace);
        _ = await stream.ReadAsync();
        _ = await server.AddSlideAsync(workspace);
        foreach (string action in new[] { "undo", "redo" })
        {
            _ = await server.CallAsync(
                HttpMethod.Post, "/api/v1/workspaces/" + workspace + "/" + action, "{\"ifMatchVersion\":" + await server.VersionAsync(workspace) + "}", HttpStatusCode.OK);
        }

        while (kinds.Count < 3 && await stream.ReadAsync() is { } item)
        {
            if (item.Data.TryGetProperty("change", out System.Text.Json.JsonElement change))
            {
                kinds.Add(change.GetProperty("kind").GetString() + " " + change.GetProperty("origin").GetProperty("kind").GetString());
            }
        }

        CollectionAssert.AreEqual((string[])["apply user", "undo user", "redo user"], kinds);
    }
}
