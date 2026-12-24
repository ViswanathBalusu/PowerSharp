// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Api;
using PowerSharp.AgentServer.Auth;
using PowerSharp.AgentServer.Http;
using PowerSharp.AgentServer.Logging;
using PowerSharp.Ai;
using PowerSharp.Mcp;

namespace PowerSharp.AgentServer.Doors;

/// <summary>
/// The MCP endpoint, when 'Doors:Mcp' turns it on (FR-AGT-365). An MCP client works on the workspaces of the person whose token it has, with one history for all doors, under the rules of
/// the host for approvals and undo. There are no files here: decks come and go as workspaces, and leave through the endpoints for artifacts.
/// </summary>
internal sealed class McpDoor : IDisposable
{
    internal const string Path = "/mcp";

    // A client has to name the method in this header as well, and the endpoint refuses a request whose body says something else.
    private const string MethodHeader = "Mcp-Method";
    private const string Listen = "subscriptions/listen";

    // How long a client waits before it asks again whether a stream has ended. Nobody knows when it does.
    private const int BusyRetrySeconds = 5;

    // What takes a path of this machine, and what makes or closes a deck, which only the endpoints for workspaces do.
    private static readonly string[] s_absent =
    [
        "open_presentation", "create_presentation", "save_presentation", "close_presentation", "build_from_outline", "export_presentation",
    ];

    private readonly ApiServices _services;
    private readonly PowerSharpMcpServer _server;
    private readonly CancellationTokenSource _end = new();

    private McpDoor(ApiServices services, TimeProvider clock, ILogger logger)
    {
        _services = services;
        _server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions
        {
            Sessions = services.Host.GetSessionProvider(ChangeChannel.Mcp),
            Tools = new ToolsetOptions
            {
                Exclude = s_absent,
                Approval = services.Host.GetApprovalHandler(ChangeChannel.Mcp),
                ApprovalScope = ApprovalScope.EveryChange,
                UnexpectedError = (exception, id) => ServerLog.ToolFailed(logger, id, exception.GetType().Name, services.Options.LogContent ? exception : null),
            },
            TimeProvider = clock,
        });
    }

    /// <summary>Maps the endpoint.</summary>
    /// <returns>The door, which ends before the host does.</returns>
    internal static McpDoor Map(IEndpointRouteBuilder endpoints, ApiServices services, TimeProvider clock, ILogger logger)
    {
        var door = new McpDoor(services, clock, logger);
        ServerOptions options = services.Options;
        endpoints.MapPowerSharpMcp(
            door._server,
            new McpHttpOptions
            {
                Path = Path,
                AllowedHosts = options.AllowedHosts,
                AllowedOrigins = [.. options.AllowedOrigins.Concat(options.PublicAddress is { } address ? [address.GetLeftPart(UriPartial.Authority)] : [])],
                TlsTerminatedByProxy = options.TlsTerminatedByProxy,
                MaxSubscriptions = options.Limits.StreamsPerPrincipal,
                HostAuthentication = new McpHostAuthentication
                {
                    PrincipalOf = static context => PrincipalOf(ServerIdentity.Of(context)),
                    ReadScope = options.Bearer?.ReadScope,
                    WriteScope = options.Bearer?.WriteScope,
                    ExportScope = options.Bearer?.ExportScope,
                    ResourceMetadata = options.Bearer is null ? null : new Uri(ProtectedResourceMetadata.AddressOf(options)),
                },
            })
            .WithRules(new EndpointRules
            {
                // What a tool needs beyond this depends on the tool, which is in the body: the endpoint of MCP looks after it.
                Access = AccessGroups.Read,
                Body = RequestBody.Json,
                Effect = DeckEffect.Deck,
            })
            .WithMetadata(new HttpMethodMetadata([HttpMethods.Post]))
            .Add(endpoint =>
            {
                RequestDelegate inner = endpoint.RequestDelegate!;
                endpoint.RequestDelegate = context => context.Request.Headers[MethodHeader] == Listen ? door.ListenAsync(context, inner) : inner(context);
            });
        return door;
    }

    /// <summary>Ends the event streams and the tasks.</summary>
    public void Dispose()
    {
        // Not disposed: a subscription can begin at the same time and take its token.
        _end.Cancel();
        _server.Dispose();
    }

    // A subscription stays open like the event stream of a workspace, so it counts as one, and it ends with the server.
    private async Task ListenAsync(HttpContext context, RequestDelegate inner)
    {
        using IDisposable? place = _services.Limiter.TryOpen(ServerIdentity.Of(context).Principal, OpenKind.Stream);
        if (place is null)
        {
            await RequestLimits.RefuseAsync(context, BusyRetrySeconds, "Too many open event streams. Close one first.");
            return;
        }

        CancellationToken client = context.RequestAborted;
        using var ends = CancellationTokenSource.CreateLinkedTokenSource(client, _end.Token);
        context.RequestAborted = ends.Token;
        try
        {
            await inner(context);
        }
        finally
        {
            context.RequestAborted = client;
        }
    }

    private static McpPrincipal PrincipalOf(ServerIdentity identity)
    {
        return new McpPrincipal { Id = identity.Principal.Id, Scopes = identity.Scopes, ExpiresAt = identity.ExpiresAt };
    }
}
