// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.AgUi.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-002")]
[Requirement("FR-AGT-003")]
[Requirement("IR-AGT-004")]
[Requirement("IR-AGT-006")]
public sealed class EndpointMappingTests
{
    [TestMethod]
    public async Task Map_UnderAnyPattern_AnswersPostOnly()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(
            new ChatScript().Respond("Hello."), map: (application, host) => application.MapGroup("/api").MapPowerSharpAgUi("/decks/chat", host));
        using HttpRequestMessage post = Request(HttpMethod.Post, "/api/decks/chat", test.Input("Hi").ToJsonString());
        using HttpResponseMessage answer = await test.Server.Client.SendAsync(post);
        Assert.AreEqual(HttpStatusCode.OK, answer.StatusCode);
        Assert.AreEqual("success", AgUiStream.Read(await answer.Content.ReadAsStringAsync(), AgUiTest.Thread, "client-run-1").Outcome);

        using HttpRequestMessage get = Request(HttpMethod.Get, "/api/decks/chat", null);
        using HttpResponseMessage refused = await test.Server.Client.SendAsync(get);
        Assert.AreEqual(HttpStatusCode.MethodNotAllowed, refused.StatusCode);
        using HttpRequestMessage other = Request(HttpMethod.Post, "/agent", "{}");
        using HttpResponseMessage missing = await test.Server.Client.SendAsync(other);
        Assert.AreEqual(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [TestMethod]
    [Requirement("SR-AGT-030")]
    public async Task Request_WithoutAPrincipal_Is401AndIsNotRead()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript());

        // Somebody without a name, a name that nobody has checked, and two names at once.
        ClaimsPrincipal?[] users =
        [
            null,
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "ann-subject")])),
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Ann")], "Test")),
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "ann-subject"), new Claim(ClaimTypes.NameIdentifier, "bob-subject")], "Test")),
        ];
        foreach (ClaimsPrincipal? user in users)
        {
            using HttpResponseMessage response = await test.SendAsync("this is no JSON", user, accept: "image/png", contentType: null);
            _ = await AgUiTest.ReadProblemAsync(response, HttpStatusCode.Unauthorized);
        }
    }

    [TestMethod]
    public async Task Accessor_OfTheApplication_DecidesWhoAsks()
    {
        var options = new AgUiOptions { PrincipalAccessor = new ClaimPrincipalAccessor("sub") };
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript().Respond("Hello."), options: options);
        using HttpResponseMessage unknown = await test.SendAsync(test.Input("Hi").ToJsonString(), AgUiTest.Ann);
        _ = await AgUiTest.ReadProblemAsync(unknown, HttpStatusCode.Unauthorized);

        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "ann-subject")], "Test"));
        using HttpResponseMessage known = await test.SendAsync(test.Input("Hi").ToJsonString(), user);
        Assert.AreEqual(HttpStatusCode.OK, known.StatusCode);
        _ = await known.Content.ReadAsStringAsync();
        Assert.HasCount(2, await test.MessagesAsync());
    }

    [TestMethod]
    public async Task Policy_OfTheApplication_IsAttachedToTheEndpoint()
    {
        var policy = new Policy();
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript(), map: (application, host) =>
        {
            _ = application.Use(next => context =>
            {
                if (context.GetEndpoint()?.Metadata.GetMetadata<Policy>() is null)
                {
                    return next(context);
                }

                context.Response.StatusCode = StatusCodes.Status418ImATeapot;
                return Task.CompletedTask;
            });
            _ = application.MapPowerSharpAgUi(AgUiTest.Pattern, host).WithMetadata(policy);
        });
        var endpoints = (IEndpointRouteBuilder)test.Server.Application;
        Endpoint[] all = [.. endpoints.DataSources.SelectMany(source => source.Endpoints)];
        Assert.HasCount(2, all, "The runs and what the endpoint can do.");
        foreach (Endpoint endpoint in all)
        {
            Assert.Contains(policy, endpoint.Metadata, endpoint.DisplayName);
        }

        using HttpResponseMessage response = await test.SendAsync("{}");
        Assert.AreEqual(418, (int)response.StatusCode, "The middleware of the application sees the endpoint before it runs.");
    }

    [TestMethod]
    public async Task Options_WithAnIntervalThatIsNotAllowed_AreRefused()
    {
        foreach (TimeSpan interval in (TimeSpan[])[TimeSpan.Zero, TimeSpan.FromSeconds(16)])
        {
            await using var kit = new AgentTestHost(new ChatScript());
            var options = new AgUiOptions { HeartbeatInterval = interval };
            Exception? failure = null;
            await using InMemoryHttpServer server = await InMemoryHttpServer.StartAsync(application =>
                failure = Assert.Throws<Exception>(() => application.MapPowerSharpAgUi("/agent", kit.Host, options)));
            Assert.Contains(nameof(AgUiOptions.HeartbeatInterval), failure!.Message);
        }
    }

    private static HttpRequestMessage Request(HttpMethod method, string path, string? body)
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        }

        request.Options.Set(InMemoryHttpServer.User, InMemoryHttpServer.SignedIn("ann-subject"));
        return request;
    }

    private sealed class Policy;
}
