// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Auth;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-354")]
public sealed class ScopeTests
{
    private const string MetadataPath = "/.well-known/oauth-protected-resource";

    private static readonly string[] s_scopes = ["slides:read", "slides:write", "slides:export"];

    [TestMethod]
    public async Task Metadata_IsThereForEverybodyInTheBearerMode()
    {
        using var issuer = new TestIssuer();
        await using TestServer server = await issuer.StartAsync();
        JsonElement metadata = await server.CallAsync(HttpMethod.Get, MetadataPath, token: string.Empty);
        Assert.AreEqual("https://slides.example.com", metadata.GetProperty("resource").GetString());
        Assert.AreEqual("https://login.example.com", metadata.GetProperty("authorization_servers")[0].GetString());
        Assert.AreEqual("header", metadata.GetProperty("bearer_methods_supported")[0].GetString());
        CollectionAssert.AreEqual(
            (string[])["slides:read", "slides:write", "slides:export"], metadata.GetProperty("scopes_supported").EnumerateArray().Select(scope => scope.GetString()).ToArray());

        await using TestServer loopback = await TestServer.StartAsync();
        using HttpResponseMessage none = await loopback.SendAsync(HttpMethod.Get, MetadataPath, token: string.Empty);
        Assert.AreEqual(HttpStatusCode.NotFound, none.StatusCode);
    }

    [TestMethod]
    public async Task Challenge_NamesTheMetadataAndTheScope()
    {
        using var issuer = new TestIssuer();
        await using TestServer server = await issuer.StartAsync();
        using HttpResponseMessage missing = await server.SendAsync(HttpMethod.Get, "/api/v1/workspaces", token: string.Empty);
        Assert.AreEqual(HttpStatusCode.Unauthorized, missing.StatusCode);
        Assert.AreEqual("Bearer scope=\"slides:read\", resource_metadata=\"https://slides.example.com" + MetadataPath + "\"", missing.Headers.WwwAuthenticate.Single().ToString());
    }

    [TestMethod]
    [DataRow("GET", "/api/v1/workspaces", "slides:read")]
    [DataRow("GET", "/api/v1/workspaces/w_1/events", "slides:read")]
    [DataRow("POST", "/api/v1/workspaces", "slides:write")]
    [DataRow("POST", "/api/v1/workspaces/w_1/operations", "slides:write")]
    [DataRow("POST", "/api/v1/runs/r_1/cancel", "slides:write")]
    [DataRow("DELETE", "/api/v1/workspaces/w_1", "slides:write")]
    [DataRow("POST", "/api/v1/workspaces/w_1/exports", "slides:export")]
    [DataRow("GET", "/api/v1/workspaces/w_1/deck", "slides:export")]
    [DataRow("GET", "/api/v1/workspaces/w_1/artifacts/a_1", "slides:export")]
    [DataRow("POST", "/agui", "slides:write")]
    [DataRow("POST", "/agui", "slides:export")]
    public async Task Group_NeedsItsScope(string method, string path, string scope)
    {
        using var issuer = new TestIssuer();
        await using TestServer server = await issuer.StartAsync();
        DateTimeOffset now = server.Clock.GetUtcNow();
        string rest = string.Join(' ', s_scopes.Where(item => item != scope));
        using HttpResponseMessage without = await server.SendAsync(new HttpMethod(method), path, token: issuer.Token(now, scope: rest));
        _ = await TestServer.ProblemAsync(without, HttpStatusCode.Forbidden);
        string challenge = without.Headers.WwwAuthenticate.Single().ToString();
        Assert.Contains("error=\"insufficient_scope\"", challenge);
        Assert.Contains(scope, challenge);
        using HttpResponseMessage with = await server.SendAsync(new HttpMethod(method), path, token: issuer.Token(now));
        Assert.IsFalse(with.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized, with.StatusCode.ToString());
    }
}
