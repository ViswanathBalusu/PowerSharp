// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using PowerSharp.AgentServer.Tests.Auth;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Api;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-361")]
[Requirement("FR-AGT-513")]
public sealed class ConfigEndpointTests
{
    [TestMethod]
    public async Task Config_HasTheListedMembersOnly()
    {
        using var issuer = new TestIssuer();
        await using TestServer server = await issuer.StartAsync(
            options => options with
            {
                Model = new ModelOptions(new Uri("https://models.CANARY.example.com/v1"), "CANARY-name", new ServerSecret("CANARY-key"), "Shown name"),
                Bearer = options.Bearer! with { KeysAddress = new Uri("https://login.example.com/CANARY"), PrincipalClaim = "CANARYclaim" },
                DataRoot = options.DataRoot + "-CANARY",
            });
        // FR-AGT-353 lists what needs no token, and the settings are not in that list.
        using HttpResponseMessage none = await server.SendAsync(HttpMethod.Get, "/api/v1/config", token: string.Empty);
        Assert.AreEqual(HttpStatusCode.Unauthorized, none.StatusCode);
        JsonElement config = await server.CallAsync(HttpMethod.Get, "/api/v1/config", token: issuer.Token(server.Clock.GetUtcNow(), change: claims => claims["CANARYclaim"] = "ann"));
        CollectionAssert.AreEquivalent(
            (string[])["version", "authentication", "model", "doors", "limits", "exportFormats"], config.EnumerateObject().Select(member => member.Name).ToArray());
        JsonElement authentication = config.GetProperty("authentication");
        Assert.AreEqual("bearer", authentication.GetProperty("mode").GetString());
        Assert.AreEqual("https://login.example.com", authentication.GetProperty("authority").GetString());
        Assert.AreEqual("web-app", authentication.GetProperty("clientId").GetString());
        Assert.AreEqual("Shown name", config.GetProperty("model").GetProperty("displayName").GetString());
        Assert.AreEqual(2, config.GetProperty("limits").GetProperty("runsPerPrincipal").GetInt32());
        Assert.DoesNotContain("CANARY", config.GetRawText());
    }

    [TestMethod]
    public async Task Config_OfLoopbackWithoutAModel()
    {
        await using TestServer server = await TestServer.StartAsync();
        JsonElement config = await server.CallAsync(HttpMethod.Get, "/api/v1/config");
        Assert.AreEqual("loopback", config.GetProperty("authentication").GetProperty("mode").GetString());
        Assert.IsFalse(config.TryGetProperty("model", out _));
        await using TestServer with = await TestServer.StartAsync(new ChatScript().CreateClient());
        Assert.AreEqual("Test model", (await with.CallAsync(HttpMethod.Get, "/api/v1/config")).GetProperty("model").GetProperty("displayName").GetString());
    }
}
