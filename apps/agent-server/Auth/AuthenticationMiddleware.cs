// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using PowerSharp.AgentServer.Api;
using PowerSharp.AgentServer.Http;
using PowerSharp.AgentServer.Logging;

namespace PowerSharp.AgentServer.Auth;

/// <summary>
/// Lets a request through to its endpoint only with a token (FR-AGT-353). What is open says so in its rules; everything else needs one, also an address below the API that does not
/// exist, so that a stranger cannot find out what there is.
/// </summary>
internal sealed class AuthenticationMiddleware(RequestDelegate next, ITokenAuthentication authentication, ScopePolicy scopes, ILogger<AuthenticationMiddleware> logger)
{
    // No token of a sane issuer is longer.
    private const int MaxTokenLength = 16 * 1024;

    private static readonly PathString[] s_protected = ["/api", "/agui", "/mcp", "/a2a"];

    public async Task InvokeAsync(HttpContext context)
    {
        Endpoint? endpoint = context.GetEndpoint();
        EndpointRules? rules = context.GetRules();
        if (rules?.IsPublic == true || (endpoint is null && !s_protected.Any(path => context.Request.Path.StartsWithSegments(path))))
        {
            await next(context);
            return;
        }

        AccessGroups access = rules?.Access ?? AccessGroups.Read;
        if (!TryGetToken(context.Request.Headers.Authorization, out string? token))
        {
            await RefuseAsync(context, null, access);
            return;
        }

        ServerIdentity? identity;
        try
        {
            identity = await authentication.AuthenticateAsync(token, context.RequestAborted);
        }
        catch (Exception exception) when (!context.RequestAborted.IsCancellationRequested)
        {
            // The keys of the issuer cannot be had, for example. That says nothing about the token, and is no reason to let anybody in.
            ServerLog.AuthenticationFailed(logger, exception.GetType().Name);
            await ProblemDocuments.WriteAsync(context, StatusCodes.Status503ServiceUnavailable, "The token cannot be checked now. Try again later.");
            return;
        }

        if (identity is null)
        {
            await RefuseAsync(context, "invalid_token", access);
            return;
        }

        if (scopes.Missing(identity, access).Length > 0)
        {
            context.Response.Headers.WWWAuthenticate = scopes.Challenge("insufficient_scope", access);
            await ProblemDocuments.WriteAsync(context, StatusCodes.Status403Forbidden, "The token does not allow this.");
            return;
        }

        context.Features.Set(identity);
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, identity.Principal.Id)], ScopePolicy.Scheme));
        await next(context);
    }

    private Task RefuseAsync(HttpContext context, string? error, AccessGroups access)
    {
        context.Response.Headers.WWWAuthenticate = scopes.Challenge(error, access);
        return ProblemDocuments.WriteAsync(context, StatusCodes.Status401Unauthorized, error is null ? "Send a bearer token in the Authorization header." : "The token is not valid.");
    }

    private static bool TryGetToken(StringValues authorization, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? token)
    {
        token = authorization.Count == 1 && authorization[0] is { } value && value.StartsWith(ScopePolicy.Scheme + " ", StringComparison.OrdinalIgnoreCase)
            ? value[(ScopePolicy.Scheme.Length + 1)..].Trim()
            : null;
        return token?.Length is > 0 and <= MaxTokenLength;
    }
}
