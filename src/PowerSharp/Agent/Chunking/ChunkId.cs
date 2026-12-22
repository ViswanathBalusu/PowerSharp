// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PowerSharp.AgentInterface.Chunking;

/// <summary>The IDs of retrieval chunks (spec 38 section 10): a hash of the deck identity, the ref and the content.</summary>
/// <remarks>
/// <para>
/// <b>Deck identity:</b> the identity that the caller gives, else the identifier of the core properties, else the creation date, else none. The title and the file name
/// do not count, because they change. Two decks without any of these can share an ID only for the same content at the same ref.
/// </para>
/// <para>
/// <b>Content:</b> the text of the chunk without the title of the deck and the name of the section. So a chunk keeps its ID when other slides change, when slides or
/// sections move, and when the deck or a section gets another name; and it gets a new one when its own text changes.
/// </para>
/// </remarks>
internal static class ChunkId
{
    private const int Bytes = 16;

    /// <summary>Returns what identifies the deck.</summary>
    internal static string IdentityOf(Presentation presentation, string? given)
    {
        CoreProperties core = presentation.Properties.Core;
        return !string.IsNullOrEmpty(given) ? "given:" + given
            : !string.IsNullOrEmpty(core.Identifier) ? "identifier:" + core.Identifier
            : core.Created is { } created ? "created:" + created.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)
            : string.Empty;
    }

    /// <summary>Returns the ID: 32 hexadecimal digits.</summary>
    internal static string Create(string identity, string source, string content)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string part in (ReadOnlySpan<string>)[identity, source, content])
        {
            // The length keeps the parts apart.
            byte[] bytes = Encoding.UTF8.GetBytes(part);
            byte[] length = new byte[sizeof(int)];
            BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
            hash.AppendData(length);
            hash.AppendData(bytes);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset().AsSpan(0, Bytes));
    }
}
