// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace PowerSharp.Agents.A2A;

/// <summary>The JSON-RPC binding (A2A 1.0 section 9): one address for all operations, and an event stream of answers for those that stream.</summary>
internal sealed class JsonRpcBinding(A2ADoor door)
{
    private static readonly string[] s_mediaTypes = [A2ADoor.JsonMediaType];

    internal void Map(IEndpointRouteBuilder routes)
    {
        _ = routes.MapPost(string.Empty, (RequestDelegate)HandleAsync);
    }

    private static Task WriteAsync(HttpContext context, JsonElement? id, A2AException failure)
    {
        // A call that got as far as its method has the status 200, whatever came of it. The others also tell what is on the way, such as a proxy.
        int status = failure.Error.HttpStatus is StatusCodes.Status413PayloadTooLarge or StatusCodes.Status415UnsupportedMediaType
                or StatusCodes.Status429TooManyRequests or StatusCodes.Status503ServiceUnavailable
            ? failure.Error.HttpStatus
            : StatusCodes.Status200OK;
        return A2ADoor.WriteAsync(context, status, A2ADoor.JsonMediaType, Write(id, failure));
    }

    private static byte[] Write(JsonElement? id, A2AException failure)
    {
        var error = new WireRpcError(failure.Error.RpcCode, failure.Message) { Data = A2AErrorMapper.DetailsOf(failure) is { Count: > 0 } details ? details : null };
        return A2AJson.Envelop(id, "error", A2AJson.Write(error));
    }

    private static Task WriteAsync<T>(HttpContext context, JsonElement id, T result)
    {
        return A2ADoor.WriteAsync(context, StatusCodes.Status200OK, A2ADoor.JsonMediaType, A2AJson.Envelop(id, "result", A2AJson.Write(result)));
    }

    private async Task HandleAsync(HttpContext context)
    {
        JsonElement? id = null;
        SseWriter? writer = null;
        try
        {
            Principal principal = door.Authenticate(context);
            JsonElement call = await door.ReadAsync(context, s_mediaTypes).ConfigureAwait(false);
            id = ReadId(call);
            string method = ReadMethod(call);
            A2ADoor.Negotiate(context);
            JsonElement parameters = call.TryGetProperty("params", out JsonElement given) ? given : JsonElement.Parse("{}");
            await (method switch
            {
                "SendMessage" => SendAsync(),
                "SendStreamingMessage" => StreamAsync(await door.Messages.StreamAsync(principal, RequestReader.ReadSend(parameters), context.Request, context.RequestAborted).ConfigureAwait(false)),
                "GetTask" => AnswerAsync(await door.Tasks.GetAsync(principal, RequestReader.ReadTask(parameters), context.Request, context.RequestAborted).ConfigureAwait(false)),
                "ListTasks" => AnswerAsync(await door.Tasks.ListAsync(principal, RequestReader.ReadList(parameters), context.Request, context.RequestAborted).ConfigureAwait(false)),
                "CancelTask" => AnswerAsync(await door.Tasks.CancelAsync(principal, RequestReader.ReadTask(parameters), context.Request, context.RequestAborted).ConfigureAwait(false)),
                "SubscribeToTask" =>
                    StreamAsync(await door.Tasks.SubscribeAsync(principal, RequestReader.ReadTask(parameters), context.Request, context.RequestAborted).ConfigureAwait(false)),
                "CreateTaskPushNotificationConfig" or "GetTaskPushNotificationConfig" or "ListTaskPushNotificationConfigs" or "DeleteTaskPushNotificationConfig" =>
                    throw UnsupportedOperations.PushNotifications(),
                "GetExtendedAgentCard" => throw UnsupportedOperations.ExtendedCard(),
                _ => throw A2AError.MethodNotFound.Because(),
            }).ConfigureAwait(false);

            async Task SendAsync()
            {
                WireTask task = await door.Messages.SendAsync(principal, RequestReader.ReadSend(parameters), context.Request, context.RequestAborted).ConfigureAwait(false);
                await AnswerAsync(new WireSendResponse(task)).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (A2ADoor.HasGone(context, exception))
        {
            // Nobody waits for an answer.
        }
        catch (Exception exception)
        {
            A2AException failure = door.Judge(context, exception);
            if (writer is not null)
            {
                // The status is sent, so the stream says it. When it was the stream that broke, this fails as well and the server ends the connection.
                await writer.WriteDataAsync(Write(id, failure), context.RequestAborted).ConfigureAwait(false);
            }
            else if (failure.Error == A2AError.Unauthenticated)
            {
                await HttpJsonBinding.WriteAsync(context, failure).ConfigureAwait(false);
            }
            else
            {
                await WriteAsync(context, id, failure).ConfigureAwait(false);
            }
        }

        Task AnswerAsync<T>(T result)
        {
            return WriteAsync(context, id!.Value, result);
        }

        async Task StreamAsync(TaskEventStream stream)
        {
            await using (stream.ConfigureAwait(false))
            {
                writer = SseWriter.Open(context.Response, json => A2AJson.Envelop(id, "result", json));
                await stream.WriteAsync(writer, context.RequestAborted).ConfigureAwait(false);
            }
        }
    }

    // A call without an ID is a notification, whose sender does not want to know anything. A2A has none.
    private static JsonElement ReadId(JsonElement call)
    {
        return call.ValueKind == JsonValueKind.Object
            && call.TryGetProperty("id", out JsonElement id)
            && id.ValueKind is JsonValueKind.String or JsonValueKind.Number or JsonValueKind.Null
            ? id
            : throw A2AError.InvalidRequest.Because("A request is one object with an id that is a string or a number.");
    }

    private static string ReadMethod(JsonElement call)
    {
        return call.TryGetProperty("jsonrpc", out JsonElement version) && version.ValueKind == JsonValueKind.String && version.ValueEquals("2.0"u8)
            && call.TryGetProperty("method", out JsonElement method) && method.ValueKind == JsonValueKind.String
            ? method.GetString()!
            : throw A2AError.InvalidRequest.Because("A request has jsonrpc with the value 2.0 and a method.");
    }
}
