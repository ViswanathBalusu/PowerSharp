// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Mcp.Protocol;

namespace PowerSharp.Mcp.Auth;

/// <summary>A public key of an issuer. One of the two parameter sets is there.</summary>
internal sealed record JsonWebKey(string? Id, string? Algorithm, RSAParameters? Rsa, ECParameters? Curve);

/// <summary>The keys of an issuer (RFC 7517), fetched seldom and fetched again when a key is unknown, so that the issuer can change its keys (FR-AIS-124).</summary>
internal sealed class JwksCache(Func<CancellationToken, ValueTask<ReadOnlyMemory<byte>>> fetch, TimeSpan lifetime, TimeProvider clock)
{
    private const int MaxBytes = 1024 * 1024;
    private const int MaxKeys = 100;

    // Whoever sends tokens with invented key names must not make the server hammer the issuer.
    private static readonly TimeSpan s_coolDown = TimeSpan.FromMinutes(1);

    // While the issuer cannot be reached, the old keys go on for a while. A key that was withdrawn must not live on for good.
    private static readonly TimeSpan s_longestUse = TimeSpan.FromDays(1);
    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(10);

    private readonly Lock _lock = new();
    private volatile State? _state;
    private Task? _running;
    private long _lastTry;
    private bool _tried;
    private Exception? _failure;

    /// <summary>Gives the keys that a token may be signed with: the one it names, or all when it names none.</summary>
    /// <exception cref="InvalidOperationException">There are no keys, because they could not be fetched.</exception>
    internal async ValueTask<IReadOnlyList<JsonWebKey>> FindAsync(string? id, CancellationToken cancellationToken)
    {
        State? state = _state;
        if (state is null || clock.GetElapsedTime(state.Fetched) >= lifetime || (id is not null && !Matching(state, id).Any()))
        {
            state = await RefreshAsync(state, cancellationToken).ConfigureAwait(false);
        }

        return [.. Matching(state, id)];
    }

    /// <summary>Reads a key set. Keys of other kinds, for other uses or too weak are left out, as RFC 7517 section 5 wants.</summary>
    /// <exception cref="InvalidDataException">The text is no key set.</exception>
    internal static IReadOnlyList<JsonWebKey> Read(ReadOnlyMemory<byte> json)
    {
        if (json.Length > MaxBytes)
        {
            throw new InvalidDataException("The key set is larger than 1 MiB.");
        }

        JsonElement root;
        try
        {
            root = !JsonText.IsUnicode(json.Span) ? throw new JsonException() : JsonElement.Parse(json.Span);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The key set is not valid JSON.", exception);
        }

        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("keys", out JsonElement keys) || keys.ValueKind != JsonValueKind.Array || keys.GetArrayLength() > MaxKeys)
        {
            throw new InvalidDataException("The key set has no list of at most 100 keys.");
        }

        return [.. keys.EnumerateArray().Select(ReadKey).OfType<JsonWebKey>()];
    }

    private static IEnumerable<JsonWebKey> Matching(State state, string? id)
    {
        return id is null ? state.Keys : state.Keys.Where(key => key.Id == id);
    }

    // One fetch serves everybody who waits. It belongs to nobody: a client that hangs up stops waiting and changes nothing, neither the fetch nor the pause after it.
    private async Task<State> RefreshAsync(State? seen, CancellationToken cancellationToken)
    {
        Task? running;
        lock (_lock)
        {
            if (_state is { } current && !ReferenceEquals(current, seen))
            {
                // Somebody else fetched them in the meantime.
                return current;
            }

            if (_running is null && (!_tried || clock.GetElapsedTime(_lastTry) >= s_coolDown))
            {
                _tried = true;
                _lastTry = clock.GetTimestamp();
                _running = Task.Run(FetchAsync, CancellationToken.None);
            }

            running = _running;
        }

        if (running is not null)
        {
            await running.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        lock (_lock)
        {
            return _state is { } usable && clock.GetElapsedTime(usable.Fetched) < s_longestUse
                ? usable
                : throw new InvalidOperationException("The keys of the issuer could not be fetched.", _failure);
        }
    }

    // Never fails: what went wrong is kept for those who wait.
    private async Task FetchAsync()
    {
        State? fresh = null;
        Exception? failure = null;
        using var time = new CancellationTokenSource(s_patience);
        try
        {
            fresh = new State(Read(await fetch(time.Token).AsTask().WaitAsync(time.Token).ConfigureAwait(false)), clock.GetTimestamp());
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        lock (_lock)
        {
            _state = fresh ?? _state;
            _failure = failure;
            _running = null;
        }
    }
    private static JsonWebKey? ReadKey(JsonElement key)
    {
        if (key.ValueKind != JsonValueKind.Object || TextOf(key, "use") is not (null or "sig") || !MayVerify(key))
        {
            return null;
        }

        string? id = TextOf(key, "kid");
        string? algorithm = TextOf(key, "alg");
        switch (TextOf(key, "kty"))
        {
            case "RSA":
                // Below 2048 bits a key is too weak (RFC 7518 section 3.3); far above, each check would cost too much.
                return JoseText.Decode(TextOf(key, "n")) is { } modulus && JoseText.Decode(TextOf(key, "e")) is { Length: > 0 and <= 8 } exponent && WithoutZeros(modulus) is { Length: >= 256 and <= 1024 } n
                    ? new JsonWebKey(id, algorithm, new RSAParameters { Modulus = n, Exponent = exponent }, null)
                    : null;
            case "EC" when TextOf(key, "crv") == "P-256":
                return JoseText.Decode(TextOf(key, "x")) is { Length: 32 } x && JoseText.Decode(TextOf(key, "y")) is { Length: 32 } y
                    ? new JsonWebKey(id, algorithm, null, new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = x, Y = y } })
                    : null;
            default:
                return null;
        }
    }

    private static bool MayVerify(JsonElement key)
    {
        return !key.TryGetProperty("key_ops", out JsonElement uses)
            || (uses.ValueKind == JsonValueKind.Array && uses.EnumerateArray().Any(static use => use.ValueKind == JsonValueKind.String && use.ValueEquals("verify")));
    }

    private static byte[] WithoutZeros(byte[] number)
    {
        return number.AsSpan().TrimStart((byte)0).ToArray();
    }

    private static string? TextOf(JsonElement item, string name)
    {
        return item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private sealed record State(IReadOnlyList<JsonWebKey> Keys, long Fetched);
}
