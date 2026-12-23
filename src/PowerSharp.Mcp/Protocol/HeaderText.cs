// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using ModelContextProtocol.Protocol;

namespace PowerSharp.Mcp.Protocol;

/// <summary>Reads values that the protocol puts into HTTP headers, where text outside ASCII is Base64 in a marked form.</summary>
internal static class HeaderText
{
    /// <summary>Gives the text of a header, or <see langword="null"/> when it is marked as Base64 and is none.</summary>
    internal static string? Decode(string value)
    {
        return McpHeaderEncoder.DecodeValue(value);
    }

    internal static string Encode(string value)
    {
        return McpHeaderEncoder.EncodeValue(value) ?? string.Empty;
    }
}
