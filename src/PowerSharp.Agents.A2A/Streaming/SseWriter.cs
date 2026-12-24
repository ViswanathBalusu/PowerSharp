// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace PowerSharp.Agents.A2A;

/// <summary>
/// Writes an event stream: one <c>data</c> field for each event, line feeds only, and nothing else but comments. Each event leaves the server before the next is taken, so a client
/// that does not read holds up its own stream, and only the bounded queue of the host waits for it.
/// </summary>
/// <param name="body">The body of the answer.</param>
/// <param name="envelop">Makes the data of an event of its JSON.</param>
internal sealed class SseWriter(Stream body, Func<byte[], byte[]> envelop)
{
    /// <summary>Begins the answer. Nothing between the server and the client may hold back or pack what is written.</summary>
    internal static SseWriter Open(HttpResponse response, Func<byte[], byte[]> envelop)
    {
        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = "text/event-stream";
        response.Headers.CacheControl = "no-cache, no-store";

        // The compression of ASP.NET Core leaves an answer alone that names its encoding; the other header is for a proxy in front.
        response.Headers.ContentEncoding = "identity";
        response.Headers["X-Accel-Buffering"] = "no";
        response.HttpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        return new SseWriter(response.Body, envelop);
    }

    /// <summary>Writes an event and sends it.</summary>
    internal ValueTask WriteAsync(byte[] json, CancellationToken cancellationToken)
    {
        return WriteDataAsync(envelop(json), cancellationToken);
    }

    /// <summary>Writes data that has its envelope already.</summary>
    internal ValueTask WriteDataAsync(byte[] json, CancellationToken cancellationToken)
    {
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
