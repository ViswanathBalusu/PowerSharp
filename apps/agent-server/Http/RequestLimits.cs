// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Api;
using PowerSharp.AgentServer.Auth;
using PowerSharp.AgentServer.Composition;

namespace PowerSharp.AgentServer.Http;

/// <summary>
/// Enforces the limits of an endpoint before it is called (FR-AGT-358): the names in the query, the size of the body, the requests of a minute and what may be open at a time.
/// </summary>
internal sealed class RequestLimits(RequestDelegate next, ServerOptions options, RunLimiter limiter, HostComposition composition)
{
    // How long a client waits before it asks again whether a run, a stream or an upload has ended. Nobody knows when it does.
    private const int BusyRetrySeconds = 5;

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.GetRules() is not { } rules)
        {
            // A file of the web app, or an address that does not exist.
            if (context.GetEndpoint() is null || context.Response.StatusCode != StatusCodes.Status200OK)
            {
                await next(context);
                return;
            }

            // The endpoint that says which methods an address takes has no rules. Nothing else may be without them.
            if (context.GetEndpoint()!.DisplayName is not { } name || !name.StartsWith("405", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("An endpoint has no rules.");
            }

            await next(context);
            return;
        }

        if (context.Request.Query.Keys.Any(name => !rules.Query.Contains(name, StringComparer.Ordinal)))
        {
            await ProblemDocuments.WriteAsync(context, StatusCodes.Status400BadRequest, "The query has a name that this address does not take. Queries carry sizes, formats and revisions only.");
            return;
        }

        if (!TrySetBodyLimit(context, rules.Body))
        {
            await ProblemDocuments.WriteAsync(context, StatusCodes.Status413PayloadTooLarge, "The request is larger than the server allows.");
            return;
        }

        if (rules.IsPublic)
        {
            await next(context);
            return;
        }

        var identity = ServerIdentity.Of(context);
        if (limiter.TakeRequest(identity.Principal) is { Ticks: > 0 } wait)
        {
            await RefuseAsync(context, (int)Math.Ceiling(wait.TotalSeconds), "Too many requests in a minute.");
            return;
        }

        if (rules.IsRun && composition.Models is null)
        {
            throw new AgentHostException("PSA4109", "No model is configured on this server.", "Ask the operator to set 'Model:Address', 'Model:Name' and 'Model:Key'.");
        }

        OpenKind? kind = rules.IsRun ? OpenKind.Run : rules.IsStream ? OpenKind.Stream : rules.Body == RequestBody.File ? OpenKind.Upload : null;
        using IDisposable? lease = kind is { } open ? limiter.TryOpen(identity.Principal, open) : null;
        if (kind is null || lease is not null)
        {
            await next(context);
        }
        else if (kind == OpenKind.Run && limiter.IsStopping)
        {
            await ProblemDocuments.WriteAsync(context, StatusCodes.Status503ServiceUnavailable, "The server is stopping and starts no more runs.");
        }
        else
        {
            string what = kind switch
            {
                OpenKind.Run => "Too many runs at a time. Wait for one to end, or cancel it.",
                OpenKind.Stream => "Too many open event streams. Close one first.",
                _ => "Too many uploads at a time. Wait for one to end.",
            };
            await RefuseAsync(context, BusyRetrySeconds, what);
        }
    }

    internal static Task RefuseAsync(HttpContext context, int? retryAfter, string detail)
    {
        if (retryAfter is { } seconds)
        {
            context.Response.Headers.RetryAfter = Math.Max(1, seconds).ToString(CultureInfo.InvariantCulture);
        }

        return ProblemDocuments.WriteAsync(context, StatusCodes.Status429TooManyRequests, detail);
    }

    // The length that a client announces is checked here; the server and the readers count what really arrives.
    private bool TrySetBodyLimit(HttpContext context, RequestBody body)
    {
        long limit = body switch
        {
            RequestBody.None => 0,
            RequestBody.Json => options.HostLimits.MaxRequestBytes,
            _ => Math.Max(options.HostLimits.MaxDeckUploadBytes, options.HostLimits.MaxFileUploadBytes),
        };
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature)
        {
            feature.MaxRequestBodySize = limit;
        }

        return context.Request.ContentLength is not { } length || length <= limit;
    }
}
