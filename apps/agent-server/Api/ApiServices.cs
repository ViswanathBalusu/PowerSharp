// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Net.Http.Headers;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Auth;
using PowerSharp.AgentServer.Http;

namespace PowerSharp.AgentServer.Api;

/// <summary>What the endpoints share: the host, and how bodies are read and written.</summary>
internal sealed class ApiServices(AgentHost host, ServerOptions options, RunLimiter limiter)
{
    internal const string Json = "application/json";
    internal const string NoStore = "private, no-store";

    private readonly JsonInputGuard _guard = new(host.Options.Limits);

    internal AgentHost Host => host;

    internal ServerOptions Options => options;

    internal RunLimiter Limiter => limiter;

    internal static Principal PrincipalOf(HttpContext context)
    {
        return ServerIdentity.Of(context).Principal;
    }

    internal static string RouteText(HttpContext context, string name)
    {
        return context.GetRouteValue(name) as string ?? string.Empty;
    }

    internal static string WorkspaceOf(HttpContext context)
    {
        return RouteText(context, "id");
    }

    /// <summary>Reads a JSON body within the bounds of FR-AGT-504.</summary>
    internal async ValueTask<JsonElement> ReadJsonAsync(HttpContext context)
    {
        if (!IsJson(context.Request))
        {
            throw new BadHttpRequestException("The body is not JSON.", StatusCodes.Status415UnsupportedMediaType);
        }

        return await _guard.ReadAsync(context.Request.Body, context.Request.ContentLength, context.RequestAborted);
    }

    internal async ValueTask<T> ReadAsync<T>(HttpContext context, JsonTypeInfo<T> type)
        where T : class
    {
        JsonElement json = await ReadJsonAsync(context);
        try
        {
            return json.Deserialize(type) ?? throw Rejected("The body is null.", null);
        }
        catch (JsonException exception)
        {
            throw Rejected("The body does not have the form that this address takes.", PointerOf(exception.Path));
        }
    }

    internal static bool IsJson(HttpRequest request)
    {
        // A form of another page can send text/plain and its like without asking first, and never this type.
        return MediaTypeHeaderValue.TryParse(request.ContentType, out MediaTypeHeaderValue? type) && type.MediaType.Equals(Json, StringComparison.OrdinalIgnoreCase)
            && (type.Encoding is null || type.Encoding is UTF8Encoding);
    }

    internal static Task WriteAsync<T>(HttpContext context, int status, T value, JsonTypeInfo<T> type)
    {
        return WriteJsonAsync(context, status, JsonSerializer.SerializeToUtf8Bytes(value, type));
    }

    internal static async Task WriteJsonAsync(HttpContext context, int status, ReadOnlyMemory<byte> utf8Json)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = Json;
        context.Response.ContentLength = utf8Json.Length;
        context.Response.Headers.CacheControl = NoStore;
        await context.Response.Body.WriteAsync(utf8Json, context.RequestAborted);
    }

    internal static Task WriteJsonAsync(HttpContext context, string json)
    {
        return WriteJsonAsync(context, StatusCodes.Status200OK, Encoding.UTF8.GetBytes(json));
    }

    internal static Task CreatedAsync<T>(HttpContext context, string location, T value, JsonTypeInfo<T> type)
    {
        context.Response.Headers.Location = location;
        return WriteAsync(context, StatusCodes.Status201Created, value, type);
    }

    /// <summary>Sends a file as a download, whatever it is: it never becomes a document of the application's origin (FR-AGT-357).</summary>
    internal static async Task SendFileAsync(HttpContext context, Stream content, string name, string mediaType)
    {
        await using (content)
        {
            var disposition = new ContentDispositionHeaderValue("attachment");
            disposition.SetHttpFileName(name);
            HttpResponse response = context.Response;
            response.ContentType = mediaType;
            response.Headers.ContentDisposition = disposition.ToString();
            response.Headers.CacheControl = NoStore;
            if (content.CanSeek)
            {
                response.ContentLength = content.Length - content.Position;
            }

            await content.CopyToAsync(response.Body, context.RequestAborted);
        }
    }

    /// <summary>
    /// Gets the name of an uploaded file from <c>Content-Disposition</c>. It is not in the address, because addresses end up in logs. The host makes it a plain name.
    /// </summary>
    internal static string? FileNameOf(HttpRequest request)
    {
        return ContentDispositionHeaderValue.TryParse(request.Headers.ContentDisposition.ToString(), out ContentDispositionHeaderValue? value)
            && (value.FileNameStar.HasValue ? value.FileNameStar : value.FileName) is { HasValue: true } name
            ? HeaderUtilities.RemoveQuotes(name).ToString()
            : null;
    }

    internal static int QueryNumber(HttpContext context, string name, int fallback)
    {
        return QueryLong(context, name) is not { } value ? fallback : value <= int.MaxValue ? (int)value : throw Rejected("The query '" + name + "' is too large.", null);
    }

    internal static long? QueryLong(HttpContext context, string name)
    {
        return QueryText(context, name) is not { } text ? null
            : long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long value) ? value
            : throw Rejected("The query '" + name + "' takes a whole number.", null);
    }

    internal static string? QueryText(HttpContext context, string name)
    {
        return context.Request.Query.TryGetValue(name, out Microsoft.Extensions.Primitives.StringValues values)
            ? values.Count == 1 ? values[0] : throw Rejected("The query has '" + name + "' more than once.", null)
            : null;
    }

    internal static AgentHostException Rejected(string detail, string? pointer)
    {
        return new AgentHostException("PSA4110", detail, requestPointer: pointer);
    }

    private static string? PointerOf(string? path)
    {
        return path is ['$', '.', .. { Length: > 0 and <= 64 } rest] && rest.All(static c => char.IsAsciiLetterOrDigit(c) || c == '.') ? "/" + rest.Replace('.', '/') : null;
    }
}
