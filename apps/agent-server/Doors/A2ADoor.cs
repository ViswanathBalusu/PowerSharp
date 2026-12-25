// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PowerSharp.Agents.A2A;
using PowerSharp.AgentServer.Api;
using PowerSharp.AgentServer.Auth;
using PowerSharp.AgentServer.Http;

namespace PowerSharp.AgentServer.Doors;

/// <summary>
/// The A2A endpoints and the Agent Card, when 'Doors:A2A' turns them on (T41.07.11). Other agents sign in as people do: with a token of the server, and the card says so. Their
/// files come from the endpoint of the API for artifacts.
/// </summary>
internal static class A2ADoor
{
    internal const string Path = "/a2a";
    internal const string CardPath = "/.well-known/agent-card.json";

    // How long a client waits before it asks again whether a run or a stream has ended. Nobody knows when it does.
    private const string BusyRetrySeconds = "5";

    // A task ends with the token that let it work. Its client gets the end of it before the connection is closed.
    private static readonly TimeSpan s_lastWord = TimeSpan.FromSeconds(2);

    // The parameters of the protocol for tasks and lists. They are sizes, states and IDs of the host, and 'tenant' has to be refused by the door and not here.
    private static readonly string[] s_query =
    [
        "A2A-Version", "contextId", "historyLength", "includeArtifacts", "pageSize", "pageToken", "status", "statusTimestampAfter", "tenant",
    ];

    internal static void Map(IEndpointRouteBuilder endpoints, ApiServices services)
    {
        var options = new A2AOptions
        {
            ArtifactUrl = (request, workspace, artifact) => new Uri(OriginOf(request, services.Options) + "/api/v1/workspaces/" + workspace + "/artifacts/" + artifact),
            PublicUrl = services.Options.PublicAddress is { } address ? new Uri(address, Path) : null,
            SecuritySchemes = new Dictionary<string, A2ASecurityScheme> { ["bearer"] = Describe(services.Options) },
            Admission = (context, activity) => Admit(context, activity, services.Limiter),
            WorkUntil = context => ServerIdentity.WorkUntil(context, services.Options),
        };

        // A group gives its rules to all that is in it, and the card is mapped beside the group of the door.
        RouteGroupBuilder group = endpoints.MapGroup(string.Empty);
        ((IEndpointConventionBuilder)group).Add(endpoint =>
        {
            EndpointRules rules = RulesOf((RouteEndpointBuilder)endpoint);
            endpoint.Metadata.Add(rules);
            if (!rules.IsPublic && endpoint.RequestDelegate is { } inner)
            {
                endpoint.RequestDelegate = context => RunWhileTheTokenLastsAsync(context, inner, rules.Access, services);
            }
        });
        _ = group.MapPowerSharpA2A(Path, services.Host, options);
    }

    private static string OriginOf(HttpRequest request, ServerOptions options)
    {
        return options.PublicAddress?.GetLeftPart(UriPartial.Authority) ?? request.Scheme + "://" + request.Host.ToUriComponent();
    }

    private static A2ASecurityScheme Describe(ServerOptions options)
    {
        return options.Bearer is null
            ? A2ASecurityScheme.Bearer() with { Description = "The token that the server prints when it starts. It is for one person on this machine." }
            : A2ASecurityScheme.Bearer("JWT") with
            {
                Description = "An access token of " + options.Bearer.Authority.OriginalString + ".",
                Scopes = [.. new ScopePolicy(options).ScopesOf(AccessGroups.Read | AccessGroups.Write | AccessGroups.Export)],
            };
    }

    // Whether a call lets the agent work is in its body, so the door asks when it knows. The agent has its place until it rests, also when the client has gone, and until the
    // request is answered: a server that stops lets go of the host when no place is taken, and the client that waited would not hear how its task ended.
    private static IDisposable Admit(HttpContext context, A2AActivity activity, RunLimiter limiter)
    {
        OpenKind kind = activity == A2AActivity.Run ? OpenKind.Run : OpenKind.Stream;
        if (limiter.TryOpen(ServerIdentity.Of(context).Principal, kind) is { } place)
        {
            if (kind == OpenKind.Stream)
            {
                return place;
            }

            var shared = new SharedPlace(place);
            context.Response.RegisterForDispose(shared.Share());
            return shared.Share();
        }

        if (kind == OpenKind.Run && limiter.IsStopping)
        {
            throw new BadHttpRequestException("The server is stopping.", StatusCodes.Status503ServiceUnavailable);
        }

        context.Response.Headers.RetryAfter = BusyRetrySeconds;
        throw new BadHttpRequestException("Too much goes on at a time.", StatusCodes.Status429TooManyRequests);
    }

    // A stream and a message that waits for the agent can take longer than the token. The task has failed by then, unless somebody follows it with a later token: then it goes on, and
    // the client comes back to it with a new one.
    private static async Task RunWhileTheTokenLastsAsync(HttpContext context, RequestDelegate inner, AccessGroups access, ApiServices services)
    {
        CancellationToken client = context.RequestAborted;
        using var ends = CancellationTokenSource.CreateLinkedTokenSource(client);
        using ITimer? expiry = ServerIdentity.Of(context).CancelAtEnd(ends, services.Host.Options.TimeProvider, s_lastWord);
        context.RequestAborted = ends.Token;
        try
        {
            await inner(context);
        }
        finally
        {
            context.RequestAborted = client;
        }

        if (ends.IsCancellationRequested && !client.IsCancellationRequested && !context.Response.HasStarted)
        {
            context.Response.Headers.WWWAuthenticate = new ScopePolicy(services.Options).Challenge("invalid_token", access);
            await ProblemDocuments.WriteAsync(context, StatusCodes.Status401Unauthorized, "The token has ended. Ask for the task with a new one.");
        }
    }

    private static EndpointRules RulesOf(RouteEndpointBuilder endpoint)
    {
        string pattern = endpoint.RoutePattern.RawText!.TrimEnd('/');
        if (pattern == CardPath)
        {
            return new EndpointRules { IsPublic = true };
        }

        bool isRead = endpoint.Metadata.OfType<IHttpMethodMetadata>().Last().HttpMethods.Contains(HttpMethods.Get);
        return new EndpointRules
        {
            // The agent can read, change and export, so a token that starts or steers it must allow all of that.
            Access = isRead ? AccessGroups.Read : AccessGroups.Read | AccessGroups.Write | AccessGroups.Export,
            Body = isRead ? RequestBody.None : RequestBody.Json,
            Effect = isRead ? DeckEffect.None : pattern == Path || pattern.Contains("/message:", StringComparison.Ordinal) ? DeckEffect.Deck : DeckEffect.Surroundings,
            Query = s_query,
        };
    }

    /// <summary>A place that is free when all who share it have let go of it.</summary>
    private sealed class SharedPlace(IDisposable place)
    {
        private int _count;

        internal IDisposable Share()
        {
            _ = Interlocked.Increment(ref _count);
            return new Part(this);
        }

        private void Release()
        {
            if (Interlocked.Decrement(ref _count) == 0)
            {
                place.Dispose();
            }
        }

        private sealed class Part(SharedPlace owner) : IDisposable
        {
            private int _isReleased;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _isReleased, 1) == 0)
                {
                    owner.Release();
                }
            }
        }
    }
}
