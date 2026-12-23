// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Ai;

/// <summary>What a tool does to the world, for a host that decides whom to ask (FR-AIS-101). The members have the meaning of the MCP tool annotations.</summary>
/// <param name="ReadOnly">The tool changes nothing.</param>
/// <param name="Destructive">The tool can take something away: it can delete or overwrite, not only add.</param>
/// <param name="Idempotent">A second call with the same arguments changes nothing more.</param>
/// <param name="OpenWorld">The tool reaches beyond the open decks, for example to files.</param>
public sealed record ToolAnnotations(bool ReadOnly, bool Destructive, bool Idempotent, bool OpenWorld)
{
    internal static ToolAnnotations Reads { get; } = new(ReadOnly: true, Destructive: false, Idempotent: true, OpenWorld: false);
}
