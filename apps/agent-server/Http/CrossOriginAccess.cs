// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.AspNetCore.Http;

namespace PowerSharp.AgentServer.Http;

/// <summary>
/// Lets pages of the configured origins read the answers (CORS). It is only there when origins are configured (FR-AGT-355), names one origin and never all, and never allows
/// credentials: the server has no cookies, and a token is in a header that the page sets by itself.
/// </summary>
internal sealed class CrossOriginAccess(RequestDelegate next, ServerOptions options)
{
    private readonly HashSet<string> _origins = new(options.AllowedOrigins, StringComparer.OrdinalIgnoreCase);

    public Task InvokeAsync(HttpContext context)
    {
        IHeaderDictionary headers = context.Response.Headers;
        headers.Append("Vary", "Origin");
        if (context.Request.Headers.Origin is not [{ } origin] || !_origins.Contains(origin))
        {
            return next(context);
        }

        headers.AccessControlAllowOrigin = origin;
        headers.AccessControlExposeHeaders = "Content-Disposition, Location, Retry-After, WWW-Authenticate, X-Slide-Rev";
        if (!HttpMethods.IsOptions(context.Request.Method) || context.Request.Headers.AccessControlRequestMethod.Count == 0)
        {
            return next(context);
        }

        // The browser asks first and sends no token with that. The answer says nothing about the address.
        headers.AccessControlAllowMethods = "GET, POST, PATCH, DELETE";
        headers.AccessControlAllowHeaders = "Authorization, Content-Type, Content-Disposition, Last-Event-ID, Accept";
        headers.AccessControlMaxAge = "600";
        context.Response.StatusCode = StatusCodes.Status204NoContent;
        return Task.CompletedTask;
    }
}
