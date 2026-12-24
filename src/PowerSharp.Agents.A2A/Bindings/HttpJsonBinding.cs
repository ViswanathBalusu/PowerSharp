// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;

namespace PowerSharp.Agents.A2A;

/// <summary>The HTTP+JSON binding (A2A 1.0 section 11): an address for each operation, and errors in the form of google.rpc.</summary>
internal sealed class HttpJsonBinding(A2ADoor door)
{
    private const string Id = "id";

    private static readonly string[] s_mediaTypes = [A2ADoor.A2AMediaType, A2ADoor.JsonMediaType];

    internal void Map(IEndpointRouteBuilder routes)
    {
        Post("/message:send", async (context, principal) =>
        {
            SendMessageRequest request = RequestReader.ReadSend(await door.ReadAsync(context, s_mediaTypes).ConfigureAwait(false));
            await WriteAsync(context, new WireSendResponse(await door.Messages.SendAsync(principal, request, context.Request, context.RequestAborted).ConfigureAwait(false))).ConfigureAwait(false);
        });
        Post("/message:stream", async (context, principal) =>
        {
            SendMessageRequest request = RequestReader.ReadSend(await door.ReadAsync(context, s_mediaTypes).ConfigureAwait(false));
            await StreamAsync(context, await door.Messages.StreamAsync(principal, request, context.Request, context.RequestAborted).ConfigureAwait(false)).ConfigureAwait(false);
        });
        Get("/tasks", async (context, principal) =>
            await WriteAsync(context, await door.Tasks.ListAsync(principal, RequestReader.ReadList(context.Request.Query), context.Request, context.RequestAborted).ConfigureAwait(false))
                .ConfigureAwait(false));
        Get("/tasks/{id}", async (context, principal) =>
            await WriteAsync(context, await door.Tasks.GetAsync(principal, ReadTask(context), context.Request, context.RequestAborted).ConfigureAwait(false)).ConfigureAwait(false));
        Post("/tasks/{id}:cancel", async (context, principal) =>
        {
            await CheckBodyAsync(context).ConfigureAwait(false);
            await WriteAsync(context, await door.Tasks.CancelAsync(principal, ReadTask(context), context.Request, context.RequestAborted).ConfigureAwait(false)).ConfigureAwait(false);
        });

        // The definition of the protocol has GET here and its text has POST. Clients of both kinds are around.
        Get("/tasks/{id}:subscribe", SubscribeAsync);
        Post("/tasks/{id}:subscribe", SubscribeAsync);

        const string Configs = "/tasks/{id}/pushNotificationConfigs";
        Handler refusePush = static (_, _) => throw UnsupportedOperations.PushNotifications();
        Get(Configs, refusePush);
        Post(Configs, refusePush);
        Get(Configs + "/{configId}", refusePush);
        _ = routes.MapDelete(Configs + "/{configId}", (RequestDelegate)(context => RunAsync(context, refusePush)));
        Get("/extendedAgentCard", static (_, _) => throw UnsupportedOperations.ExtendedCard());

        // The overloads for a RequestDelegate bind nothing by reflection.
        void Get(string pattern, Handler handler)
        {
            _ = routes.MapGet(pattern, (RequestDelegate)(context => RunAsync(context, handler)));
        }

        void Post(string pattern, Handler handler)
        {
            _ = routes.MapPost(pattern, (RequestDelegate)(context => RunAsync(context, handler)));
        }
    }

    /// <summary>Writes an error.</summary>
    internal static Task WriteAsync(HttpContext context, A2AException failure)
    {
        A2AError error = failure.Error;
        var body = new WireHttpError(new WireHttpStatus(error.HttpStatus, error.Status, failure.Message, A2AErrorMapper.DetailsOf(failure)));
        return A2ADoor.WriteAsync(context, error.HttpStatus, A2ADoor.A2AMediaType, A2AJson.Write(body));
    }

    private static Task WriteAsync<T>(HttpContext context, T answer)
    {
        return A2ADoor.WriteAsync(context, StatusCodes.Status200OK, A2ADoor.A2AMediaType, A2AJson.Write(answer));
    }

    private static TaskRequest ReadTask(HttpContext context)
    {
        return RequestReader.ReadTask(context.GetRouteValue(Id) as string ?? string.Empty, context.Request.Query);
    }

    private static async Task StreamAsync(HttpContext context, TaskEventStream stream)
    {
        await using (stream.ConfigureAwait(false))
        {
            await stream.WriteAsync(SseWriter.Open(context.Response, static json => json), context.RequestAborted).ConfigureAwait(false);
        }
    }

    private async Task SubscribeAsync(HttpContext context, Principal principal)
    {
        if (HttpMethods.IsPost(context.Request.Method))
        {
            await CheckBodyAsync(context).ConfigureAwait(false);
        }

        await StreamAsync(context, await door.Tasks.SubscribeAsync(principal, ReadTask(context), context.Request, context.RequestAborted).ConfigureAwait(false)).ConfigureAwait(false);
    }

    // The address has all that the operation needs, so the body can be missing.
    private async ValueTask CheckBodyAsync(HttpContext context)
    {
        if (context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody ?? context.Request.ContentLength is > 0)
        {
            JsonElement body = await door.ReadAsync(context, s_mediaTypes).ConfigureAwait(false);
            RequestReader.RequireRoot(body);
        }
    }

    private async Task RunAsync(HttpContext context, Handler handler)
    {
        try
        {
            Principal principal = door.Authenticate(context);
            A2ADoor.Negotiate(context);
            await handler(context, principal).ConfigureAwait(false);
        }
        catch (Exception exception) when (A2ADoor.HasGone(context, exception))
        {
            // Nobody waits for an answer.
        }
        catch (Exception exception)
        {
            A2AException failure = door.Judge(context, exception);
            if (context.Response.HasStarted)
            {
                // An event stream of this binding has no form for an error. Without its end the client knows that something is missing.
                context.Abort();
                return;
            }

            await WriteAsync(context, failure).ConfigureAwait(false);
        }
    }

    private delegate Task Handler(HttpContext context, Principal principal);
}
