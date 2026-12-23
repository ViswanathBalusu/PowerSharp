// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using PowerSharp.Mcp.Auth;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Auth;

[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-AIS-123")]
public sealed class ProtectedResourceMetadataTests
{
    [TestMethod]
    [DataRow("https://a.example.com", "/.well-known/oauth-protected-resource")]
    [DataRow("https://a.example.com/mcp", "/.well-known/oauth-protected-resource/mcp")]
    [DataRow("https://a.example.com/team/mcp", "/.well-known/oauth-protected-resource/team/mcp")]
    public void Path_PutsTheWellKnownNameFirst(string resource, string path)
    {
        Assert.AreEqual(path, ProtectedResourceMetadata.PathOf(new Uri(resource)));
        Assert.AreEqual("https://a.example.com" + path, ProtectedResourceMetadata.AddressOf(new Uri(resource)));
    }

    [TestMethod]
    public async Task Metadata_IsForEverybody_AndNamesTheIssuer()
    {
        using var issuer = new TestIssuer();
        await using HttpTestServer server = await HttpTestServer.StartAsync(http: new McpHttpOptions { Authorization = issuer.Authorization() });
        JsonElement metadata = await server.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, new Uri(server.Address, "/.well-known/oauth-protected-resource/mcp")), HttpStatusCode.OK);
        Assert.AreEqual(TestIssuer.Resource, metadata.GetProperty("resource").GetString());
        Assert.AreEqual(TestIssuer.Issuer, metadata.GetProperty("authorization_servers")[0].GetString());
        Assert.AreEqual("""["slides:read","slides:write","slides:export"]""", metadata.GetProperty("scopes_supported").GetRawText());
        Assert.AreEqual("""["header"]""", metadata.GetProperty("bearer_methods_supported").GetRawText());
    }

    [TestMethod]
    public async Task Request_WithoutAValidToken_IsChallenged()
    {
        using var issuer = new TestIssuer();
        using var stranger = new TestIssuer();
        await using HttpTestServer server = await HttpTestServer.StartAsync(http: new McpHttpOptions { Authorization = issuer.Authorization() });
        const string Metadata = "resource_metadata=\"https://slides.example.com/.well-known/oauth-protected-resource/mcp\"";

        using HttpResponseMessage without = await server.Http.SendAsync(server.Request("tools/list"));
        Assert.AreEqual(HttpStatusCode.Unauthorized, without.StatusCode);
        Assert.AreEqual("Bearer scope=\"slides:read\", " + Metadata, without.Headers.WwwAuthenticate.Single().ToString());

        foreach (string token in new[] { "abc", stranger.Token() })
        {
            using HttpResponseMessage response = await server.Http.SendAsync(server.Request("tools/list", token: token));
            Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
            string challenge = response.Headers.WwwAuthenticate.Single().ToString();
            Assert.AreEqual("Bearer error=\"invalid_token\", " + Metadata, challenge);
            Assert.AreEqual(string.Empty, await response.Content.ReadAsStringAsync());
        }

        // A token in the address would end up in logs, so it does not count (RFC 6750 section 5.3).
        HttpRequestMessage query = server.Request("tools/list");
        query.RequestUri = new Uri(server.Address + "?access_token=" + issuer.Token());
        _ = await server.SendAsync(query, HttpStatusCode.Unauthorized);
        _ = await server.SendAsync(server.Request("tools/list", token: issuer.Token()), HttpStatusCode.OK);
    }

    [TestMethod]
    public async Task Keys_ThatCannotBeFetched_LetNobodyIn()
    {
        using var issuer = new TestIssuer();
        var reported = new List<Exception>();
        McpAuthorizationOptions authorization = issuer.Authorization() with
        {
            Validator = new JwtTokenValidator(new JwtTokenValidatorOptions { Issuer = TestIssuer.Issuer, Audience = TestIssuer.Resource, FetchKeys = static _ => throw new IOException("down") }),
        };
        var options = new PowerSharpMcpServerOptions { Tools = new Ai.ToolsetOptions { UnexpectedError = (exception, _) => reported.Add(exception) } };
        await using HttpTestServer server = await HttpTestServer.StartAsync(options, new McpHttpOptions { Authorization = authorization });
        string token = issuer.Token();
        _ = await server.SendAsync(server.Request("tools/list", token: token), HttpStatusCode.ServiceUnavailable);
        Assert.HasCount(1, reported);
        Assert.DoesNotContain(token, reported[0].ToString());
    }

    [TestMethod]
    [DataRow("http://slides.example.com/mcp")]
    [DataRow("https://slides.example.com/mcp?x=1")]
    [DataRow("https://slides.example.com/mcp#x")]
    [DataRow("https://user@slides.example.com/mcp")]
    public void Resource_ThatIsNotSecure_IsRefused(string resource)
    {
        using var issuer = new TestIssuer();
        McpAuthorizationOptions options = issuer.Authorization() with { Resource = new Uri(resource) };
        Assert.AreEqual("Resource", Assert.ThrowsExactly<ArgumentException>(options.Validate).ParamName);
    }
}
