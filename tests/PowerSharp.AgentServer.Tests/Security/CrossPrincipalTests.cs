// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Http;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Security;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AGT-009")]
[Requirement("SR-AGT-030")]
[Requirement("SR-AGT-031")]
public sealed class CrossPrincipalTests
{
    // The endpoints whose address names no resource. A new one without an ID belongs here, and into the test of what it gives.
    private static readonly string[] s_withoutId = ["GET /agui/capabilities", "GET /api/v1/config", "GET /api/v1/templates", "GET /api/v1/workspaces", "GET /healthz", "GET /readyz", "POST /api/v1/workspaces"];

    [TestMethod]
    public async Task EveryEndpoint_WithTheIdsOfAnother_IsAsIfTheyWereNotThere()
    {
        await using TestServer server = await TestServer.StartAsync(EndpointCases.AskScript().CreateClient());
        World world = await World.CreateAsync(server);
        var ann = new Principal("ann");
        AgentUiState before = await server.Host.GetStateAsync(ann, world.Workspace);
        int count = 0;
        foreach ((string endpoint, EndpointRules rules) in EndpointCases.Of(server))
        {
            if (s_withoutId.Contains(endpoint))
            {
                continue;
            }

            Assert.IsFalse(rules.IsPublic, endpoint);
            Assert.IsTrue(endpoint == "POST /agui" || endpoint.Contains('{', StringComparison.Ordinal), endpoint);
            using HttpResponseMessage foreign = await SendAsync(server, endpoint, world, before.Workspace.Version);
            string text = await foreign.Content.ReadAsStringAsync();
            Assert.AreEqual(HttpStatusCode.NotFound, foreign.StatusCode, endpoint + " " + text);

            // The answer is that for an ID which nobody has.
            World nobody = world with { Workspace = "w_00000000000000000000000000000000", Thread = "t_00000000000000000000000000000000", Run = "r_00000000000000000000000000000000" };
            using HttpResponseMessage none = await SendAsync(server, endpoint, nobody, before.Workspace.Version);
            Assert.AreEqual(await none.Content.ReadAsStringAsync(), text, endpoint);
            count++;
        }

        Assert.IsGreaterThan(20, count);
        AgentUiState after = await server.Host.GetStateAsync(ann, world.Workspace);
        Assert.AreEqual(before.ToJson(), after.ToJson());
        Assert.AreEqual(0, (await server.CallAsync(HttpMethod.Get, "/api/v1/workspaces", token: TestServer.Bob)).GetProperty("workspaces").GetArrayLength());
    }

    // Without the wait an endpoint that keeps the request open would only show as a test that takes too long.
    private static async Task<HttpResponseMessage> SendAsync(TestServer server, string endpoint, World world, long version)
    {
        string[] parts = endpoint.Split(' ');
        try
        {
            return await server.SendAsync(new HttpMethod(parts[0]), world.Fill(parts[1]), world.Body(endpoint, version), TestServer.Bob).WaitAsync(TimeSpan.FromSeconds(3));
        }
        catch (TimeoutException)
        {
            throw new AssertFailedException(endpoint + " does not answer for the IDs of " + (world.Workspace.EndsWith("0000", StringComparison.Ordinal) ? "nobody." : "another person."));
        }
    }

    [TestMethod]
    [Requirement("FR-AGT-204")]
    public async Task Run_InTheThreadOfAnother_IsARunInAThreadOfOnesOwn()
    {
        await using TestServer server = await TestServer.StartAsync(EndpointCases.AskScript().Respond("For Bob.").CreateClient());
        World world = await World.CreateAsync(server);
        var ann = new Principal("ann");
        AgentUiState before = await server.Host.GetStateAsync(ann, world.Workspace);
        using HttpResponseMessage run = await server.StartRunAsync(world.Thread, TestServer.Bob);
        string stream = await run.Content.ReadAsStringAsync();
        Assert.Contains("For Bob.", stream);
        Assert.DoesNotContain(world.Workspace, stream);
        string own = (await server.Host.Workspaces.ListAsync(new Principal("bob"))).Single().Id;
        Assert.AreNotEqual(world.Workspace, own);
        Assert.AreEqual(before.ToJson(), (await server.Host.GetStateAsync(ann, world.Workspace)).ToJson());
    }

    [TestMethod]
    public async Task ResourcesOfOneWorkspace_AreNotThereInAnotherOfTheSamePerson()
    {
        await using TestServer server = await TestServer.StartAsync(EndpointCases.AskScript().CreateClient());
        World world = await World.CreateAsync(server);
        World mixed = world with { Workspace = await server.CreateWorkspaceAsync() };
        foreach (string path in new[] { "/threads/{threadId}", "/artifacts/{artifactId}", "/interactions/{interactionId}", "/interactions/{interactionId}/previews/{number}", "/slides/{slideId}/image" })
        {
            using HttpResponseMessage answer = await server.SendAsync(HttpMethod.Get, mixed.Fill("/api/v1/workspaces/{id}" + path));
            Assert.AreEqual(HttpStatusCode.NotFound, answer.StatusCode, path);
        }
    }

    [TestMethod]
    public async Task EveryEndpoint_WithoutAToken_IsRefusedUnlessItIsPublic()
    {
        await using TestServer server = await TestServer.StartAsync();
        var open = new List<string>();
        foreach ((string endpoint, EndpointRules rules) in EndpointCases.Of(server))
        {
            string[] parts = endpoint.Split(' ');
            using HttpResponseMessage answer = await server.SendAsync(new HttpMethod(parts[0]), parts[1].Replace("{", string.Empty, StringComparison.Ordinal).Replace("}", string.Empty, StringComparison.Ordinal), token: string.Empty);
            if (answer.StatusCode != HttpStatusCode.Unauthorized)
            {
                open.Add(endpoint);
            }

            Assert.AreEqual(rules.IsPublic, answer.StatusCode != HttpStatusCode.Unauthorized, endpoint);
        }

        CollectionAssert.AreEqual((string[])["GET /healthz", "GET /readyz"], open);
    }
}
