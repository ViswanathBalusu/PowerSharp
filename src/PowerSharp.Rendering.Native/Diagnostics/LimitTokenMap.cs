// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Rendering.Native.Diagnostics;

/// <summary>A limit refusal of the core in chapter 05 terms.</summary>
internal readonly record struct NativeLimit(LimitId Limit, long Allowed, long Requested);

/// <summary>
/// Reads the messages of <c>PS_ERR_LIMIT</c>, <c>"token: requested n, allowed m (what)"</c> (native <c>limits.rs</c>).
/// </summary>
internal static class LimitTokenMap
{
    private const string RequestedPrefix = ": requested ";
    private const string AllowedPrefix = ", allowed ";

    /// <summary>
    /// Maps a message to the limit it names. A message without a known token is a size overflow of the target, so it maps
    /// to <c>MaxRenderPixels</c>; numbers that the message does not carry are 0.
    /// </summary>
    internal static NativeLimit Map(string? message)
    {
        ReadOnlySpan<char> text = message;
        int colon = text.IndexOf(':');
        LimitId limit = (colon < 0 ? default : text[..colon]) switch
        {
            "max_island_pixels" => LimitIds.MaxRasterIslandPixels,
            "memory_budget_bytes" => LimitIds.MemoryBudgetBytes,
            "max_layer_depth" => LimitIds.MaxRasterLayerDepth,
            "max_layer_pixels" => LimitIds.MaxRasterLayerPixels,
            "max_display_list_commands" => LimitIds.MaxDisplayListCommands,
            "max_display_list_path_points" => LimitIds.MaxDisplayListPathPoints,
            "max_display_list_resources_per_kind" => LimitIds.MaxDisplayListResourcesPerKind,
            "max_sub_list_depth" => LimitIds.MaxSubListDepth,
            _ => LimitIds.MaxRenderPixels,
        };
        return new NativeLimit(limit, Number(text, AllowedPrefix), Number(text, RequestedPrefix));
    }

    private static long Number(ReadOnlySpan<char> text, string prefix)
    {
        int start = text.IndexOf(prefix, StringComparison.Ordinal);
        if (start < 0)
        {
            return 0;
        }

        ReadOnlySpan<char> rest = text[(start + prefix.Length)..];
        int length = 0;
        while (length < rest.Length && char.IsAsciiDigit(rest[length]))
        {
            length++;
        }

        if (length == 0)
        {
            return 0;
        }

        // The core counts in u64; a value beyond long is reported as the largest long.
        return long.TryParse(rest[..length], NumberStyles.None, CultureInfo.InvariantCulture, out long value) ? value : long.MaxValue;
    }
}
