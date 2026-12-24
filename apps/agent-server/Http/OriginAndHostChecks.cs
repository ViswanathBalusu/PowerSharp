// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using PowerSharp.AgentServer.Api;

namespace PowerSharp.AgentServer.Http;

/// <summary>
/// Checks for every request where it comes from (FR-AGT-355): the name that it has for this server, against pages that let their own name point here (DNS rebinding), and the origin
/// of the page that sent it. It also refuses tokens in the query, where logs, histories and other pages would see them.
/// </summary>
internal sealed class OriginAndHostChecks
{
    private static readonly string[] s_tokenNames = ["access_token", "id_token", "refresh_token", "token", "authorization", "api_key", "apikey", "key", "secret", "password", "bearer"];

    private readonly RequestDelegate _next;
    private readonly HashSet<string> _hosts;
    private readonly HashSet<string> _origins;

    public OriginAndHostChecks(RequestDelegate next, ServerOptions options)
    {
        _next = next;
        _hosts = new HashSet<string>(options.AllowedHosts, StringComparer.OrdinalIgnoreCase);
        _origins = new HashSet<string>(options.AllowedOrigins, StringComparer.OrdinalIgnoreCase);
        if (options.PublicAddress is { } address)
        {
            _ = _origins.Add(address.GetLeftPart(UriPartial.Authority));
        }
    }

    public Task InvokeAsync(HttpContext context)
    {
        HttpRequest request = context.Request;
        if (request.Headers.Host.Count != 1 || !_hosts.Contains(request.Host.Host))
        {
            return ProblemDocuments.WriteAsync(context, StatusCodes.Status421MisdirectedRequest, "The server is not known by this host name.");
        }

        if (!AllowsOrigin(request))
        {
            return ProblemDocuments.WriteAsync(context, StatusCodes.Status403Forbidden, "Pages of this origin may not call the server.");
        }

        // Neither the name nor the value is repeated in the answer.
        return request.QueryString.HasValue && request.Query.Keys.Any(name => s_tokenNames.Contains(name, StringComparer.OrdinalIgnoreCase))
            ? ProblemDocuments.WriteAsync(context, StatusCodes.Status400BadRequest, "A token belongs in the Authorization header and never in an address. Do not use this token any more.")
            : _next(context);
    }

    // A client that is no browser sends no origin. 'null' is what a page without one sends, such as a file or a frame in a sandbox.
    private bool AllowsOrigin(HttpRequest request)
    {
        StringValues origin = request.Headers.Origin;
        return origin.Count == 0
            || (origin.Count == 1 && origin[0] is { } value
                && (_origins.Contains(value) || value.Equals(request.Scheme + "://" + request.Host.Value, StringComparison.OrdinalIgnoreCase)));
    }
}
