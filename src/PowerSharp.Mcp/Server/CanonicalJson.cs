// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace PowerSharp.Mcp.Server;

/// <summary>
/// Hashes JSON by what it says: the order of the members and the white space make no difference. JSON that says nothing clear, such as half a character, is
/// hashed as it is written, so that there is always a hash.
/// </summary>
internal static class CanonicalJson
{
    internal static byte[] Hash(JsonElement value)
    {
        try
        {
            return Hash(writer => WriteSorted(writer, value));
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            return HashAsWritten(string.Empty, [KeyValuePair.Create(string.Empty, value)]);
        }
    }

    /// <summary>Hashes the call of a tool, without the arguments that are to be left out.</summary>
    internal static byte[] Hash(string tool, IReadOnlyDictionary<string, JsonElement> arguments, string? without = null)
    {
        KeyValuePair<string, JsonElement>[] sorted = [.. arguments.Where(item => item.Key != without).OrderBy(static item => item.Key, StringComparer.Ordinal)];
        try
        {
            return Hash(writer =>
            {
                writer.WriteStartObject();
                writer.WriteString("tool", tool);
                writer.WriteStartObject("arguments");
                foreach ((string name, JsonElement value) in sorted)
                {
                    writer.WritePropertyName(name);
                    WriteSorted(writer, value);
                }

                writer.WriteEndObject();
                writer.WriteEndObject();
            });
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            return HashAsWritten(tool, sorted);
        }
    }

    // The first byte is in no JSON, and each part has its length before it, so no other call has the same bytes.
    private static byte[] HashAsWritten(string tool, IReadOnlyList<KeyValuePair<string, JsonElement>> arguments)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData([0xFF]);
        Append(MemoryMarshal.AsBytes(tool.AsSpan()));
        foreach ((string name, JsonElement value) in arguments)
        {
            Append(MemoryMarshal.AsBytes(name.AsSpan()));
            Append(JsonMarshal.GetRawUtf8Value(value));
        }

        return hash.GetHashAndReset();

        void Append(ReadOnlySpan<byte> part)
        {
            Span<byte> length = stackalloc byte[sizeof(int)];
            BinaryPrimitives.WriteInt32LittleEndian(length, part.Length);
            hash.AppendData(length);
            hash.AppendData(part);
        }
    }

    private static byte[] Hash(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { MaxDepth = 1024 }))
        {
            write(writer);
        }

        return SHA256.HashData(buffer.WrittenSpan);
    }

    private static void WriteSorted(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (JsonProperty member in value.EnumerateObject().OrderBy(static member => member.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(member.Name);
                    WriteSorted(writer, member.Value);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (JsonElement item in value.EnumerateArray())
                {
                    WriteSorted(writer, item);
                }

                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }
}
