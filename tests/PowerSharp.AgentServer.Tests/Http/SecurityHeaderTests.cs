// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using PowerSharp.AgentServer.Http;
using PowerSharp.AgentServer.Tests.Auth;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Http;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-356")]
public sealed class SecurityHeaderTests
{
    [TestMethod]
    public async Task EveryAnswer_HasTheHeaders()
    {
        using var root = new TestTempDirectory();
        _ = root.WriteAllText("web/index.html", "<!doctype html>");
        await using TestServer server = await TestServer.StartAsync(configure: options => options with { WebRoot = root.GetPath("web") });
        string workspace = await server.CreateWorkspaceAsync();
        (string Path, string Token, HttpStatusCode Status)[] requests =
        [
            ("/", string.Empty, HttpStatusCode.OK),
            ("/healthz", string.Empty, HttpStatusCode.OK),
            ("/api/v1/workspaces", TestServer.Ann, HttpStatusCode.OK),
            ("/api/v1/workspaces/" + workspace + "/deck", TestServer.Ann, HttpStatusCode.OK),
            ("/api/v1/workspaces/" + workspace + "/events", TestServer.Ann, HttpStatusCode.OK),
            ("/api/v1/workspaces/none", TestServer.Ann, HttpStatusCode.NotFound),
            ("/api/v1/workspaces", string.Empty, HttpStatusCode.Unauthorized),
            ("/none.js", string.Empty, HttpStatusCode.NotFound),
            ("/healthz?token=x", string.Empty, HttpStatusCode.BadRequest),
            ("http://evil.example.com/", string.Empty, HttpStatusCode.MisdirectedRequest),
        ];
        foreach ((string path, string token, HttpStatusCode status) in requests)
        {
            using HttpRequestMessage request = TestServer.Request(HttpMethod.Get, path, token: token);
            using HttpResponseMessage answer = await server.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            Assert.AreEqual(status, answer.StatusCode, path);
            Assert.AreEqual("nosniff", Header(answer, "X-Content-Type-Options"), path);
            Assert.AreEqual("no-referrer", Header(answer, "Referrer-Policy"), path);
            Assert.AreEqual("same-origin", Header(answer, "Cross-Origin-Opener-Policy"), path);
            Assert.AreEqual("same-origin", Header(answer, "Cross-Origin-Resource-Policy"), path);
            Assert.Contains("frame-ancestors 'none'", Header(answer, "Content-Security-Policy")!, path);
            Assert.IsNull(Header(answer, "Strict-Transport-Security"), path);
        }
    }

    [TestMethod]
    public async Task Policy_OfTheApp_IsThatOfTheSpec()
    {
        const string Policy = "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' blob: data:; font-src 'self'; connect-src {0}; frame-ancestors 'none'; object-src 'none'; base-uri 'self'; form-action 'self'";
        Assert.AreEqual(Policy.Replace("{0}", "'self'", StringComparison.Ordinal), SecurityHeaders.AppPolicy(null));
        using var issuer = new TestIssuer();
        await using TestServer server = await issuer.StartAsync();
        using HttpResponseMessage page = await server.SendAsync(HttpMethod.Get, "/", token: string.Empty);
        Assert.AreEqual(Policy.Replace("{0}", "'self' https://login.example.com", StringComparison.Ordinal), Header(page, "Content-Security-Policy"));
    }

    [TestMethod]
    public async Task Tls_IsAskedForAlwaysWhenItIsThere()
    {
        await using (TestServer server = await TestServer.StartAsync())
        {
            using HttpResponseMessage secure = await server.SendAsync(HttpMethod.Get, "https://localhost/healthz");
            Assert.StartsWith("max-age=", Header(secure, "Strict-Transport-Security")!);
        }

        await using TestServer behind = await TestServer.StartAsync(configure: options => options with { TlsTerminatedByProxy = true });
        using HttpResponseMessage answer = await behind.SendAsync(HttpMethod.Get, "/healthz");
        Assert.StartsWith("max-age=", Header(answer, "Strict-Transport-Security")!);
    }

    private static string? Header(HttpResponseMessage answer, string name)
    {
        return answer.Headers.TryGetValues(name, out IEnumerable<string>? values) ? values.Single() : null;
    }
}
