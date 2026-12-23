// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Mcp.Transports;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Transports;

/// <summary>What one client can take from the server, how long a stream lives, and HTTPS.</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-AIS-121")]
[Requirement("FR-AIS-131")]
public sealed class HttpLoadTests
{
    [TestMethod]
    public async Task Body_AnnouncedAsLarge_TakesNoMemoryBeforeItArrives()
    {
        using var server = new PowerSharpMcpServer();
        var transport = new StreamableHttpTransport(server, McpHttpOptions.Default);
        var body = new RecordingStream();
        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.Scheme = "http";
        context.Request.Host = new HostString("localhost");
        context.Request.ContentType = "application/json";
        context.Request.ContentLength = server.Options.Tools.RequestLimits.MaxRequestBytes;
        context.Request.Body = body;
        await transport.HandleAsync(context);
        Assert.AreEqual(400, context.Response.StatusCode);
        Assert.IsGreaterThan(0, body.Largest);
        Assert.IsLessThanOrEqualTo(64 * 1024, body.Largest);
    }

    [TestMethod]
    public async Task Calls_OfOnePrincipal_AreLimited_AndLeaveRoomForOthers()
    {
        using var issuer = new TestIssuer();
        using var started = new SemaphoreSlim(0);
        var release = new TaskCompletionSource();
        AIFunction slow = AIFunctionFactory.Create(
            async () =>
            {
                _ = started.Release();
                await release.Task;
                return "done";
            },
            "slow",
            "Waits.");
        await using HttpTestServer server = await HttpTestServer.StartAsync(
            new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { AdditionalTools = [slow] } }, new McpHttpOptions { Authorization = issuer.Authorization(), MaxConcurrentCalls = 2, MaxSubscriptions = 1 });
        Task<HttpResponseMessage>[] running = [.. Enumerable.Range(0, 2).Select(_ => server.Http.SendAsync(server.Call("slow", token: issuer.Token())))];
        Assert.IsTrue(await started.WaitAsync(TimeSpan.FromSeconds(8)) && await started.WaitAsync(TimeSpan.FromSeconds(8)));
        using (HttpResponseMessage refused = await server.Http.SendAsync(server.Call("list_open_presentations", token: issuer.Token())))
        {
            Assert.AreEqual(HttpStatusCode.TooManyRequests, refused.StatusCode);
            Assert.AreEqual(TimeSpan.FromSeconds(1), refused.Headers.RetryAfter!.Delta);
        }

        _ = await server.UseAsync("list_open_presentations", token: issuer.Token("bob"));

        // Subscriptions have a number of their own.
        using (HttpResponseMessage stream = await server.Http.SendAsync(Listen(server, issuer), HttpCompletionOption.ResponseHeadersRead))
        {
            Assert.AreEqual(HttpStatusCode.OK, stream.StatusCode);
            using HttpResponseMessage second = await server.Http.SendAsync(Listen(server, issuer), HttpCompletionOption.ResponseHeadersRead);
            Assert.AreEqual(HttpStatusCode.TooManyRequests, second.StatusCode);
        }

        release.SetResult();
        foreach (Task<HttpResponseMessage> call in running)
        {
            using HttpResponseMessage response = await call;
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        }

        // The places are free again.
        for (int i = 0; i < 5; i++)
        {
            _ = await server.UseAsync("list_open_presentations", token: issuer.Token());
        }
    }

    [TestMethod]
    public async Task Connections_AreLimited()
    {
        await using HttpTestServer server = await HttpTestServer.StartAsync(http: new McpHttpOptions { MaxConnections = 1 });
        using HttpResponseMessage first = await server.Http.SendAsync(server.Request("subscriptions/listen", "\"notifications\":{}"), HttpCompletionOption.ResponseHeadersRead);
        Assert.AreEqual(HttpStatusCode.OK, first.StatusCode);
        _ = await Assert.ThrowsExactlyAsync<HttpRequestException>(async () => await server.Http.SendAsync(server.Request("tools/list")));
    }

    [TestMethod]
    [Requirement("FR-AIS-123")]
    public async Task Stream_OfATokenThatLivesForMonths_EndsAllTheSame()
    {
        // The longest time of a timer is 2^31 - 1 milliseconds, which is less than 25 days.
        using var issuer = new TestIssuer();
        var clock = new TestClock();
        var http = new McpHttpOptions { Authorization = issuer.Authorization() with { Validator = new Everybody(clock.GetUtcNow().AddDays(60)) } };
        await using HttpTestServer server = await HttpTestServer.StartAsync(new PowerSharpMcpServerOptions { TimeProvider = clock }, http);
        using HttpResponseMessage response = await server.Http.SendAsync(Listen(server, issuer), HttpCompletionOption.ResponseHeadersRead);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync());
        _ = await HttpTestServer.ReadEventAsync(reader);
        clock.Advance(TimeSpan.FromDays(25));
        Assert.AreEqual(string.Empty, await reader.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(8)));
    }

    [TestMethod]
    [Requirement("FR-AIS-122")]
    public async Task Certificate_MakesHttps()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using X509Certificate2 made = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256).CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        using X509Certificate2 certificate = X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pfx), null);
        await using HttpTestServer server = await HttpTestServer.StartAsync(http: new McpHttpOptions { Certificate = certificate });
        Assert.AreEqual("https", server.Address.Scheme);
        using var client = new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false,
            SslOptions = { RemoteCertificateValidationCallback = (_, shown, _, _) => shown!.GetCertHashString() == certificate.GetCertHashString() },
        });
        using HttpResponseMessage response = await client.SendAsync(server.Request("tools/list"));
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);

        using X509Certificate2 open = X509CertificateLoader.LoadCertificate(made.RawData);
        Assert.AreEqual("Certificate", Assert.ThrowsExactly<ArgumentException>(new McpHttpOptions { Certificate = open }.Validate).ParamName);
    }

    private static HttpRequestMessage Listen(HttpTestServer server, TestIssuer issuer)
    {
        return server.Request("subscriptions/listen", "\"notifications\":{\"resourcesListChanged\":true}", token: issuer.Token());
    }

    private sealed class Everybody(DateTimeOffset end) : IMcpTokenValidator
    {
        public ValueTask<McpPrincipal?> ValidateAsync(string token, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult<McpPrincipal?>(new McpPrincipal { Id = "ann", Scopes = ["slides:read"], ExpiresAt = end });
        }
    }

    // An empty body that remembers how much room it was offered.
    private sealed class RecordingStream : MemoryStream
    {
        internal int Largest { get; private set; }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Largest = Math.Max(Largest, buffer.Length);
            return ValueTask.FromResult(0);
        }
    }
}
