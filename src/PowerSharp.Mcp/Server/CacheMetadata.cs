// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Text;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Mcp.Hosting;

namespace PowerSharp.Mcp.Server;

/// <summary>How long clients may keep the results (FR-AIS-220), and the pages of the lists.</summary>
internal static class CacheMetadata
{
    /// <summary>The most items of a page. No list is longer than a few of them.</summary>
    internal const int PageSize = 100;

    /// <summary>Gets the cache of what is the same for everybody and changes only with the server.</summary>
    internal static McpCache Shared { get; } = new(TimeSpan.FromHours(1), IsPublic: true);

    /// <summary>Gets the cache of what belongs to a principal and changes with the deck: none, which is the shortest lifetime of the protocol.</summary>
    internal static McpCache Deck { get; } = new(TimeSpan.Zero, IsPublic: false);

    /// <summary>Cuts a page out of a list. A cursor is the place of the next item, in a form that nobody should count with.</summary>
    /// <exception cref="McpFailureException">The cursor is none of this server.</exception>
    internal static McpPage<T> Page<T>(IReadOnlyList<T> items, string? cursor, McpCache cache, int size = PageSize)
    {
        int start = cursor is null ? 0 : Read(cursor);
        if (start < 0 || start > items.Count)
        {
            throw new McpFailureException(McpFailureKind.InvalidParameters, "The cursor is not valid.");
        }

        int end = Math.Min(items.Count, start + size);
        var page = new T[end - start];
        for (int i = 0; i < page.Length; i++)
        {
            page[i] = items[start + i];
        }

        return new McpPage<T>(page, end < items.Count ? Write(end) : null, cache);
    }

    private static string Write(int place)
    {
        return Base64Url.EncodeToString(Encoding.ASCII.GetBytes(place.ToString(CultureInfo.InvariantCulture)));
    }

    private static int Read(string cursor)
    {
        Span<byte> bytes = stackalloc byte[16];
        return cursor.Length <= 16 && Base64Url.IsValid(cursor) && Base64Url.TryDecodeFromChars(cursor, bytes, out int length)
            && int.TryParse(bytes[..length], NumberStyles.None, CultureInfo.InvariantCulture, out int place)
            ? place
            : -1;
    }
}
