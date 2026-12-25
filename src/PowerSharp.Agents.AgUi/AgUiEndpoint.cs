// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;

namespace PowerSharp.Agents.AgUi;

/// <summary>
/// Answers one POST (FR-AGT-200). Who asks comes first, then whether the client can read the answer, and only then the body. As long as nothing is written, a refusal is an HTTP
/// error; after that it is the last event of the stream.
/// </summary>
internal sealed partial class AgUiEndpoint(AgentHost host, AgUiOptions options)
{
    private const string Json = "application/json";

    private static readonly MediaTypeHeaderValue s_eventStream = new("text/event-stream");

    private readonly JsonInputGuard _guard = new(host.Options.Limits);
    private readonly SegmentRunner _runner = new(host, options);

    internal async Task HandleAsync(HttpContext context)
    {
        try
        {
            await ServeAsync(context).ConfigureAwait(false);
        }
        catch (Exception exception) when (context.RequestAborted.IsCancellationRequested && exception is OperationCanceledException or System.IO.IOException)
        {
            // The client has gone, and the run with it. Nobody waits for an answer.
        }
    }

    private async Task ServeAsync(HttpContext context)
    {
        HttpResponse response = context.Response;
        if (options.PrincipalAccessor.GetPrincipal(context.User) is not { } principal)
        {
            await AgUiErrorMapper.WriteAsync(response, StatusCodes.Status401Unauthorized, "Sign in first.").ConfigureAwait(false);
            return;
        }

        if (!AcceptsEventStream(context.Request))
        {
            await AgUiErrorMapper.WriteAsync(response, StatusCodes.Status406NotAcceptable, "The answer is a text/event-stream, which the request does not accept.").ConfigureAwait(false);
            return;
        }

        if (!MediaTypeHeaderValue.TryParse(context.Request.ContentType, out MediaTypeHeaderValue? type) || !type.MediaType.Equals(Json, StringComparison.OrdinalIgnoreCase))
        {
            await AgUiErrorMapper.WriteAsync(response, StatusCodes.Status415UnsupportedMediaType, "The request is application/json.").ConfigureAwait(false);
            return;
        }

        Segment segment;
        try
        {
            RunAgentInput input = RunAgentInputReader.Read(await ReadAsync(context).ConfigureAwait(false), host.Options.Limits);
            segment = await _runner.StartAsync(principal, input, options.WorkUntil?.Invoke(context), context.RequestAborted).ConfigureAwait(false);
        }
        catch (AgentHostException exception)
        {
            Log(context, exception);
            await RefuseAsync(response, exception).ConfigureAwait(false);
            return;
        }
        catch (ObjectDisposedException)
        {
            await AgUiErrorMapper.WriteAsync(response, StatusCodes.Status503ServiceUnavailable, "The server is shutting down.").ConfigureAwait(false);
            return;
        }
        catch (Exception exception) when (!context.RequestAborted.IsCancellationRequested && exception is not BadHttpRequestException)
        {
            // Nobody foresaw it, so it is not left to the server, whose page for developers would show all of it.
            AgentHostException failure = AgUiErrors.Defect(exception);
            Log(context, failure);
            await RefuseAsync(response, failure).ConfigureAwait(false);
            return;
        }

        await using (segment.ConfigureAwait(false))
        {
            await StreamAsync(context, segment).ConfigureAwait(false);
        }
    }

    private async Task StreamAsync(HttpContext context, Segment segment)
    {
        CancellationToken cancellationToken = context.RequestAborted;
        var writer = SseWriter.Open(context.Response);
        try
        {
            await segment.WriteAsync(writer, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The status is sent, so the stream says it. When it was the stream that broke, this fails as well and the server ends the connection.
            AgentHostException failure = AgUiErrors.Defect(exception);
            Log(context, failure);
            await segment.CloseAsync(writer, cancellationToken).ConfigureAwait(false);
            await writer.WriteAsync(EventMapper.Fail(failure), cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask RefuseAsync(HttpResponse response, AgentHostException exception)
    {
        if (AgUiErrorMapper.StatusOf(exception) is { } status)
        {
            await AgUiErrorMapper.WriteAsync(response, status, exception).ConfigureAwait(false);
        }
        else
        {
            await SseWriter.Open(response).WriteAsync(EventMapper.Fail(exception), response.HttpContext.RequestAborted).ConfigureAwait(false);
        }
    }

    private async ValueTask<JsonElement> ReadAsync(HttpContext context)
    {
        // The guard counts the bytes. The server may have a limit of its own that is lower, and then says so by an exception.
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature)
        {
            feature.MaxRequestBodySize = Math.Min(host.Options.Limits.MaxRequestBytes, long.MaxValue - 1) + 1;
        }

        try
        {
            return await _guard.ReadAsync(context.Request.Body, context.Request.ContentLength, context.RequestAborted).ConfigureAwait(false);
        }
        catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            throw AgUiErrors.BodyTooLarge();
        }
    }

    // The most exact range decides, as RFC 9110 says: "text/event-stream;q=0, */*" does not want one.
    private static bool AcceptsEventStream(HttpRequest request)
    {
        if (request.Headers.Accept.Count == 0)
        {
            return true;
        }

        return MediaTypeHeaderValue.TryParseList(request.Headers.Accept, out IList<MediaTypeHeaderValue>? ranges)
            && ranges.Where(range => s_eventStream.IsSubsetOf(range)).OrderBy(range => range.MatchesAllTypes ? 2 : range.MatchesAllSubTypes ? 1 : 0).FirstOrDefault() is { } best
            && best.Quality is not 0;
    }

    // What a client got wrong is no matter for the log. The text of a cause can name a file, a key or an address, so only its type is there unless the operator wants all of it.
    private void Log(HttpContext context, AgentHostException exception)
    {
        if (exception.InnerException is { } cause && AgUiErrorMapper.StatusOf(exception) is null or >= StatusCodes.Status500InternalServerError && context.RequestServices?.GetService<ILoggerFactory>() is { } factory)
        {
            LogFailure(factory.CreateLogger("PowerSharp.Agents.AgUi"), exception.Code.ToString(), cause.GetType().Name, host.Options.LogContent ? cause : null);
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "A request to the AG-UI endpoint failed with {Code} because of {Cause}.")]
    private static partial void LogFailure(ILogger logger, string code, string cause, Exception? exception);
}
