// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using System.Text.Json;
using System.Text.Unicode;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>
/// Reads the JSON that a client sent, within the bounds of <see cref="AgentHostLimits"/> (FR-AGT-504). Every door reads its requests with it: the size is checked while the
/// bytes come in, and the nesting, the strings and the arrays before anything is made of them.
/// </summary>
/// <remarks>
/// What it gives back is well-formed: every text in it can be read, and no object has two members of the same name, of which two readers could each take another one.
/// Failures are <c>PSA4110</c>; <see cref="AgentHostException.IsTooLarge"/> tells whether a bound was the reason.
/// </remarks>
public sealed class JsonInputGuard
{
    private const int FirstBuffer = 16 * 1024;

    private readonly AgentHostLimits _limits;

    /// <summary>Creates a guard.</summary>
    /// <param name="limits">The bounds.</param>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A bound is not valid.</exception>
    public JsonInputGuard(AgentHostLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        limits.Validate();
        _limits = limits;
    }

    /// <summary>Reads the body of a request.</summary>
    /// <param name="body">The body. It is read to its end, or until it is larger than <see cref="AgentHostLimits.MaxRequestBytes"/>.</param>
    /// <param name="declaredLength">The length that the client gave, or <see langword="null"/>. It can end the call early; nothing is reserved because of it.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
    /// <exception cref="AgentHostException">The body is no JSON or goes beyond a bound (<c>PSA4110</c>).</exception>
    public async ValueTask<JsonElement> ReadAsync(Stream body, long? declaredLength = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (declaredLength > _limits.MaxRequestBytes)
        {
            throw TooManyBytes();
        }

        // The buffer grows with what has arrived, so a client pays for every byte that it makes the host keep.
        byte[] buffer = ArrayPool<byte>.Shared.Rent(FirstBuffer);
        try
        {
            int length = 0;
            while (true)
            {
                if (length == buffer.Length)
                {
                    byte[] larger = ArrayPool<byte>.Shared.Rent((int)Math.Min(2L * buffer.Length, Array.MaxLength));
                    buffer.AsSpan(0, length).CopyTo(larger);
                    ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
                    buffer = larger;
                }

                int read = await body.ReadAsync(buffer.AsMemory(length), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return Parse(buffer.AsSpan(0, length));
                }

                length += read;
                if (length > _limits.MaxRequestBytes)
                {
                    throw TooManyBytes();
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }

    /// <summary>Reads JSON that is in memory already.</summary>
    /// <param name="utf8Json">The JSON.</param>
    /// <returns>The value, which does not need the bytes any more.</returns>
    /// <exception cref="AgentHostException">It is no JSON or goes beyond a bound (<c>PSA4110</c>).</exception>
    public JsonElement Parse(ReadOnlySpan<byte> utf8Json)
    {
        if (utf8Json.Length > _limits.MaxRequestBytes)
        {
            throw TooManyBytes();
        }

        try
        {
            Check(utf8Json);
            return JsonElement.Parse(utf8Json, new JsonDocumentOptions { MaxDepth = _limits.MaxJsonDepth, AllowDuplicateProperties = false });
        }
        catch (JsonException exception)
        {
            throw Malformed(exception);
        }
        catch (InvalidOperationException exception)
        {
            // An escape sequence for half a character.
            throw Malformed(exception);
        }
    }

    // Reads all tokens once. It needs a counter for each level and, for a string with escapes, a buffer of its length.
    private void Check(ReadOnlySpan<byte> utf8Json)
    {
        if (!Utf8.IsValid(utf8Json))
        {
            throw Malformed(null);
        }

        // One level more than allowed, so that too deep can be told from malformed. The levels grow with the JSON: a deployer can allow many.
        var reader = new Utf8JsonReader(utf8Json, new JsonReaderOptions { MaxDepth = (int)Math.Min(_limits.MaxJsonDepth + 1L, int.MaxValue) });
        int[] counts = new int[Math.Min(_limits.MaxJsonDepth, 16)];
        int depth = 0;
        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.EndObject or JsonTokenType.EndArray:
                    depth--;
                    continue;
                case JsonTokenType.PropertyName:
                    CheckText(ref reader);
                    continue;
                case JsonTokenType.String:
                    CheckText(ref reader);
                    break;
            }

            if (depth > 0 && ++counts[depth - 1] > _limits.MaxJsonArrayItems)
            {
                throw HostErrors.TooLarge("An array or an object has more items than the host allows.");
            }

            if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
            {
                if (depth == _limits.MaxJsonDepth)
                {
                    throw HostErrors.TooLarge("The JSON nests deeper than the host allows.");
                }

                if (depth == counts.Length)
                {
                    Array.Resize(ref counts, (int)Math.Min(2L * counts.Length, _limits.MaxJsonDepth));
                }

                counts[depth++] = 0;
            }
        }
    }

    private void CheckText(ref Utf8JsonReader reader)
    {
        int length = reader.ValueSpan.Length;
        if (length > _limits.MaxJsonStringBytes)
        {
            throw HostErrors.TooLarge("A text is longer than the host allows.");
        }

        if (reader.ValueIsEscaped)
        {
            byte[] buffer = ArrayPool<byte>.Shared.Rent(length);
            try
            {
                _ = reader.CopyString(buffer);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
            }
        }
    }

    private static AgentHostException TooManyBytes()
    {
        return HostErrors.TooLarge("The request is larger than the host allows.");
    }

    private static AgentHostException Malformed(Exception? cause)
    {
        return HostErrors.Rejected("The request is not well-formed JSON.", cause: cause);
    }
}
