// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using PowerSharp.AgentInterface;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Auth;
using PowerSharp.AgentServer.Http;
using PowerSharp.Ai;

namespace PowerSharp.AgentServer.Api;

/// <summary>
/// The changes and the state of a workspace as server-sent events (FR-AGT-363). The number of an event is its ID; a client that comes back names the last one that it has in
/// <c>Last-Event-ID</c> and gets what it missed, or a <c>reset</c> with the whole state. The stream ends when the token does, when the client does not keep up and when the
/// server stops.
/// </summary>
internal sealed class EventStreamEndpoint(ApiServices services)
{
    internal static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(15);

    // The queue of the host is full long before. This is for a client that does not even take one event.
    private static readonly TimeSpan s_writeTimeout = TimeSpan.FromSeconds(30);

    private TimeProvider Clock => services.Host.Options.TimeProvider;

    internal static void Map(IEndpointRouteBuilder api, ApiServices services)
    {
        _ = api.MapGet("/workspaces/{id}/events", (RequestDelegate)new EventStreamEndpoint(services).HandleAsync).WithRules(new EndpointRules { IsStream = true });
    }

    private async Task HandleAsync(HttpContext context)
    {
        var identity = ServerIdentity.Of(context);
        string workspace = ApiServices.WorkspaceOf(context);
        long after = LastEventOf(context.Request);

        // Asked before the answer begins: a stream that has begun has no status any more.
        _ = await services.Host.Workspaces.GetAsync(identity.Principal, workspace, context.RequestAborted);

        using var ends = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        using ITimer? expiry = identity.ExpiresAt is { } end ? EndAt(ends, end) : null;
        try
        {
            await StreamAsync(context, identity.Principal, workspace, after, ends.Token);
        }
        catch (Exception exception) when (context.Response.HasStarted
            && (exception is ObjectDisposedException or AgentHostException || (exception is OperationCanceledException && !context.RequestAborted.IsCancellationRequested)))
        {
            // The server stops, the workspace is gone or the token has ended. The client finds out why when it comes back.
        }
    }

    private async Task StreamAsync(HttpContext context, Principal principal, string workspace, long after, CancellationToken cancellationToken)
    {
        using var watching = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        IAsyncEnumerator<WorkspaceEvent> events = services.Host.WatchAsync(principal, workspace, after, watching.Token).GetAsyncEnumerator(watching.Token);
        Task<bool>? next = null;
        try
        {
            next = events.MoveNextAsync().AsTask();
            Open(context.Response);
            await SendAsync(context, ": connected\n\n"u8.ToArray(), cancellationToken);
            while (true)
            {
                using (var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    var heartbeat = Task.Delay(HeartbeatInterval, Clock, idle.Token);
                    if (await Task.WhenAny(next, heartbeat) == heartbeat && !next.IsCompleted)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        await SendAsync(context, ": keep-alive\n\n"u8.ToArray(), cancellationToken);
                        continue;
                    }

                    await idle.CancelAsync();
                }

                if (!await next)
                {
                    return;
                }

                await SendAsync(context, Write(events.Current), cancellationToken);
                next = events.MoveNextAsync().AsTask();
            }
        }
        finally
        {
            // An enumerator must not be disposed while it moves.
            await watching.CancelAsync();
            if (next is not null)
            {
                _ = await Task.WhenAny(next);
                _ = next.Exception;
            }

            await events.DisposeAsync();
        }
    }

    private static void Open(HttpResponse response)
    {
        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = "text/event-stream";
        response.Headers.CacheControl = "no-cache, no-store";

        // The compression of ASP.NET Core leaves an answer alone that names its encoding; the other header is for a proxy in front.
        response.Headers.ContentEncoding = "identity";
        response.Headers["X-Accel-Buffering"] = "no";
        response.HttpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
    }

    private async Task SendAsync(HttpContext context, ReadOnlyMemory<byte> frame, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(s_writeTimeout, Clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
        try
        {
            await context.Response.Body.WriteAsync(frame, either.Token);
            await context.Response.Body.FlushAsync(either.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            context.Abort();
            throw;
        }
    }

    private static ReadOnlyMemory<byte> Write(WorkspaceEvent item)
    {
        var buffer = new ArrayBufferWriter<byte>();
        string head = string.Create(CultureInfo.InvariantCulture, $"id: {item.Sequence}\nevent: {(item is WorkspaceReset ? "reset" : "update")}\ndata: ");
        _ = Encoding.UTF8.GetBytes(head, buffer);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("sequence", item.Sequence);
            WriteTime(writer, item.Time);
            AgentUiState? state = (item as WorkspaceReset)?.State ?? (item as WorkspaceUpdate)?.Snapshot;
            if (state is not null)
            {
                writer.WritePropertyName("state");
                writer.WriteRawValue(state.ToJson(), skipInputValidation: true);
            }

            if (item is WorkspaceUpdate update)
            {
                if (update.Patch is { } patch)
                {
                    writer.WritePropertyName("patch");
                    writer.WriteRawValue(patch.Utf8Json.Span, skipInputValidation: true);
                }

                if (update.Change is { } change)
                {
                    WriteChange(writer, change);
                }
            }

            writer.WriteEndObject();
        }

        buffer.Write("\n\n"u8);
        return buffer.WrittenMemory;
    }

    private static void WriteChange(Utf8JsonWriter writer, DeckChange change)
    {
        writer.WriteStartObject("change");
        writer.WriteString("kind", change.Kind switch
        {
            SessionCommitKind.Undo => "undo",
            SessionCommitKind.Redo => "redo",
            SessionCommitKind.Build => "build",
            _ => "apply",
        });
        writer.WriteNumber("versionBefore", change.VersionBefore);
        writer.WriteNumber("versionAfter", change.VersionAfter);
        writer.WriteStartObject("origin");
        writer.WriteString("kind", change.Origin.Kind switch { ChangeOriginKind.User => "user", ChangeOriginKind.Agent => "agent", _ => "system" });
        writer.WriteString("channel", change.Origin.Channel switch
        {
            ChangeChannel.Web => "web",
            ChangeChannel.AgUi => "agUi",
            ChangeChannel.A2A => "a2A",
            ChangeChannel.Mcp => "mcp",
            _ => "api",
        });
        if (change.Origin.RunId is { } run)
        {
            writer.WriteString("runId", run);
        }

        writer.WriteEndObject();
        WriteRefs(writer, "created", change.Created);
        WriteRefs(writer, "changed", change.Changed);
        WriteRefs(writer, "deleted", change.Deleted);
        WriteRefs(writer, "slides", change.Slides);
        writer.WriteEndObject();
    }

    private static void WriteRefs(Utf8JsonWriter writer, string name, IReadOnlyList<ElementRef> refs)
    {
        writer.WriteStartArray(name);
        foreach (ElementRef item in refs)
        {
            writer.WriteStringValue(item.ToString());
        }

        writer.WriteEndArray();
    }

    private static void WriteTime(Utf8JsonWriter writer, DateTimeOffset time)
    {
        writer.WriteString("time", time.UtcDateTime.ToString(UtcTimeConverter.Format, CultureInfo.InvariantCulture));
    }

    private static long LastEventOf(HttpRequest request)
    {
        Microsoft.Extensions.Primitives.StringValues header = request.Headers["Last-Event-ID"];
        return header.Count == 0 ? 0
            : header.Count == 1 && long.TryParse(header[0], NumberStyles.None, CultureInfo.InvariantCulture, out long value) ? value
            : throw ApiServices.Rejected("Last-Event-ID is the number of an event of this stream.", null);
    }

    private ITimer EndAt(CancellationTokenSource source, DateTimeOffset end)
    {
        TimeSpan left = end - Clock.GetUtcNow();
        TimeSpan wait = left < TimeSpan.Zero ? TimeSpan.Zero : left > TimeSpan.FromDays(24) ? TimeSpan.FromDays(24) : left;
        return Clock.CreateTimer(static state => Cancel((CancellationTokenSource)state!), source, wait, Timeout.InfiniteTimeSpan);

        static void Cancel(CancellationTokenSource source)
        {
            try
            {
                source.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The stream ended at the same time.
            }
        }
    }
}
