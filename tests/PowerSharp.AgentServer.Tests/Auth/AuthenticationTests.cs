// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using PowerSharp.AgentServer.Auth;
using PowerSharp.AgentServer.Http;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Auth;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-353")]
[Requirement("FR-AGT-355")]
public sealed class AuthenticationTests
{
    private const string Workspaces = "/api/v1/workspaces";

    [TestMethod]
    public async Task LoopbackToken_IsNeededAndNeverLogged()
    {
        await using TestServer server = await TestServer.StartAsync(hasFakeTokens: false);
        string token = ((LoopbackTokenAuthentication)server.Http.Services.GetRequiredService<ITokenAuthentication>()).TakeToken();
        Assert.IsGreaterThanOrEqualTo(43, token.Length, "It has 256 bits.");
        _ = await server.CallAsync(HttpMethod.Get, Workspaces, token: token);
        foreach (string wrong in new[] { string.Empty, "x", token[..^1], token + "A", token.ToLowerInvariant(), token[..^1] + (token[^1] == 'A' ? 'E' : 'A') })
        {
            using HttpResponseMessage refused = await server.SendAsync(HttpMethod.Get, Workspaces, token: wrong);
            _ = await TestServer.ProblemAsync(refused, HttpStatusCode.Unauthorized);
            Assert.StartsWith("Bearer", refused.Headers.WwwAuthenticate.ToString());
        }

        Assert.IsFalse(server.Log.Lines.Any(line => line.Contains(token, StringComparison.Ordinal)));
        _ = Assert.ThrowsExactly<InvalidOperationException>(((LoopbackTokenAuthentication)server.Http.Services.GetRequiredService<ITokenAuthentication>()).TakeToken);
    }

    [TestMethod]
    public void LoopbackToken_IsAnotherOneEachTime()
    {
        Assert.AreNotEqual(new LoopbackTokenAuthentication().TakeToken(), new LoopbackTokenAuthentication().TakeToken());
    }

    [TestMethod]
    public async Task Bearer_ValidToken_IsAcceptedAndOthersAreNot()
    {
        using var issuer = new TestIssuer();
        using var stranger = new TestIssuer();
        await using TestServer server = await issuer.StartAsync();
        DateTimeOffset now = server.Clock.GetUtcNow();
        string valid = issuer.Token(now);
        _ = await server.CallAsync(HttpMethod.Get, Workspaces, token: valid);
        string[] parts = valid.Split('.');
        string[] wrong =
        [
            issuer.Token(now.AddHours(-1)),
            stranger.Token(now),
            issuer.Token(now, change: claims => claims["iss"] = "https://other.example.com"),
            issuer.Token(now, change: claims => claims["aud"] = "https://other.example.com"),
            issuer.Token(now, change: claims => claims.Remove("sub")),
            issuer.Token(now, change: claims => claims.Remove("exp")),
            issuer.Token(now, subject: new string('x', 2000)),
            parts[0] + "." + issuer.Token(now, "bob").Split('.')[1] + "." + parts[2],
            parts[0] + "." + parts[1] + ".",
            "not-a-token",
        ];
        for (int i = 0; i < wrong.Length; i++)
        {
            using HttpResponseMessage refused = await server.SendAsync(HttpMethod.Get, Workspaces, token: wrong[i]);
            Assert.AreEqual(HttpStatusCode.Unauthorized, refused.StatusCode, "Token " + i);
            Assert.Contains("error=\"invalid_token\"", refused.Headers.WwwAuthenticate.ToString());
        }
    }

    [TestMethod]
    public async Task Bearer_TwoSubjects_AreTwoPrincipals()
    {
        using var issuer = new TestIssuer();
        await using TestServer server = await issuer.StartAsync();
        DateTimeOffset now = server.Clock.GetUtcNow();
        string workspace = await server.CreateWorkspaceAsync(token: issuer.Token(now));
        _ = await server.CallAsync(HttpMethod.Get, Workspaces + "/" + workspace, token: issuer.Token(now));
        using HttpResponseMessage foreign = await server.SendAsync(HttpMethod.Get, Workspaces + "/" + workspace, token: issuer.Token(now, "bob"));
        _ = await TestServer.ProblemAsync(foreign, HttpStatusCode.NotFound, "PSA4101");
    }

    [TestMethod]
    public async Task Bearer_ConfiguredClaim_NamesThePrincipal()
    {
        using var issuer = new TestIssuer();
        await using TestServer server = await issuer.StartAsync(options => options with { Bearer = TestIssuer.Options with { PrincipalClaim = "oid" } });
        DateTimeOffset now = server.Clock.GetUtcNow();
        string workspace = await server.CreateWorkspaceAsync(token: issuer.Token(now, "a", change: claims => claims["oid"] = "1"));
        _ = await server.CallAsync(HttpMethod.Get, Workspaces + "/" + workspace, token: issuer.Token(now, "b", change: claims => claims["oid"] = "1"));
        using HttpResponseMessage without = await server.SendAsync(HttpMethod.Get, Workspaces, token: issuer.Token(now, "a"));
        Assert.AreEqual(HttpStatusCode.Unauthorized, without.StatusCode);
    }

    [TestMethod]
    [DataRow("Basic YW5uOng=")]
    [DataRow("Bearer")]
    [DataRow("Bearer ")]
    [DataRow("ann-token")]
    public async Task Authorization_OfAnotherKind_IsNone(string value)
    {
        await using TestServer server = await TestServer.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, Workspaces);
        _ = request.Headers.TryAddWithoutValidation("Authorization", value);
        using HttpResponseMessage refused = await server.Client.SendAsync(request);
        Assert.AreEqual(HttpStatusCode.Unauthorized, refused.StatusCode);
    }

    [TestMethod]
    public async Task Keys_ThatCannotBeFetched_LetNobodyIn()
    {
        await using TestServer server = await TestServer.StartAsync(services: services => services.AddSingleton<ITokenAuthentication>(new BrokenAuthentication()));
        using HttpResponseMessage answer = await server.SendAsync(HttpMethod.Get, Workspaces);
        _ = await TestServer.ProblemAsync(answer, HttpStatusCode.ServiceUnavailable);
        Assert.Contains("HttpRequestException", string.Join('\n', server.Log.Lines));
        Assert.DoesNotContain("CANARY", string.Join('\n', server.Log.Lines));
    }

    [TestMethod]
    public async Task UnknownAddress_BelowTheApi_NeedsATokenToo()
    {
        await using TestServer server = await TestServer.StartAsync();
        foreach (string path in new[] { "/api", "/api/v1/nothing", "/api/v2/workspaces", "/mcp", "/a2a/x" })
        {
            using HttpResponseMessage stranger = await server.SendAsync(HttpMethod.Get, path, token: string.Empty);
            Assert.AreEqual(HttpStatusCode.Unauthorized, stranger.StatusCode, path);
            using HttpResponseMessage known = await server.SendAsync(HttpMethod.Get, path);
            Assert.AreEqual(HttpStatusCode.NotFound, known.StatusCode, path);
        }

        using HttpResponseMessage method = await server.SendAsync(HttpMethod.Put, Workspaces, token: string.Empty);
        Assert.AreEqual(HttpStatusCode.Unauthorized, method.StatusCode);
        using HttpResponseMessage method2 = await server.SendAsync(HttpMethod.Put, Workspaces);
        _ = await TestServer.ProblemAsync(method2, HttpStatusCode.MethodNotAllowed);
    }

    [TestMethod]
    [DataRow("http://localhost", true)]
    [DataRow("https://app.example.com", true)]
    [DataRow("http://evil.example.com", false)]
    [DataRow("https://app.example.com.evil.example.com", false)]
    [DataRow("http://localhost:81", false)]
    [DataRow("https://localhost", false)]
    [DataRow("null", false)]
    public async Task Origin_Foreign_IsRefused(string origin, bool isAllowed)
    {
        await using TestServer server = await TestServer.StartAsync(configure: options => options with { AllowedOrigins = ["https://app.example.com"] });
        foreach (string path in new[] { Workspaces, "/healthz" })
        {
            using HttpRequestMessage request = TestServer.Request(HttpMethod.Get, path);
            _ = request.Headers.TryAddWithoutValidation("Origin", origin);
            using HttpResponseMessage answer = await server.Client.SendAsync(request);
            Assert.AreEqual(isAllowed ? HttpStatusCode.OK : HttpStatusCode.Forbidden, answer.StatusCode, path);
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("http://localhost,http://evil.example.com")]
    public async Task Origin_EmptyOrSentTwice_IsRefused(string origins)
    {
        // An HttpClient does not send an empty one, so the check is called itself.
        bool isPassed = false;
        var checks = new OriginAndHostChecks(
            _ =>
            {
                isPassed = true;
                return Task.CompletedTask;
            },
            TestServer.OptionsFor("none"));
        var context = new DefaultHttpContext();
        context.Request.Scheme = "http";
        context.Request.Headers.Host = "localhost";
        context.Request.Headers["Origin"] = new Microsoft.Extensions.Primitives.StringValues(origins.Split(','));
        await checks.InvokeAsync(context);
        Assert.IsFalse(isPassed);
        Assert.AreEqual(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [TestMethod]
    [DataRow("http://evil.example.com/healthz")]
    [DataRow("http://localhost.evil.example.com/healthz")]
    [DataRow("http://127.0.0.2/api/v1/workspaces")]
    public async Task Host_OfARebindingPage_IsRefused(string address)
    {
        await using TestServer server = await TestServer.StartAsync();
        using HttpResponseMessage answer = await server.SendAsync(HttpMethod.Get, address);
        _ = await TestServer.ProblemAsync(answer, HttpStatusCode.MisdirectedRequest);
        using HttpResponseMessage own = await server.SendAsync(HttpMethod.Get, "http://127.0.0.1:5180/healthz");
        Assert.AreEqual(HttpStatusCode.OK, own.StatusCode);
    }

    [TestMethod]
    [DataRow("access_token")]
    [DataRow("token")]
    [DataRow("ACCESS_TOKEN")]
    [DataRow("key")]
    public async Task Token_InTheQuery_IsRefusedEverywhere(string name)
    {
        await using TestServer server = await TestServer.StartAsync();
        foreach (string path in new[] { Workspaces, "/healthz", "/", "/agui" })
        {
            foreach (string header in new[] { string.Empty, TestServer.Ann })
            {
                using HttpResponseMessage answer = await server.SendAsync(HttpMethod.Get, path + "?" + name + "=" + TestServer.Ann, token: header);
                string problem = (await TestServer.ProblemAsync(answer, HttpStatusCode.BadRequest)).GetRawText();
                Assert.DoesNotContain(TestServer.Ann, problem);
            }
        }

        Assert.IsFalse(server.Log.Lines.Any(line => line.Contains(TestServer.Ann, StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task NoAnswer_SetsACookieOrTakesOne()
    {
        await using TestServer server = await TestServer.StartAsync();
        foreach ((HttpMethod method, string path) in new[] { (HttpMethod.Get, Workspaces), (HttpMethod.Get, "/healthz"), (HttpMethod.Post, "/agui"), (HttpMethod.Get, "/none") })
        {
            using HttpRequestMessage request = TestServer.Request(method, path, token: string.Empty);
            request.Headers.Add("Cookie", "token=" + TestServer.Ann + "; Authorization=Bearer " + TestServer.Ann);
            using HttpResponseMessage answer = await server.Client.SendAsync(request);
            Assert.IsFalse(answer.Headers.Contains("Set-Cookie"), path);
            Assert.AreNotEqual(path == Workspaces ? HttpStatusCode.OK : HttpStatusCode.Accepted, answer.StatusCode, path);
        }
    }

    [TestMethod]
    public async Task CrossOriginAccess_IsOffUntilAnOriginIsConfigured()
    {
        await using (TestServer closed = await TestServer.StartAsync())
        {
            using HttpRequestMessage request = TestServer.Request(HttpMethod.Get, Workspaces);
            request.Headers.Add("Origin", "http://localhost");
            using HttpResponseMessage answer = await closed.Client.SendAsync(request);
            Assert.IsFalse(answer.Headers.Any(header => header.Key.StartsWith("Access-Control", StringComparison.OrdinalIgnoreCase)));
        }

        await using TestServer open = await TestServer.StartAsync(configure: options => options with { AllowedOrigins = ["https://app.example.com"] });
        using var ask = new HttpRequestMessage(HttpMethod.Options, Workspaces);
        ask.Headers.Add("Origin", "https://app.example.com");
        ask.Headers.Add("Access-Control-Request-Method", "POST");
        using HttpResponseMessage allowed = await open.Client.SendAsync(ask);
        Assert.AreEqual(HttpStatusCode.NoContent, allowed.StatusCode);
        Assert.AreEqual("https://app.example.com", allowed.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.IsFalse(allowed.Headers.Contains("Access-Control-Allow-Credentials"));
        using HttpRequestMessage own = TestServer.Request(HttpMethod.Get, Workspaces);
        own.Headers.Add("Origin", "http://localhost");
        using HttpResponseMessage same = await open.Client.SendAsync(own);
        Assert.IsFalse(same.Headers.Contains("Access-Control-Allow-Origin"));
    }

    private sealed class BrokenAuthentication : ITokenAuthentication
    {
        public ValueTask<ServerIdentity?> AuthenticateAsync(string token, CancellationToken cancellationToken)
        {
            throw new HttpRequestException("CANARY " + token);
        }
    }
}
