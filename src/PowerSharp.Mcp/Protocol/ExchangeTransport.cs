// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using PowerSharp.Mcp.Hosting;

namespace PowerSharp.Mcp.Protocol;

/// <summary>
/// A connection that lives for one request: the server reads that request, and what it sends goes into the answer. The answer is a single message when the
/// server says nothing before the result, and a stream of events otherwise. The connection ends with the result.
/// </summary>
internal sealed class ExchangeTransport : ITransport
{
    // Names are read exactly, as the checks before read them.
    private static readonly JsonSerializerOptions s_strict = new(McpJsonUtilities.DefaultOptions) { PropertyNameCaseInsensitive = false };

    private readonly Channel<JsonRpcMessage> _incoming = Channel.CreateUnbounded<JsonRpcMessage>();
    private readonly SemaphoreSlim _order = new(1, 1);
    private readonly IMcpHttpReply _reply;
    private bool _isStream;

    internal ExchangeTransport(JsonRpcRequest request, IMcpHttpReply reply)
    {
        _reply = reply;
        _ = _incoming.Writer.TryWrite(request);
    }

    public string? SessionId => null;

    public ChannelReader<JsonRpcMessage> MessageReader => _incoming.Reader;

    /// <summary>Gets whether the result is sent.</summary>
    internal bool IsAnswered { get; private set; }

    private static JsonTypeInfo<JsonRpcMessage> TypeInfo => (JsonTypeInfo<JsonRpcMessage>)s_strict.GetTypeInfo(typeof(JsonRpcMessage));

    public async Task SendMessageAsync(JsonRpcMessage message, CancellationToken cancellationToken = default)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(message, TypeInfo);
        await _order.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (IsAnswered)
            {
                return;
            }

            IsAnswered = message is JsonRpcResponse or JsonRpcError;
            if (IsAnswered && !_isStream)
            {
                await _reply.WriteSingleAsync(json, (message as JsonRpcError)?.Error.Code, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                _isStream = true;
                await _reply.WriteEventAsync(json, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _ = _order.Release();
            if (IsAnswered)
            {
                _ = _incoming.Writer.TryComplete();
            }
        }
    }

    public ValueTask DisposeAsync()
    {
        _ = _incoming.Writer.TryComplete();
        return ValueTask.CompletedTask;
    }

    /// <summary>Reads a request.</summary>
    /// <returns>The request, or <see langword="null"/> when the message is none.</returns>
    internal static JsonRpcRequest? Read(ReadOnlySpan<byte> body)
    {
        try
        {
            return JsonSerializer.Deserialize(body, TypeInfo) as JsonRpcRequest;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
