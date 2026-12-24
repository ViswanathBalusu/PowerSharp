// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace PowerSharp.Agents.AgUi;

/// <summary>
/// Writes an event stream (FR-AGT-200, FR-AGT-214): one <c>data</c> field for each event, line feeds only, and nothing else but comments. Each event leaves the server before
/// the next is taken, so a client that does not read holds up its own stream and nothing more than the queue of the host waits for it.
/// </summary>
internal sealed class SseWriter(Stream body)
{
    private const string EventStream = "text/event-stream";

    /// <summary>Begins the answer. Nothing between the server and the client may hold back or pack what is written.</summary>
    internal static SseWriter Open(HttpResponse response)
    {
        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = EventStream;
        response.Headers.CacheControl = "no-cache, no-store";

        // The compression of ASP.NET Core leaves an answer alone that names its encoding; the other header is for a proxy in front.
        response.Headers.ContentEncoding = "identity";
        response.Headers["X-Accel-Buffering"] = "no";
        response.HttpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        return new SseWriter(response.Body);
    }

    /// <summary>Writes an event and sends it.</summary>
    internal ValueTask WriteAsync(AgUiEvent item, CancellationToken cancellationToken)
    {
        byte[] json = AgUiJson.Write(item);
        byte[] frame = new byte["data: "u8.Length + json.Length + "\n\n"u8.Length];
        "data: "u8.CopyTo(frame);
        json.CopyTo(frame, "data: "u8.Length);
        "\n\n"u8.CopyTo(frame.AsSpan(frame.Length - 2));
        return SendAsync(frame, cancellationToken);
    }

    /// <summary>Writes a comment, which shows everybody on the way that the stream is alive.</summary>
    internal ValueTask WriteHeartbeatAsync(CancellationToken cancellationToken)
    {
        return SendAsync(": keep-alive\n\n"u8.ToArray(), cancellationToken);
    }

    private async ValueTask SendAsync(byte[] bytes, CancellationToken cancellationToken)
    {
        await body.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        await body.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
