// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;
using PowerSharp.Mcp.Auth;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Mcp.Protocol;

namespace PowerSharp.Mcp.Transports;

/// <summary>
/// The Streamable HTTP transport (FR-AIS-121): one endpoint that answers each POST by itself, with JSON when the answer is a single message and with an
/// event stream otherwise. There is no session, nothing to resume, and nothing kept between two requests; decks belong to the principal.
/// </summary>
/// <remarks>The order of the checks matters: where the request comes from, then who asks, and only then what is in the body.</remarks>
internal sealed class StreamableHttpTransport
{
    private const int ParseError = -32700;
    private const int FirstBuffer = 64 * 1024;
    private const string Json = "application/json";
    private const string EventStream = "text/event-stream";

    private static readonly HashSet<string> s_methods = new(StringComparer.Ordinal)
    {
        "server/discover", "tools/list", "tools/call", "prompts/list", "prompts/get", "resources/list", "resources/templates/list", "resources/read", "subscriptions/listen",
        "tasks/get", "tasks/update", "tasks/cancel",
    };

    private static readonly HashSet<string> s_legacyMethods = new(StringComparer.Ordinal)
    {
        "initialize", "ping", "tools/list", "tools/call", "prompts/list", "prompts/get", "resources/list", "resources/templates/list", "resources/read",
    };

    private static readonly string[] s_loopbackNames = ["localhost", "127.0.0.1", "[::1]"];

    private readonly PowerSharpMcpServer _server;
    private readonly McpHttpOptions _options;
    private readonly ScopePolicy? _scopes;
    private readonly PrincipalGate _gate;
    private readonly HashSet<string> _hosts;
    private readonly HashSet<string> _origins;
    private readonly int _maxBody;
    private readonly bool _hasPublicName;

    internal StreamableHttpTransport(PowerSharpMcpServer server, McpHttpOptions options)
    {
        _server = server;
        _options = options;
        _scopes = ScopePolicy.Of(options, server.Application);
        _gate = new PrincipalGate(options.MaxConcurrentCalls, options.MaxSubscriptions);
        _hosts = new HashSet<string>(options.AllowedHosts, StringComparer.OrdinalIgnoreCase);
        _hosts.UnionWith(s_loopbackNames);
        if (options.Authorization is { } remote)
        {
            _ = _hosts.Add(remote.Resource.Host);
        }

        _hasPublicName = _hosts.Count > s_loopbackNames.Length;
        _origins = new HashSet<string>(options.AllowedOrigins, StringComparer.OrdinalIgnoreCase);

        // The arguments have a limit of their own; the rest of a message is small.
        _maxBody = (int)Math.Min(int.MaxValue - 1, (long)server.Options.Tools.RequestLimits.MaxRequestBytes + (64 * 1024));
    }

    /// <summary>Serves the protected-resource metadata, which everybody may read (FR-AIS-123).</summary>
    internal async Task HandleMetadataAsync(HttpContext context)
    {
        if (!IsExpectedPlace(context))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
        }
        else if (!HttpMethods.IsGet(context.Request.Method))
        {
            context.Response.Headers.Allow = HttpMethods.Get;
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
        }
        else
        {
            context.Response.ContentType = Json;
            await context.Response.Body.WriteAsync(ProtectedResourceMetadata.Write(_options.Authorization!), context.RequestAborted).ConfigureAwait(false);
        }
    }

    internal async Task HandleAsync(HttpContext context)
    {
        try
        {
            await HandleCoreAsync(context).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The client closed the response stream: the call is cancelled and nobody waits for an answer.
        }
    }

    private async Task HandleCoreAsync(HttpContext context)
    {
        HttpRequest request = context.Request;
        context.Response.Headers.CacheControl = "no-store";
        if (!IsExpectedPlace(context) || !BindingPolicy.Allows(context.Connection.LocalIpAddress, _options.HasAuthentication, request.IsHttps || _options.TlsTerminatedByProxy))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (!HttpMethods.IsPost(request.Method))
        {
            context.Response.Headers.Allow = HttpMethods.Post;
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            return;
        }

        McpPrincipal? principal = null;
        if (_scopes is not null)
        {
            (principal, int status) = await _scopes.AuthenticateAsync(context).ConfigureAwait(false);
            if (principal is null)
            {
                if (status == StatusCodes.Status401Unauthorized)
                {
                    context.Response.Headers.WWWAuthenticate = _scopes.Challenge(StringValues.IsNullOrEmpty(request.Headers.Authorization) ? null : "invalid_token");
                }

                context.Response.StatusCode = status;
                return;
            }
        }

        if (!IsJson(request.ContentType))
        {
            context.Response.StatusCode = StatusCodes.Status415UnsupportedMediaType;
            return;
        }

        if (!AcceptsBoth(request.Headers.Accept))
        {
            context.Response.StatusCode = StatusCodes.Status406NotAcceptable;
            return;
        }

        // Before the body is read, because bodies are what takes memory. The header is compared with the body later on.
        string owner = principal?.Id ?? PowerSharpMcpServer.LocalPrincipal;
        using IDisposable? place = _gate.TryEnter(owner, request.Headers[HttpHeaderChecks.Method] == "subscriptions/listen");
        if (place is null)
        {
            context.Response.Headers.RetryAfter = "1";
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            return;
        }

        if (await ReadBodyAsync(context).ConfigureAwait(false) is not { } body)
        {
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return;
        }

        JsonElement message = default;
        try
        {
            message = !JsonText.IsUnicode(body.Span) ? throw new JsonException() : JsonElement.Parse(body.Span, new JsonDocumentOptions { MaxDepth = 256, AllowDuplicateProperties = false });
        }
        catch (JsonException)
        {
            await RefuseAsync(context, default, new HttpRefusal(StatusCodes.Status400BadRequest, ParseError, "The body is not valid JSON in Unicode.")).ConfigureAwait(false);
            return;
        }

        if (message.ValueKind != JsonValueKind.Object || !message.TryGetProperty("jsonrpc", out JsonElement version) || version.ValueKind != JsonValueKind.String || !version.ValueEquals("2.0"))
        {
            await RefuseAsync(context, default, new HttpRefusal(StatusCodes.Status400BadRequest, HttpHeaderChecks.InvalidRequest, "The body must be one JSON-RPC 2.0 message.")).ConfigureAwait(false);
            return;
        }

        if (JsonText.HasAmbiguousNames(message))
        {
            await RefuseAsync(context, default, new HttpRefusal(StatusCodes.Status400BadRequest, HttpHeaderChecks.InvalidRequest, "The message has two names that differ only in case.")).ConfigureAwait(false);
            return;
        }

        if (!message.TryGetProperty("method", out JsonElement methodElement) || methodElement.ValueKind != JsonValueKind.String)
        {
            // An answer to a question of the server. The server asks none, so nobody waits for it.
            bool isResponse = message.TryGetProperty("result", out _) || message.TryGetProperty("error", out _);
            context.Response.StatusCode = isResponse ? StatusCodes.Status202Accepted : StatusCodes.Status400BadRequest;
            return;
        }

        string method = methodElement.GetString()!;
        bool isRequest = message.TryGetProperty("id", out JsonElement id);
        if (isRequest && id.ValueKind is not (JsonValueKind.String or JsonValueKind.Number))
        {
            await RefuseAsync(context, default, new HttpRefusal(StatusCodes.Status400BadRequest, HttpHeaderChecks.InvalidRequest, "The ID must be a string or a number.")).ConfigureAwait(false);
            return;
        }

        if (HttpHeaderChecks.Check(request.Headers, method, message, _server.Options.AcceptLegacyClients, out HttpRequestKind kind) is { } mismatch)
        {
            await RefuseAsync(context, id, mismatch).ConfigureAwait(false);
            return;
        }

        if (!isRequest)
        {
            // Every notification of a client is about a connection or a session, and there is none.
            context.Response.StatusCode = StatusCodes.Status202Accepted;
            return;
        }

        if (!(kind.IsLegacy ? s_legacyMethods : s_methods).Contains(method))
        {
            await RefuseAsync(context, id, new HttpRefusal(StatusCodes.Status404NotFound, HttpHeaderChecks.MethodNotFound, "The method is not available.")).ConfigureAwait(false);
            return;
        }

        if (_scopes?.MissingScope(principal!, method, message) is { } missing)
        {
            context.Response.Headers.WWWAuthenticate = _scopes.Challenge("insufficient_scope", missing);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        // Behind a proxy the address is that of loopback, but then the server has a name of its own.
        bool isRemote = _hasPublicName || (context.Connection.LocalIpAddress is { } address && !IPAddress.IsLoopback(address));
        var served = new McpHttpRequest(owner, method, method == "tools/call" ? ToolOf(message) : null, body, kind.Version, kind.IsLegacy) { IsRemote = isRemote };
        await ServeAsync(context, served, principal?.ExpiresAt).ConfigureAwait(false);
    }

    /// <summary>Gets the name of the tool of a call, or <see langword="null"/>.</summary>
    internal static string? ToolOf(JsonElement message)
    {
        return message.TryGetProperty("params", out JsonElement parameters) && parameters.ValueKind == JsonValueKind.Object
            && parameters.TryGetProperty("name", out JsonElement name) && name.ValueKind == JsonValueKind.String
            ? name.GetString()
            : null;
    }

    private async Task ServeAsync(HttpContext context, McpHttpRequest request, DateTimeOffset? expiresAt)
    {
        // A subscription can stay open for days; it must not outlive the token that opened it.
        TimeSpan left = expiresAt is { } end ? end - _server.Options.TimeProvider.GetUtcNow() : Timeout.InfiniteTimeSpan;
        if (left != Timeout.InfiniteTimeSpan)
        {
            // A timer cannot wait longer than this, about 24 days. The client then subscribes again.
            left = TimeSpan.FromTicks(Math.Clamp(left.Ticks, 0, int.MaxValue * TimeSpan.TicksPerMillisecond));
        }

        using var token = new CancellationTokenSource(left, _server.Options.TimeProvider);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, token.Token);
        try
        {
            await _server.Core.RunAsync(_server.Application, request, new Reply(context.Response), stop.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested && !context.RequestAborted.IsCancellationRequested)
        {
            if (!context.Response.HasStarted)
            {
                context.Response.Headers.WWWAuthenticate = _scopes!.Challenge("invalid_token");
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            }
        }
    }

    // Host first: a page that made its name lead to this machine sends its own name there. Then the origin, which only browsers send.
    private bool IsExpectedPlace(HttpContext context)
    {
        HttpRequest request = context.Request;
        string host = request.Host.Host;
        if (!_hosts.Contains(host) || request.Headers.Origin.Count > 1)
        {
            return false;
        }

        string? origin = request.Headers.Origin;
        return string.IsNullOrEmpty(origin)
            || _origins.Contains(origin)
            || string.Equals(origin, request.Scheme + "://" + request.Host.Value, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsJson(string? contentType)
    {
        return MediaTypeHeaderValue.TryParse(contentType, out MediaTypeHeaderValue? type) && type.MediaType.Equals(Json, StringComparison.OrdinalIgnoreCase);
    }

    private static bool AcceptsBoth(StringValues accept)
    {
        if (StringValues.IsNullOrEmpty(accept))
        {
            return true;
        }

        return MediaTypeHeaderValue.TryParseList(accept, out IList<MediaTypeHeaderValue>? types)
            && new[] { Json, EventStream }.All(wanted => types.Any(type => type.Quality is not 0 && new MediaTypeHeaderValue(wanted).IsSubsetOf(type)));
    }

    private async Task<ReadOnlyMemory<byte>?> ReadBodyAsync(HttpContext context)
    {
        if (context.Request.ContentLength > _maxBody)
        {
            return null;
        }

        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature)
        {
            feature.MaxRequestBodySize = (long)_maxBody + 1;
        }

        // The announced length is only a claim: the memory grows with what arrives.
        var body = new ArrayBufferWriter<byte>((int)Math.Min(context.Request.ContentLength + 1 ?? 4096, FirstBuffer));
        while (true)
        {
            int read = await context.Request.Body.ReadAsync(body.GetMemory(4096), context.RequestAborted).ConfigureAwait(false);
            if (read == 0)
            {
                return body.WrittenMemory;
            }

            body.Advance(read);
            if (body.WrittenCount > _maxBody)
            {
                return null;
            }
        }
    }

    private static async Task RefuseAsync(HttpContext context, JsonElement id, HttpRefusal refusal)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("jsonrpc", "2.0");
            writer.WritePropertyName("id");
            if (id.ValueKind is JsonValueKind.String or JsonValueKind.Number)
            {
                id.WriteTo(writer);
            }
            else
            {
                writer.WriteNullValue();
            }

            writer.WriteStartObject("error");
            writer.WriteNumber("code", refusal.Code);
            writer.WriteString("message", refusal.Message);
            if (refusal.Code == HttpHeaderChecks.UnsupportedVersion)
            {
                writer.WriteStartObject("data");
                writer.WriteStartArray("supported");
                writer.WriteStringValue(Protocol.Discovery.CurrentVersion);
                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        context.Response.StatusCode = refusal.Status;
        context.Response.ContentType = Json;
        await context.Response.Body.WriteAsync(buffer.WrittenMemory, context.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>Writes the messages of the server into the response.</summary>
    private sealed class Reply(HttpResponse response) : IMcpHttpReply
    {
        public async Task WriteSingleAsync(ReadOnlyMemory<byte> message, int? errorCode, CancellationToken cancellationToken)
        {
            response.StatusCode = errorCode switch
            {
                HttpHeaderChecks.MethodNotFound => StatusCodes.Status404NotFound,
                HttpHeaderChecks.HeaderMismatch or HttpHeaderChecks.MissingCapability or HttpHeaderChecks.UnsupportedVersion or HttpHeaderChecks.InvalidRequest => StatusCodes.Status400BadRequest,
                _ => StatusCodes.Status200OK,
            };
            response.ContentType = Json;
            await response.Body.WriteAsync(message, cancellationToken).ConfigureAwait(false);
        }

        public async Task WriteEventAsync(ReadOnlyMemory<byte> message, CancellationToken cancellationToken)
        {
            if (!response.HasStarted)
            {
                response.ContentType = EventStream;

                // A proxy that collects the stream would hold back the progress and the notifications.
                response.Headers["X-Accel-Buffering"] = "no";
            }

            var data = new ArrayBufferWriter<byte>(message.Length + 32);
            data.Write("event: message\ndata: "u8);
            data.Write(message.Span);
            data.Write("\n\n"u8);
            await response.Body.WriteAsync(data.WrittenMemory, cancellationToken).ConfigureAwait(false);
            await response.Body.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
