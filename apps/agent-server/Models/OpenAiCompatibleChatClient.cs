// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace PowerSharp.AgentServer.Models;

/// <summary>
/// A chat client for services that speak the OpenAI-compatible chat-completions format, with streaming and tool calls (FR-AGT-359). The address, the model and the key come
/// from the configuration; there is no default for any of them. Exceptions have the status of the service and never its text, the address or the key, because they can end up in a
/// log.
/// </summary>
internal sealed class OpenAiCompatibleChatClient : IChatClient
{
    // One event holds a piece of the answer; a call of a tool that comes in one piece is the largest.
    private const int MaxLineBytes = 16 * 1024 * 1024;
    private const int MaxToolCalls = 1000;
    private const long MaxArgumentChars = 16 * 1024 * 1024;

    private static readonly TimeSpan s_idleTimeout = TimeSpan.FromMinutes(2);

    private readonly ModelOptions _model;
    private readonly Uri _endpoint;
    private readonly HttpClient _http;
    private readonly ChatClientMetadata _metadata;
    private readonly TimeProvider _clock;

    internal OpenAiCompatibleChatClient(ModelOptions model, HttpMessageHandler? handler = null, TimeProvider? clock = null)
    {
        _model = model;
        _clock = clock ?? TimeProvider.System;
        _endpoint = new Uri(model.Address.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/chat/completions");

        // A redirect would take the key to another address.
        _http = new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        _metadata = new ChatClientMetadata("openai-compatible", defaultModelId: model.Name);
    }

    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        return await GetStreamingResponseAsync(messages, options, cancellationToken).ToChatResponseAsync(cancellationToken);
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        using var idle = new CancellationTokenSource(s_idleTimeout, _clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(idle.Token, cancellationToken);
        using HttpRequestMessage request = CreateRequest(messages, options);
        using HttpResponseMessage response = await GuardAsync(() => _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, either.Token), cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw Refused(response.StatusCode);
        }

        await using Stream body = await GuardAsync(() => response.Content.ReadAsStreamAsync(either.Token), cancellationToken);
        var lines = new EventReader(body, MaxLineBytes);
        var calls = new ToolCallAssembler();
        bool isComplete = false;
        while (true)
        {
            // The time starts anew with each event: a long answer is fine, and a service that says nothing is not.
            idle.CancelAfter(s_idleTimeout);
            string? data = await GuardAsync(() => lines.ReadAsync(either.Token), cancellationToken);
            if (data is null or "[DONE]")
            {
                isComplete |= data is not null;
                break;
            }

            WireChunk chunk = Parse(data);
            if (chunk.Error is { ValueKind: not JsonValueKind.Null })
            {
                throw new HttpRequestException("The model service reported an error in the middle of its answer.");
            }

            ChatResponseUpdate update = new() { Role = ChatRole.Assistant, ResponseId = chunk.Id, ModelId = chunk.Model };
            foreach (WireChoice? choice in chunk.Choices ?? [])
            {
                if (choice is not { Index: 0 })
                {
                    continue;
                }

                if (choice.Delta?.Content is { Length: > 0 } text)
                {
                    update.Contents.Add(new TextContent(text));
                }

                calls.Add(choice.Delta?.ToolCalls);
                if (choice.FinishReason is { } reason)
                {
                    isComplete = true;
                    update.FinishReason = ReasonOf(reason);
                }
            }

            if (chunk.Usage is { } usage)
            {
                update.Contents.Add(new UsageContent(
                    new UsageDetails { InputTokenCount = usage.PromptTokens, OutputTokenCount = usage.CompletionTokens, TotalTokenCount = usage.TotalTokens }));
            }

            if (update.Contents.Count > 0 || update.FinishReason is not null)
            {
                yield return update;
            }
        }

        if (!isComplete)
        {
            // Half a call of a tool must not be carried out.
            throw new HttpRequestException("The answer of the model service ended early.");
        }

        if (calls.Take() is { Count: > 0 } complete)
        {
            yield return new ChatResponseUpdate(ChatRole.Assistant, complete);
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        return serviceKey is not null ? null : serviceType == typeof(ChatClientMetadata) ? _metadata : serviceType.IsInstanceOfType(this) ? this : null;
    }

    public void Dispose()
    {
        _http.Dispose();
    }

    private HttpRequestMessage CreateRequest(IEnumerable<ChatMessage> messages, ChatOptions? options)
    {
        WireTool[] tools = [.. (options?.Tools ?? []).OfType<AIFunctionDeclaration>().Select(tool => new WireTool(new WireFunction(tool.Name, tool.Description, tool.JsonSchema)))];
        var body = new WireRequest(options?.ModelId ?? _model.Name, WireMessages.Of(messages))
        {
            Tools = tools.Length == 0 ? null : tools,
            ToolChoice = tools.Length == 0 ? null : options?.ToolMode switch
            {
                NoneChatToolMode => "none",
                RequiredChatToolMode => "required",
                _ => "auto",
            },
            Temperature = options?.Temperature,
            TopP = options?.TopP,
            MaxTokens = options?.MaxOutputTokens,
            Stop = options?.StopSequences is { Count: > 0 } stop ? [.. stop] : null,
        };
        var request = new HttpRequestMessage(HttpMethod.Post, _endpoint)
        {
            Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(body, OpenAiWireJsonContext.Default.WireRequest)),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _model.Key.Reveal());
        return request;
    }

    // The text of an exception of the network has the name of the host, and that of the parser has a piece of the answer.
    private static async Task<T> GuardAsync<T>(Func<Task<T>> call, CancellationToken cancellationToken)
    {
        try
        {
            return await call();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("The model service did not answer in time.");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            throw new HttpRequestException((exception as HttpRequestException)?.HttpRequestError ?? HttpRequestError.Unknown, "The model service cannot be reached, or the connection broke.");
        }
    }

    private static HttpRequestException Refused(HttpStatusCode status)
    {
        string number = ((int)status).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return new HttpRequestException("The model service refused the request with status " + number + ".", null, status);
    }

    private static WireChunk Parse(string data)
    {
        try
        {
            return JsonSerializer.Deserialize(data, OpenAiWireJsonContext.Default.WireChunk) ?? new WireChunk();
        }
        catch (JsonException)
        {
            throw new HttpRequestException("The model service sent something that is not the chat-completions format.");
        }
    }

    private static ChatFinishReason ReasonOf(string reason)
    {
        return reason switch
        {
            "stop" => ChatFinishReason.Stop,
            "length" => ChatFinishReason.Length,
            "tool_calls" or "function_call" => ChatFinishReason.ToolCalls,
            "content_filter" => ChatFinishReason.ContentFilter,
            _ => new ChatFinishReason(reason.Length is > 0 and <= 64 ? reason : "other"),
        };
    }

    /// <summary>Puts the calls of tools together, which come in pieces.</summary>
    private sealed class ToolCallAssembler
    {
        private readonly SortedDictionary<int, (string? Id, string? Name, StringBuilder Arguments)> _calls = [];
        private long _length;

        internal void Add(IReadOnlyList<WireToolCallDelta?>? pieces)
        {
            foreach (WireToolCallDelta? piece in pieces ?? [])
            {
                if (piece is null)
                {
                    continue;
                }

                // Some services leave out the index of a call that comes in one piece.
                int index = piece.Index ?? (piece.Id is null && _calls.Count > 0 ? _calls.Keys.Last() : _calls.Count);
                (string? id, string? name, StringBuilder arguments) = _calls.TryGetValue(index, out (string? Id, string? Name, StringBuilder Arguments) known) ? known : (null, null, new StringBuilder());
                _calls[index] = (id ?? piece.Id, name ?? piece.Function?.Name, arguments.Append(piece.Function?.Arguments));
                _length += piece.Function?.Arguments?.Length ?? 0;
                if (_calls.Count > MaxToolCalls || _length > MaxArgumentChars)
                {
                    throw new HttpRequestException("The model service sent more tool calls than the server takes.");
                }
            }
        }

        internal IList<AIContent> Take()
        {
            return [.. _calls.Select(call => Read(call.Key, call.Value.Id, call.Value.Name, call.Value.Arguments.ToString()))];
        }

        private static FunctionCallContent Read(int index, string? id, string? name, string arguments)
        {
            string callId = string.IsNullOrEmpty(id) ? "call_" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) : id;
            if (string.IsNullOrWhiteSpace(arguments))
            {
                return new FunctionCallContent(callId, name ?? string.Empty, new Dictionary<string, object?>());
            }

            try
            {
                var json = JsonElement.Parse(arguments);
                return new FunctionCallContent(callId, name ?? string.Empty, json.EnumerateObject().ToDictionary(member => member.Name, member => (object?)member.Value, StringComparer.Ordinal));
            }
            catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
            {
                // The host tells the model, which can try again.
                return new FunctionCallContent(callId, name ?? string.Empty) { Exception = new FormatException("The arguments are not a JSON object.") };
            }
        }
    }
}
