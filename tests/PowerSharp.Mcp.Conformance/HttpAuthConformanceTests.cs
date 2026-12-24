// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Mcp.Tests;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Conformance;

/// <summary>What the Streamable HTTP transport and its authorization promise: headers, no sessions, origins, metadata, tokens and scopes (T39.17.04).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("TR-AIS-006")]
public sealed class HttpAuthConformanceTests
{
    private const string Protocol = "MCP-Protocol-Version";
    private const string Method = "Mcp-Method";
    private const string Name = "Mcp-Name";
    private const string MetadataPath = "/.well-known/oauth-protected-resource/mcp";
    private const string MetadataPart = "resource_metadata=\"https://slides.example.com" + MetadataPath + "\"";

    // Every method of the revision, with the parameters that belong to it and what Mcp-Name repeats of them.
    private static readonly (string Method, string Parameters, string? Name)[] s_methods =
    [
        ("server/discover", "{}", null),
        ("tools/list", "{}", null),
        ("tools/call", """{"name":"list_open_presentations","arguments":{}}""", "list_open_presentations"),
        ("prompts/list", "{}", null),
        ("prompts/get", """{"name":"review_presentation","arguments":{}}""", "review_presentation"),
        ("resources/list", "{}", null),
        ("resources/templates/list", "{}", null),
        ("resources/read", """{"uri":"powersharp://none"}""", "powersharp://none"),
        ("subscriptions/listen", """{"notifications":{}}""", null),
        ("tasks/get", """{"taskId":"task-0"}""", "task-0"),
        ("tasks/update", """{"taskId":"task-0"}""", "task-0"),
        ("tasks/cancel", """{"taskId":"task-0"}""", "task-0"),
    ];

    [TestMethod]
    [Requirement("FR-AIS-129")]
    public async Task Headers_MissingDifferentOrDoubled_AreAMismatch_ForEveryMethod()
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp: true);
        foreach ((string method, string parameters, string? name) in s_methods)
        {
            await RefusedAsync(method, parameters, name, static headers => headers.Remove(Protocol));
            await RefusedAsync(method, parameters, name, static headers => Replace(headers, Protocol, "2027-01-01"));
            await RefusedAsync(method, parameters, name, static headers => headers.Add(Protocol, McpTestClient.Revision));
            await RefusedAsync(method, parameters, name, static headers => headers.Remove(Method));
            await RefusedAsync(method, parameters, name, headers => Replace(headers, Method, method == "tools/list" ? "tools/call" : "tools/list"));
            await RefusedAsync(method, parameters, name, headers => Replace(headers, Method, method.ToUpperInvariant()));
            await RefusedAsync(method, parameters, name, headers => headers.Add(Method, method));
            if (name is null)
            {
                await RefusedAsync(method, parameters, name, static headers => headers.Add(Name, "undo"));
            }
            else
            {
                await RefusedAsync(method, parameters, name, static headers => headers.Remove(Name));
                await RefusedAsync(method, parameters, name, static headers => Replace(headers, Name, "undo"));
                await RefusedAsync(method, parameters, name, headers => headers.Add(Name, name));
            }
        }

        // What a gateway was told and what the body wants differ, and nothing happens.
        await RefusedAsync("tools/call", """{"name":"create_presentation","arguments":{}}""", "create_presentation", static headers => Replace(headers, Name, "list_open_presentations"));
        await using McpTestClient client = await host.ConnectAsync();
        Assert.AreEqual(0, (await client.UseAsync("list_open_presentations")).GetProperty("decks").GetArrayLength());

        async Task RefusedAsync(string method, string parameters, string? name, Action<HttpRequestHeaders> change)
        {
            using HttpRequestMessage request = Request(method, parameters, name);
            change(request.Headers);
            using HttpResponseMessage response = await SendAsync(host, request);
            JsonElement body = await JsonOfAsync(response);
            Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode, method);
            Assert.AreEqual(-32020, body.GetProperty("error").GetProperty("code").GetInt32(), method + ": " + body);
            Assert.AreEqual("request-1", body.GetProperty("id").GetString(), "The client finds its request again.");
        }
    }

    [TestMethod]
    [Requirement("FR-AIS-121")]
    [Requirement("FR-AIS-129")]
    public async Task Answers_HaveTheStatusAndTheKindOfTheProtocol()
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp: true);
        foreach (string verb in new[] { "GET", "DELETE", "PUT", "PATCH", "HEAD", "OPTIONS" })
        {
            using HttpResponseMessage other = await SendAsync(host, new HttpRequestMessage(new HttpMethod(verb), McpTestHost.Path));
            Assert.AreEqual(HttpStatusCode.MethodNotAllowed, other.StatusCode, verb);
            Assert.AreEqual("POST", other.Content.Headers.Allow.Single(), verb);
        }

        using (HttpResponseMessage unknown = await SendAsync(host, Request("decks/explode", "{}", null)))
        {
            Assert.AreEqual(HttpStatusCode.NotFound, unknown.StatusCode);
            Assert.AreEqual(-32601, (await JsonOfAsync(unknown)).GetProperty("error").GetProperty("code").GetInt32());
        }

        using (HttpRequestMessage notification = Request("notifications/cancelled", """{"requestId":"request-1"}""", null, isNotification: true))
        using (HttpResponseMessage accepted = await SendAsync(host, notification))
        {
            Assert.AreEqual(HttpStatusCode.Accepted, accepted.StatusCode);
            Assert.AreEqual(string.Empty, await accepted.Content.ReadAsStringAsync());
        }

        // One answer is JSON, several messages are a stream that no proxy may hold back.
        using (HttpResponseMessage single = await SendAsync(host, Request("tools/list", "{}", null)))
        {
            Assert.AreEqual("application/json", single.Content.Headers.ContentType?.MediaType);
        }

        await using McpTestClient client = await host.ConnectAsync();
        (McpTestCall subscription, _) = await client.ListenAsync("""{"toolsListChanged":true}""");
        Assert.AreEqual("text/event-stream", subscription.Http!.Content.Headers.ContentType?.MediaType);
        Assert.AreEqual("no", subscription.Http.Headers.GetValues("X-Accel-Buffering").Single());
        await subscription.CancelAsync();
    }

    [TestMethod]
    [Requirement("FR-AIS-121")]
    [Requirement("FR-AIS-132")]
    public async Task Sessions_AreNeitherMintedNorEchoedNorNeeded()
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp: true);

        // SendAsync looks for the header in every answer. A client that sends one gets the same answer as others, and no stream that goes on after an event.
        foreach ((string method, string parameters, string? name) in s_methods.Where(static item => item.Method != "subscriptions/listen"))
        {
            using HttpResponseMessage plain = await SendAsync(host, Request(method, parameters, name));
            using HttpRequestMessage request = Request(method, parameters, name);
            request.Headers.Add("Mcp-Session-Id", "0123456789abcdef");
            request.Headers.Add("Last-Event-ID", "7");
            using HttpResponseMessage response = await SendAsync(host, request);
            Assert.AreEqual(plain.StatusCode, response.StatusCode, method);
            Assert.AreEqual(await plain.Content.ReadAsStringAsync(), await response.Content.ReadAsStringAsync(), method);
        }

        // The deck belongs to the principal and not to a connection.
        await using (McpTestClient first = await host.ConnectAsync())
        {
            _ = await McpTestHost.BuildAsync(first);
        }

        await using McpTestClient second = await host.ConnectAsync();
        Assert.AreEqual(2, await McpTestHost.SlidesAsync(second));

        // Old clients would take a session, and get none either.
        await using McpTestClient old = await host.ConnectAsync(new McpTestFeatures { LegacyRevision = "2025-11-25" });
        Assert.AreEqual(2, await McpTestHost.SlidesAsync(old));
    }

    [TestMethod]
    [Requirement("FR-AIS-121")]
    public async Task Origins_ThatAreNotExpected_AreForbidden_BeforeAnythingElse()
    {
        using var issuer = new TestIssuer();
        var options = new McpHttpOptions { Authorization = issuer.Authorization(), AllowedOrigins = ["https://app.example.com"] };
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp: true, http: options);
        foreach ((string? origin, string? name, bool isExpected) in new (string?, string?, bool)[]
        {
            (null, null, true),
            ("https://app.example.com", null, true),
            ("http://localhost", null, true),
            (null, "slides.example.com", true),
            ("null", null, false),
            ("https://evil.example.com", null, false),
            ("https://app.example.com.evil.example.com", null, false),
            ("https://app.example.com:8443", null, false),
            ("http://app.example.com", null, false),
            ("https://localhost", null, false),
            ("http://localhost:1", null, false),
            (null, "evil.example.com", false),
            (null, "localhost.evil.example.com", false),
            (null, "app.example.com", false),
            ("http://evil.example.com", "evil.example.com", false),
        })
        {
            string what = "Origin " + origin + ", Host " + name;
            using HttpRequestMessage request = From(Request("tools/list", "{}", null, issuer.Token()), origin, name);
            using HttpResponseMessage response = await SendAsync(host, request);
            Assert.AreEqual(isExpected ? HttpStatusCode.OK : HttpStatusCode.Forbidden, response.StatusCode, what);

            // The place counts before the token, so that a page learns nothing about either.
            using HttpRequestMessage anonymous = From(Request("tools/list", "{}", null), origin, name);
            using HttpResponseMessage refused = await SendAsync(host, anonymous);
            Assert.AreEqual(isExpected ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden, refused.StatusCode, what);
            Assert.AreEqual(isExpected, refused.Headers.WwwAuthenticate.Count > 0, what);

            using HttpRequestMessage metadata = From(new HttpRequestMessage(HttpMethod.Get, MetadataPath), origin, name);
            using HttpResponseMessage document = await SendAsync(host, metadata);
            Assert.AreEqual(isExpected ? HttpStatusCode.OK : HttpStatusCode.Forbidden, document.StatusCode, what);
        }

        static HttpRequestMessage From(HttpRequestMessage request, string? origin, string? name)
        {
            request.Headers.Host = name;
            if (origin is not null)
            {
                Assert.IsTrue(request.Headers.TryAddWithoutValidation("Origin", origin));
            }

            return request;
        }
    }

    [TestMethod]
    [Requirement("FR-AIS-123")]
    public async Task Metadata_IsWhereTheChallengeSays_AndLeadsToTheIssuer()
    {
        using var issuer = new TestIssuer();
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp: true, http: new McpHttpOptions { Authorization = issuer.Authorization() });

        // The way of a client that knows only the address of the endpoint: it is refused, reads where the document is, and learns there who gives tokens for what.
        using HttpResponseMessage refused = await SendAsync(host, Request("tools/list", "{}", null));
        Assert.AreEqual(HttpStatusCode.Unauthorized, refused.StatusCode);
        AuthenticationHeaderValue challenge = refused.Headers.WwwAuthenticate.Single();
        Assert.AreEqual("Bearer", challenge.Scheme);
        string address = challenge.Parameter!.Split("resource_metadata=\"")[1].Split('"')[0];
        Assert.StartsWith("https://slides.example.com/", address);

        using HttpResponseMessage document = await SendAsync(host, new HttpRequestMessage(HttpMethod.Get, new Uri(address).AbsolutePath));
        Assert.AreEqual(HttpStatusCode.OK, document.StatusCode);
        Assert.AreEqual("application/json", document.Content.Headers.ContentType?.MediaType);
        var metadata = JsonElement.Parse(await document.Content.ReadAsStringAsync());
        Assert.AreEqual(TestIssuer.Resource, metadata.GetProperty("resource").GetString());
        Assert.AreEqual(TestIssuer.Issuer, metadata.GetProperty("authorization_servers").EnumerateArray().Single().GetString());
        Assert.AreEqual("""["slides:read","slides:write","slides:export"]""", metadata.GetProperty("scopes_supported").GetRawText());
        Assert.AreEqual("""["header"]""", metadata.GetProperty("bearer_methods_supported").GetRawText());

        using HttpResponseMessage written = await SendAsync(host, new HttpRequestMessage(HttpMethod.Post, MetadataPath));
        Assert.AreEqual(HttpStatusCode.MethodNotAllowed, written.StatusCode);

        // A server without authorization has no such document, and no challenge.
        await using McpTestHost open = await McpTestHost.StartAsync(isHttp: true);
        using HttpResponseMessage none = await SendAsync(open, new HttpRequestMessage(HttpMethod.Get, MetadataPath));
        Assert.AreEqual(HttpStatusCode.NotFound, none.StatusCode);
        using HttpResponseMessage allowed = await SendAsync(open, Request("tools/list", "{}", null));
        Assert.AreEqual(HttpStatusCode.OK, allowed.StatusCode);
        Assert.IsEmpty(allowed.Headers.WwwAuthenticate);
    }

    [TestMethod]
    [Requirement("FR-AIS-123")]
    [Requirement("FR-AIS-124")]
    public async Task Tokens_AreValidated_AndEveryRefusalIsTheSame()
    {
        using var issuer = new TestIssuer();
        using var stranger = new TestIssuer();
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp: true, http: new McpHttpOptions { Authorization = issuer.Authorization() });
        foreach ((string algorithm, string key) in new[] { ("RS256", "r1"), ("PS256", "r1"), ("ES256", "e1") })
        {
            Assert.AreEqual(HttpStatusCode.OK, (await AskAsync("Bearer " + issuer.Sign(Header(algorithm, key), TestIssuer.Claims()))).Status, algorithm);
        }

        string good = issuer.Token();
        string[] parts = good.Split('.');
        string admin = TestIssuer.Encode(Encoding.UTF8.GetBytes(TestIssuer.Claims("admin")));
        var refused = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["not a token"] = "abc",
            ["another issuer's keys"] = stranger.Token(),
            ["another payload"] = parts[0] + "." + admin + "." + parts[2],
            ["no signature"] = parts[0] + "." + parts[1] + ".",
            ["alg none"] = issuer.Sign("""{"alg":"none"}""", TestIssuer.Claims()),
            ["the public key as a secret"] = issuer.Sign("""{"alg":"HS256","kid":"r1"}""", TestIssuer.Claims()),
            ["an ID token of a logout"] = issuer.Sign("""{"alg":"RS256","kid":"r1","typ":"logout+jwt"}""", TestIssuer.Claims()),
            ["an unknown extension"] = issuer.Sign("""{"alg":"RS256","kid":"r1","crit":["exp"]}""", TestIssuer.Claims()),
            ["another issuer"] = With("iss", "https://login.example.org"),
            ["another audience"] = With("aud", "https://other.example.com/mcp"),
            ["the audience without its path"] = With("aud", "https://slides.example.com"),
            ["no audience"] = With("aud", null),
            ["no subject"] = With("sub", null),
            ["no end"] = With("exp", null),
            ["expired"] = With("exp", DateTimeOffset.UtcNow.AddMinutes(-5).ToUnixTimeSeconds()),
            ["not yet valid"] = With("nbf", DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds()),
            ["too long"] = good + new string('A', 20_000),
        };
        foreach ((string what, string token) in refused)
        {
            (HttpStatusCode status, string challenge, string body) = await AskAsync("Bearer " + token);
            Assert.AreEqual(HttpStatusCode.Unauthorized, status, what);

            // A client that is told what was wrong with a forged token can improve it.
            Assert.AreEqual("Bearer error=\"invalid_token\", " + MetadataPart, challenge, what);
            Assert.AreEqual(string.Empty, body, what);
        }

        foreach (string other in new[] { "Basic YW5uOmFubg==", "Bearer", good, "Token " + good })
        {
            Assert.AreEqual(HttpStatusCode.Unauthorized, (await AskAsync(other)).Status, other);
        }

        // Two tokens, and a token in the address, which ends up in logs.
        using HttpRequestMessage twice = Request("tools/list", "{}", null);
        Assert.IsTrue(twice.Headers.TryAddWithoutValidation("Authorization", ["Bearer " + good, "Bearer " + good]));
        using HttpResponseMessage doubled = await SendAsync(host, twice);
        Assert.AreEqual(HttpStatusCode.Unauthorized, doubled.StatusCode);
        using HttpRequestMessage query = Request("tools/list", "{}", null);
        query.RequestUri = new Uri(McpTestHost.Path + "?access_token=" + good, UriKind.Relative);
        using HttpResponseMessage inTheAddress = await SendAsync(host, query);
        Assert.AreEqual(HttpStatusCode.Unauthorized, inTheAddress.StatusCode);

        string With(string claim, JsonNode? value)
        {
            JsonObject claims = JsonNode.Parse(TestIssuer.Claims())!.AsObject();
            _ = claims.Remove(claim);
            if (value is not null)
            {
                claims[claim] = value;
            }

            return issuer.Sign(Header("RS256", "r1"), claims.ToJsonString());
        }

        async Task<(HttpStatusCode Status, string Challenge, string Body)> AskAsync(string authorization)
        {
            using HttpRequestMessage request = Request("tools/list", "{}", null);
            Assert.IsTrue(request.Headers.TryAddWithoutValidation("Authorization", authorization));
            using HttpResponseMessage response = await SendAsync(host, request);
            return (response.StatusCode, response.Headers.WwwAuthenticate.ToString(), await response.Content.ReadAsStringAsync());
        }
    }

    [TestMethod]
    [Requirement("FR-AIS-124")]
    public async Task Keys_ThatRotate_LetNewTokensIn_AndOldOnesNoLonger()
    {
        using var issuer = new TestIssuer();
        using var next = new TestIssuer();
        var clock = new TestClock(DateTimeOffset.UtcNow);
        string keys = issuer.Keys();
        var http = new McpHttpOptions { Authorization = issuer.Authorization(() => keys, clock) };
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp: true, new PowerSharpMcpServerOptions { TimeProvider = clock, CallTimeout = Timeout.InfiniteTimeSpan }, http);
        string rotated = next.Sign(Header("RS256", "r2"), TestIssuer.Claims());
        Assert.AreEqual(HttpStatusCode.OK, await StatusAsync(issuer.Token()));
        Assert.AreEqual(HttpStatusCode.Unauthorized, await StatusAsync(rotated));

        keys = next.Keys("r2", "e2");
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.AreEqual(HttpStatusCode.OK, await StatusAsync(rotated));
        Assert.AreEqual(HttpStatusCode.Unauthorized, await StatusAsync(issuer.Token()));

        async Task<HttpStatusCode> StatusAsync(string token)
        {
            using HttpResponseMessage response = await SendAsync(host, Request("tools/list", "{}", null, token));
            return response.StatusCode;
        }
    }

    [TestMethod]
    [Requirement("FR-AIS-125")]
    public async Task Scopes_AreAskedForEachToolAndMethod()
    {
        string[] scopes = ["slides:read", "slides:write", "slides:export"];

        // What writes a file or gives one out. The rest says by itself whether it changes a deck.
        string[] exports = ["save_presentation", "export_presentation"];
        using var issuer = new TestIssuer();
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp: true, http: new McpHttpOptions { Authorization = issuer.Authorization() });
        await using McpTestClient client = await host.ConnectAsync(token: issuer.Token());
        JsonElement[] tools = [.. (await client.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray()];
        foreach (string export in exports)
        {
            Assert.IsTrue(tools.Any(tool => tool.GetProperty("name").ValueEquals(export)), export);
        }

        var needed = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (JsonElement tool in tools)
        {
            string name = tool.GetProperty("name").GetString()!;
            bool isReading = tool.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean();
            string scope = exports.Contains(name) ? "slides:export" : isReading ? "slides:read" : "slides:write";
            needed[scope] = needed.GetValueOrDefault(scope) + 1;
            await CheckAsync("tools/call", new JsonObject { ["name"] = name, ["arguments"] = new JsonObject() }.ToJsonString(), name, scope);
        }

        Assert.HasCount(3, needed);
        foreach ((string method, string parameters, string? name) in s_methods.Where(static item => item.Method is not ("server/discover" or "tools/call" or "subscriptions/listen")))
        {
            await CheckAsync(method, parameters, name, "slides:read");
        }

        // Everybody with a valid token may ask what the server is, also without a scope.
        using HttpResponseMessage discovery = await SendAsync(host, Request("server/discover", "{}", null, issuer.Token(scope: string.Empty)));
        Assert.AreEqual(HttpStatusCode.OK, discovery.StatusCode);

        async Task CheckAsync(string method, string parameters, string? name, string scope)
        {
            string others = string.Join(' ', scopes.Where(other => other != scope));
            using HttpResponseMessage refused = await SendAsync(host, Request(method, parameters, name, issuer.Token(scope: others)));
            Assert.AreEqual(HttpStatusCode.Forbidden, refused.StatusCode, method + " " + name);
            Assert.AreEqual("Bearer error=\"insufficient_scope\", scope=\"" + scope + "\", " + MetadataPart, refused.Headers.WwwAuthenticate.ToString());

            // With its scope alone the request arrives, which does not mean that it succeeds.
            using HttpResponseMessage served = await SendAsync(host, Request(method, parameters, name, issuer.Token(scope: scope)));
            Assert.AreNotEqual(HttpStatusCode.Forbidden, served.StatusCode, method + " " + name);
            Assert.AreNotEqual(HttpStatusCode.Unauthorized, served.StatusCode, method + " " + name);
        }
    }

    [TestMethod]
    [Requirement("FR-AIS-123")]
    public async Task Token_IsNeitherGivenToATool_NorWrittenDown_AndEndsTheStreamItOpened()
    {
        using var folder = new TestTempDirectory();
        using var issuer = new TestIssuer();
        var clock = new TestClock(DateTimeOffset.UtcNow);
        var seen = new List<string>();
        AIFunction tool = AIFunctionFactory.Create(
            (AIFunctionArguments arguments) =>
            {
                seen.Add(string.Join('|', arguments.Select(static item => item.Key + "=" + item.Value)) + "|" + string.Join('|', (arguments.Context ?? new Dictionary<object, object?>()).Select(static item => item.Key + "=" + item.Value)));
                return "done";
            },
            "mine",
            "A tool of the host.");
        string audit = System.IO.Path.Combine(folder.Path, "audit.jsonl");
        var options = new PowerSharpMcpServerOptions
        {
            TimeProvider = clock,
            CallTimeout = Timeout.InfiniteTimeSpan,
            Audit = new McpAuditOptions { File = audit },
            Tools = new ToolsetOptions { AdditionalTools = [tool], UnexpectedError = static (_, _) => { } },
        };
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp: true, options, new McpHttpOptions { Authorization = issuer.Authorization(clock: clock) });
        string token = issuer.Token();
        await using McpTestClient client = await host.ConnectAsync(token: token);
        JsonElement result = await client.CallAsync("mine");
        JsonElement unknown = await client.ErrorAsync("tools/call", """{"name":"no_such_tool","arguments":{}}""", -32602);
        _ = await McpTestHost.BuildAsync(client);
        Assert.HasCount(1, seen);
        foreach (string secret in new[] { token, token.Split('.')[1], token.Split('.')[2] })
        {
            Assert.DoesNotContain(secret, seen[0]);
            Assert.DoesNotContain(secret, result.ToString());
            Assert.DoesNotContain(secret, unknown.ToString());
            Assert.DoesNotContain(secret, await ReadSharedAsync(audit));
        }

        // The token has an hour and the minute that clocks may differ.
        (McpTestCall subscription, _) = await client.ListenAsync("""{"toolsListChanged":true}""");
        Assert.IsFalse(subscription.IsAnswered);
        clock.Advance(TimeSpan.FromMinutes(62));
        Assert.IsFalse(await McpTestClient.SoonAsync(subscription.Notifications.WaitToReadAsync()), "The stream ends with its token.");
    }

    private static async Task<string> ReadSharedAsync(string file)
    {
        await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }

    private static string Header(string algorithm, string key)
    {
        return new JsonObject { ["alg"] = algorithm, ["kid"] = key, ["typ"] = "at+jwt" }.ToJsonString();
    }

    private static HttpRequestMessage Request(string method, string parameters, string? name, string? token = null, bool isNotification = false)
    {
        JsonObject body = JsonNode.Parse(parameters)!.AsObject();
        body["_meta"] = new JsonObject
        {
            ["io.modelcontextprotocol/protocolVersion"] = McpTestClient.Revision,
            ["io.modelcontextprotocol/clientInfo"] = new JsonObject { ["name"] = "conformance", ["version"] = "1" },
            ["io.modelcontextprotocol/clientCapabilities"] = new McpTestFeatures { Tasks = method.StartsWith("tasks/", StringComparison.Ordinal) }.ToJson(),
        };
        var message = new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method, ["params"] = body };
        if (!isNotification)
        {
            message["id"] = "request-1";
        }

        var request = new HttpRequestMessage(HttpMethod.Post, McpTestHost.Path) { Content = new StringContent(message.ToJsonString(), Encoding.UTF8, "application/json") };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        request.Headers.Add(Protocol, McpTestClient.Revision);
        request.Headers.Add(Method, method);
        if (name is not null)
        {
            request.Headers.Add(Name, name);
        }

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    /// <summary>Sends a request. No answer has a session, whatever it is.</summary>
    private static async Task<HttpResponseMessage> SendAsync(McpTestHost host, HttpRequestMessage request)
    {
        HttpResponseMessage response = await host.Http.SendAsync(request);
        Assert.IsFalse(response.Headers.Contains("Mcp-Session-Id"), "There are no sessions (FR-AIS-121).");
        return response;
    }

    private static async Task<JsonElement> JsonOfAsync(HttpResponseMessage response)
    {
        Assert.AreEqual("application/json", response.Content.Headers.ContentType?.MediaType);
        return McpWire.Parse(await response.Content.ReadAsStringAsync());
    }

    private static void Replace(HttpRequestHeaders headers, string name, string value)
    {
        _ = headers.Remove(name);
        headers.Add(name, value);
    }
}
