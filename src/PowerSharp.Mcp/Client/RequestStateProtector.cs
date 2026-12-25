// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Text;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using PowerSharp.Mcp.Hosting;

namespace PowerSharp.Mcp.Client;

/// <summary>What the server wants to know again when the client calls with the answers.</summary>
internal sealed record RequestState
{
    /// <summary>Gets the deck that the question is about, or <see langword="null"/>.</summary>
    internal string? Deck { get; init; }

    /// <summary>Gets the version of the deck that the person saw.</summary>
    internal long Version { get; init; }

    /// <summary>Gets the arguments that the person was asked for, when the question is about arguments.</summary>
    internal IReadOnlyList<string> Asked { get; init; } = [];

    /// <summary>Gets the arguments that the person gave in an earlier round.</summary>
    internal IReadOnlyDictionary<string, JsonElement> Given { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>Gets the ID of what a tool has made for the approval and the server keeps (<see cref="ProposalStore"/>), or <see langword="null"/>.</summary>
    internal string? Proposal { get; init; }

    /// <summary>Gets whether the question is for an approval.</summary>
    internal bool IsApproval { get; init; }
}

/// <summary>
/// Protects the state that travels through the client (FR-AIS-128): an HMAC-SHA-256 with a key that only this server has and that no restart survives. The
/// state is bound to the principal, the tool and the arguments, ends after ten minutes, and counts for one approval.
/// </summary>
internal sealed class RequestStateProtector(TimeProvider clock)
{
    private const int MaxLength = 64 * 1024;
    private const int MaxUsed = 100_000;

    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);
    private readonly Lock _lock = new();
    private readonly Dictionary<string, long> _used = new(StringComparer.Ordinal);

    internal string Protect(string principal, byte[] call, RequestState state)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("id", RandomNumberGenerator.GetHexString(32, lowercase: true));
            writer.WriteNumber("end", (clock.GetUtcNow() + Lifetime).ToUnixTimeMilliseconds());
            writer.WriteString("deck", state.Deck);
            writer.WriteNumber("version", state.Version);
            writer.WriteBoolean("approval", state.IsApproval);
            writer.WriteString("proposal", state.Proposal);
            writer.WriteStartArray("asked");
            foreach (string name in state.Asked)
            {
                writer.WriteStringValue(name);
            }

            writer.WriteEndArray();
            writer.WriteStartObject("given");
            foreach ((string name, JsonElement value) in state.Given)
            {
                writer.WritePropertyName(name);
                value.WriteTo(writer);
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Base64Url.EncodeToString(buffer.WrittenSpan) + "." + Base64Url.EncodeToString(Sign(principal, call, buffer.WrittenSpan));
    }

    /// <summary>Reads a state that comes back.</summary>
    /// <param name="principal">Who calls now.</param>
    /// <param name="call">The hash of the tool and the arguments of the call.</param>
    /// <param name="text">The state.</param>
    /// <param name="use">Whether the state brings an approval, which it can do only once.</param>
    /// <exception cref="McpFailureException">The state is not from this server, was given for another call, or is over.</exception>
    internal RequestState Read(string principal, byte[] call, string text, bool use)
    {
        int point = text.IndexOf('.', StringComparison.Ordinal);
        if (text.Length > MaxLength || point < 0 || Decode(text.AsSpan(0, point)) is not { } payload || Decode(text.AsSpan(point + 1)) is not { } signature
            || !CryptographicOperations.FixedTimeEquals(Sign(principal, call, payload), signature))
        {
            throw Refuse("The request state is not valid for this call. Call the tool again without it.");
        }

        // From here on the text is the server's own.
        var root = JsonElement.Parse(payload);
        long end = root.GetProperty("end").GetInt64();
        long now = clock.GetUtcNow().ToUnixTimeMilliseconds();
        if (now >= end)
        {
            throw Refuse("The request state has expired. Call the tool again without it.");
        }

        if (use && !TryUse(root.GetProperty("id").GetString()!, end, now))
        {
            throw Refuse("The request state was used already. Call the tool again without it.");
        }

        return new RequestState
        {
            Deck = root.GetProperty("deck").GetString(),
            Version = root.GetProperty("version").GetInt64(),
            IsApproval = root.GetProperty("approval").GetBoolean(),
            Proposal = root.GetProperty("proposal").GetString(),
            Asked = [.. root.GetProperty("asked").EnumerateArray().Select(static item => item.GetString()!)],
            Given = root.GetProperty("given").EnumerateObject().ToDictionary(static member => member.Name, static member => member.Value, StringComparer.Ordinal),
        };
    }

    private static McpFailureException Refuse(string message)
    {
        return new McpFailureException(McpFailureKind.InvalidParameters, message);
    }

    private static byte[]? Decode(ReadOnlySpan<char> text)
    {
        // The methods that decode throw when the text is damaged.
        return Base64Url.IsValid(text) ? Base64Url.DecodeFromChars(text) : null;
    }

    // Each part has its length before it, so that no two sets of parts give the same bytes.
    private byte[] Sign(string principal, byte[] call, ReadOnlySpan<byte> payload)
    {
        using var hash = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, _key);
        byte[] name = Encoding.UTF8.GetBytes(principal);
        hash.AppendData(BitConverter.GetBytes(name.Length));
        hash.AppendData(name);
        hash.AppendData(BitConverter.GetBytes(call.Length));
        hash.AppendData(call);
        hash.AppendData(payload);
        return hash.GetHashAndReset();
    }

    private bool TryUse(string id, long end, long now)
    {
        lock (_lock)
        {
            foreach (string old in _used.Where(item => item.Value <= now).Select(static item => item.Key).ToArray())
            {
                _ = _used.Remove(old);
            }

            // When there are too many to remember, a replay could not be told from a first use, so nothing counts as one.
            return _used.Count < MaxUsed && _used.TryAdd(id, end);
        }
    }
}
