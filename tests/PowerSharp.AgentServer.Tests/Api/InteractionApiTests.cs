// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Api;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-351")]
public sealed class InteractionApiTests
{
    [TestMethod]
    public async Task Interaction_IsGivenInFullWithItsPictures()
    {
        await using TestServer server = await TestServer.StartAsync(EndpointCases.AskScript().CreateClient());
        World world = await World.CreateAsync(server);
        string path = "/api/v1/workspaces/" + world.Workspace + "/interactions/" + world.Interaction;
        JsonElement interaction = await server.CallAsync(HttpMethod.Get, path);
        Assert.AreEqual(world.Interaction, interaction.GetProperty("id").GetString());
        Assert.AreEqual("approval", interaction.GetProperty("kind").GetString());
        using HttpResponseMessage preview = await server.SendAsync(HttpMethod.Get, path + "/previews/0");
        Assert.AreEqual(HttpStatusCode.OK, preview.StatusCode, await preview.Content.ReadAsStringAsync());
        Assert.AreEqual("image/png", preview.Content.Headers.ContentType?.MediaType);
        Assert.IsTrue(preview.Headers.CacheControl!.NoStore);
        foreach (string wrong in new[] { "/previews/99", "/previews/-1", "/previews/x", "x" })
        {
            using HttpResponseMessage refused = await server.SendAsync(HttpMethod.Get, path + wrong);
            Assert.IsTrue(refused.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest, wrong + refused.StatusCode);
        }
    }
}
