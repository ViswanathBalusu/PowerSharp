// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Text.Json;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>What an approval is for (FR-AGT-135): the SHA-256 of the canonical JSON of the proposed operations and the version of the deck that they were tried on.</summary>
internal static class ApprovalDigest
{
    /// <summary>Computes the digest in lowercase hexadecimal digits. The order of members and white space make no difference; the order of operations does.</summary>
    /// <param name="arguments">The arguments of the call. Of a call with operations only these count.</param>
    /// <param name="version">The version of the deck.</param>
    internal static string Compute(JsonElement arguments, long version)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            if (arguments.ValueKind == JsonValueKind.Object && arguments.TryGetProperty("ops"u8, out JsonElement operations))
            {
                writer.WritePropertyName("operations"u8);
                operations.WriteTo(writer);
            }
            else if (arguments.ValueKind != JsonValueKind.Undefined)
            {
                writer.WritePropertyName("arguments"u8);
                arguments.WriteTo(writer);
            }

            writer.WriteNumber("version"u8, version);
            writer.WriteEndObject();
        }

        using var document = JsonDocument.Parse(buffer.WrittenMemory, new JsonDocumentOptions { MaxDepth = 1_024 });
        return Convert.ToHexStringLower(CanonicalJson.Hash(document.RootElement));
    }
}
