// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Api;
using PowerSharp.AgentServer.Logging;

namespace PowerSharp.AgentServer.Http;

/// <summary>Turns every exception into a problem document that says nothing about the inside of the server (FR-AGT-352), and answers for addresses that do not exist.</summary>
internal sealed class ErrorHandler(RequestDelegate next, ServerOptions options, ILogger<ErrorHandler> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
            if (!context.Response.HasStarted && context.Response is { StatusCode: >= 400, ContentType: null })
            {
                string detail = context.Response.StatusCode switch
                {
                    StatusCodes.Status404NotFound => "There is nothing at this address.",
                    StatusCodes.Status405MethodNotAllowed => "The address does not take this method.",
                    _ => "The request cannot be served.",
                };
                await ProblemDocuments.WriteAsync(context, context.Response.StatusCode, detail);
            }
        }
        catch (Exception) when (context.RequestAborted.IsCancellationRequested)
        {
            // The client has gone. Nobody waits for an answer.
        }
        catch (Exception exception)
        {
            await AnswerAsync(context, exception);
        }
    }

    private async Task AnswerAsync(HttpContext context, Exception exception)
    {
        var failure = exception as AgentHostException;
        int status = exception switch
        {
            AgentHostException known => ProblemDocuments.StatusOf(known),
            BadHttpRequestException bad => bad.StatusCode,
            ObjectDisposedException => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError,
        };
        if (status >= StatusCodes.Status500InternalServerError && exception is not ObjectDisposedException && (failure is null || failure.InnerException is not null))
        {
            // The pattern of the route and not the address: a client chooses what is in an address.
            string endpoint = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "a file";
            string cause = (failure?.InnerException ?? exception).GetType().Name;
            ServerLog.RequestFailed(logger, endpoint, failure?.Code.ToString() ?? ProblemDocuments.InternalError, cause, options.LogContent ? exception : null);
        }

        if (context.Response.HasStarted)
        {
            // The client must not take the first part of a file for all of it.
            context.Abort();
        }
        else if (failure is not null)
        {
            await ProblemDocuments.WriteAsync(context, failure);
        }
        else if (exception is BadHttpRequestException)
        {
            await ProblemDocuments.WriteAsync(
                context, status, status == StatusCodes.Status413PayloadTooLarge ? "The request is larger than the server allows." : "The request is not a proper HTTP request.");
        }
        else if (exception is ObjectDisposedException)
        {
            await ProblemDocuments.WriteAsync(context, status, "The server is stopping.");
        }
        else
        {
            await ProblemDocuments.WriteAsync(
                context, new AgentHostException(ProblemDocuments.InternalError, "The request was not carried out.", "Try again, or tell the operator when it happened."));
        }
    }
}
