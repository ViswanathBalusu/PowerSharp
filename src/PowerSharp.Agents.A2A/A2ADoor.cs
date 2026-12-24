// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;

namespace PowerSharp.Agents.A2A;

/// <summary>What both bindings share: who asks, the bodies within the limits of the host, the operations and the log.</summary>
internal sealed partial class A2ADoor
{
    /// <summary>The media type of the HTTP+JSON binding.</summary>
    internal const string A2AMediaType = "application/a2a+json";

    /// <summary>The media type of the JSON-RPC binding.</summary>
    internal const string JsonMediaType = "application/json";

    /// <summary>The extensions that the door knows. A2UI (FR-AGT-311) will be the first.</summary>
    private static readonly string[] s_extensions = [];

    private readonly AgentHost _host;
    private readonly IPrincipalAccessor _principals;
    private readonly JsonInputGuard _guard;

    internal A2ADoor(AgentHost host, A2AOptions options)
    {
        _host = host;
        _principals = options.PrincipalAccessor;
        _guard = new JsonInputGuard(host.Options.Limits);
        var tasks = new TaskCatalog(host);
        Messages = new SendMessageOperation(host, options, tasks);
        Tasks = new TaskOperations(host, options, tasks);
    }

    internal SendMessageOperation Messages { get; }

    internal TaskOperations Tasks { get; }

    /// <summary>Gets who asks. Nothing else of the request is looked at before.</summary>
    /// <exception cref="A2AException">The application has authenticated nobody.</exception>
    internal Principal Authenticate(HttpContext context)
    {
        return _principals.GetPrincipal(context.User) ?? throw A2AError.Unauthenticated.Because();
    }

    /// <summary>Checks the version and takes the extensions.</summary>
    internal static void Negotiate(HttpContext context)
    {
        A2AHeaders.RequireVersion(context.Request);
        A2AHeaders.AnswerExtensions(context, s_extensions);
    }

    /// <summary>Reads a body of JSON within the limits (FR-AGT-504).</summary>
    /// <param name="context">The request.</param>
    /// <param name="mediaTypes">The media types that the binding takes. A page of another site can send text without asking first, and never one of these.</param>
    internal async ValueTask<JsonElement> ReadAsync(HttpContext context, IReadOnlyCollection<string> mediaTypes)
    {
        if (!MediaTypeHeaderValue.TryParse(context.Request.ContentType, out MediaTypeHeaderValue? type) || !IsOneOf(mediaTypes, type))
        {
            throw A2AError.UnsupportedBody.Because();
        }

        // The guard counts the bytes. The server may have a limit of its own that is lower, and then says so by an exception.
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature)
        {
            feature.MaxRequestBodySize = Math.Min(_host.Options.Limits.MaxRequestBytes, long.MaxValue - 1) + 1;
        }

        try
        {
            return await _guard.ReadAsync(context.Request.Body, context.Request.ContentLength, context.RequestAborted).ConfigureAwait(false);
        }
        catch (BadHttpRequestException exception)
        {
            throw (exception.StatusCode == StatusCodes.Status413PayloadTooLarge ? A2AError.TooLarge : A2AError.InvalidRequest).Because();
        }
        catch (AgentHostException exception)
        {
            throw new A2AException(exception.IsTooLarge ? A2AError.TooLarge : A2AError.ParseError, exception.Message) { Code = exception.Code.ToString() };
        }
    }

    /// <summary>Writes an answer that is not a stream.</summary>
    internal static async Task WriteAsync(HttpContext context, int status, string mediaType, byte[] json)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = mediaType;
        context.Response.ContentLength = json.Length;
        context.Response.Headers.CacheControl = "no-store";
        await context.Response.Body.WriteAsync(json, context.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>Tells whether an exception only says that the client has gone. Its task goes on.</summary>
    internal static bool HasGone(HttpContext context, Exception exception)
    {
        return context.RequestAborted.IsCancellationRequested && exception is OperationCanceledException or IOException;
    }

    /// <summary>Makes the error of an exception, and tells the operator when it was none of the client.</summary>
    /// <remarks>The text of a cause can name a file, a key or an address, so only its type is in the log unless the operator wants all of it.</remarks>
    internal A2AException Judge(HttpContext context, Exception exception)
    {
        A2AException failure = A2AErrorMapper.Map(exception);
        if (failure.Error == A2AError.Internal && (failure.InnerException ?? exception) is { } cause && context.RequestServices?.GetService<ILoggerFactory>() is { } factory)
        {
            LogFailure(factory.CreateLogger("PowerSharp.Agents.A2A"), failure.Code ?? string.Empty, cause.GetType().Name, _host.Options.LogContent ? cause : null);
        }

        return failure;
    }

    private static bool IsOneOf(IReadOnlyCollection<string> mediaTypes, MediaTypeHeaderValue type)
    {
        foreach (string mediaType in mediaTypes)
        {
            if (type.MediaType.Equals(mediaType, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "A request to the A2A endpoint failed with {Code} because of {Cause}.")]
    private static partial void LogFailure(ILogger logger, string code, string cause, Exception? exception);
}
